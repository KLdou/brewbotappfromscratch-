using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Recipes;
using BrewBotApp.Application.Recipes.Commands;
using BrewBotApp.Application.Recipes.Models.Commands;
using BrewBotApp.Application.Recipes.Models.Results;

namespace BrewBotApp.Application.Tests.Recipes;

public sealed class RecipeCommandsTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid recipeId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid versionId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");
    private static readonly Guid styleId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc1");
    private static readonly Guid policyId = Guid.Parse("dddddddd-dddd-dddd-dddd-ddddddddddd1");
    private static readonly DateTimeOffset fixedNow = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var repo = new WriteRepoFake();
        var accessService = new CommandAccessService(new ActorFake(ownerId));

        Assert.Throws<ArgumentNullException>(() => new RecipeCommands(null!, accessService));
        Assert.Throws<ArgumentNullException>(() => new RecipeCommands(repo, null!));
    }

    [Fact]
    public async Task Commands_check_cancellation_and_authentication()
    {
        var repo = new WriteRepoFake();
        var authed = CreateSut(repo, ownerId);
        var unauthed = CreateSut(repo, Guid.Empty);
        var viewer = CreateSut(repo, ownerId, canMutateDomain: false);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var createCmd = new CreateRecipeCommand("k1", "Pilsner", [ValidMalt()]);
        var revCmd = new CreateRecipeRevisionCommand("k2", recipeId, 1L, [ValidMalt()]);
        var metaCmd = new UpdateRecipeMetadataCommand(
            "k3",
            recipeId,
            1L,
            Name: RecipeFieldPatch<string>.Set("Renamed")
        );
        var archCmd = new ArchiveRecipeCommand("k4", recipeId, 1L);

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.CreateRecipeAsync(createCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.CreateRecipeRevisionAsync(revCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.UpdateRecipeMetadataAsync(metaCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.ArchiveRecipeAsync(archCmd, cts.Token)
        );

        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.CreateRecipeAsync(createCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.CreateRecipeRevisionAsync(revCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.UpdateRecipeMetadataAsync(metaCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.ArchiveRecipeAsync(archCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await viewer.CreateRecipeAsync(createCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await viewer.CreateRecipeRevisionAsync(revCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await viewer.UpdateRecipeMetadataAsync(metaCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await viewer.ArchiveRecipeAsync(archCmd)).Error!.Kind
        );
        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task CreateRecipeAsync_validates_inputs_and_enforces_schema_checks()
    {
        var repo = new WriteRepoFake();
        var commands = CreateSut(repo, ownerId);

        Assert.Equal(
            CommandFailureKind.InvalidRequest,
            (await commands.CreateRecipeAsync(null!)).Error!.Kind
        );
        Assert.Equal(
            "IdempotencyKey",
            (
                await commands.CreateRecipeAsync(
                    new CreateRecipeCommand("   ", "Name", [ValidMalt()])
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "Name",
            (await commands.CreateRecipeAsync(new CreateRecipeCommand("k1", "   ", [ValidMalt()])))
                .Error!
                .Field
        );
        Assert.Equal(
            "Ingredients",
            (await commands.CreateRecipeAsync(new CreateRecipeCommand("k1", "Valid", [])))
                .Error!
                .Field
        );
        Assert.Equal(
            "Visibility",
            (
                await commands.CreateRecipeAsync(
                    new CreateRecipeCommand("k1", "Valid", [ValidMalt()], Visibility: "Friends")
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "Targets.TargetVolumeBasis",
            (
                await commands.CreateRecipeAsync(
                    new CreateRecipeCommand(
                        "k1",
                        "Valid",
                        [ValidMalt()],
                        Targets: new RecipeTargetsInput(TargetVolumeMl: 20000m)
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "Ingredients[0].Amount",
            (
                await commands.CreateRecipeAsync(
                    new CreateRecipeCommand(
                        "k1",
                        "Valid",
                        [new RecipeIngredientInput("Yeast", 1.5m, "each", 0, "Fermentation")]
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "Ingredients[0].ExtractBasis",
            (
                await commands.CreateRecipeAsync(
                    new CreateRecipeCommand(
                        "k1",
                        "Valid",
                        [
                            new RecipeIngredientInput(
                                "Malt",
                                4000m,
                                "g",
                                0,
                                "Mash",
                                ExtractPercent: 80m
                            ),
                        ]
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "Source.SourceRawJson",
            (
                await commands.CreateRecipeAsync(
                    new CreateRecipeCommand(
                        "k1",
                        "Valid",
                        [ValidMalt()],
                        Source: new RecipeSourceInput("Manual", SourceRawJson: "{broken")
                    )
                )
            )
                .Error!
                .Field
        );

        var badParent = await commands.CreateRecipeAsync(
            new CreateRecipeCommand(
                "k1",
                "Valid",
                [ValidMalt()],
                Steps: [new RecipeStepInput("Action", 0, "Orphan", ParentStepClientKey: "missing")]
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, badParent.Error!.Kind);

        var cycleSteps = await commands.CreateRecipeAsync(
            new CreateRecipeCommand(
                "k1",
                "Valid",
                [ValidMalt()],
                Steps:
                [
                    new RecipeStepInput(
                        "Timed",
                        0,
                        "S1",
                        ClientKey: "s1",
                        ParentStepClientKey: "s2"
                    ),
                    new RecipeStepInput(
                        "Timed",
                        1,
                        "S2",
                        ClientKey: "s2",
                        ParentStepClientKey: "s1"
                    ),
                ]
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, cycleSteps.Error!.Kind);
        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task CreateRecipeAsync_normalizes_resolves_step_hierarchy_and_hashes_deterministically()
    {
        var repo = new WriteRepoFake();
        var commands = CreateSut(repo, ownerId);

        var cmdA = new CreateRecipeCommand(
            IdempotencyKey: "  rec-create-1  ",
            Name: "  Classic Pilsner  ",
            Visibility: "unlisted",
            BeerStyleId: styleId,
            Targets: new RecipeTargetsInput(
                20000m,
                "intofermenter",
                12.1234567m,
                2.5m,
                4.9m,
                38m,
                8.5m,
                75m,
                "mashextraction"
            ),
            CalculationPolicyId: policyId,
            Source: new RecipeSourceInput(
                "  manual ",
                SourceName: "  BrewBook  ",
                SourceRawJson: "{\"v\":1}"
            ),
            Ingredients:
            [
                new RecipeIngredientInput(
                    "  Weyermann Pilsner  ",
                    4500m,
                    "G",
                    0,
                    "mash",
                    ClientKey: "malt-1",
                    IngredientKind: "malt",
                    ExtractPercent: 80m,
                    ExtractBasis: "drybasis"
                ),
            ],
            Steps:
            [
                // Notice child precedes root intentionally: Depth calculation must handle arbitrary input order.
                new RecipeStepInput(
                    "action",
                    0,
                    "  Mash in ",
                    ClientKey: "child",
                    ParentStepClientKey: "root",
                    IngredientClientKey: "malt-1"
                ),
                new RecipeStepInput(
                    "timed",
                    0,
                    "Mash Phase",
                    ClientKey: "root",
                    DurationSeconds: 3600
                ),
            ],
            InternalNotes: "  ",
            PublicNotes: "  Crisp lager  "
        );

        var res = await commands.CreateRecipeAsync(cmdA);
        Assert.True(res.IsSuccess);
        var prepared = repo.LastCreate!;
        Assert.Equal("rec-create-1", prepared.IdempotencyKey);
        Assert.Equal("Classic Pilsner", prepared.Name);
        Assert.Equal("Unlisted", prepared.Visibility);
        Assert.Equal("IntoFermenter", prepared.Targets.TargetVolumeBasis);
        Assert.Equal("MashExtraction", prepared.Targets.EfficiencyBasis);
        Assert.Equal(12.123457m, prepared.Targets.TargetOgBrix);
        Assert.Equal("Manual", prepared.Source.SourceKind);
        Assert.Equal("BrewBook", prepared.Source.SourceName);
        Assert.Null(prepared.InternalNotes);
        Assert.Equal("Crisp lager", prepared.PublicNotes);
        Assert.Equal(64, prepared.RequestHash.Length);

        var childStep = prepared.Steps[0];
        var rootStep = prepared.Steps[1];
        Assert.Equal(1, childStep.ParentStepIndex);
        Assert.Equal(0, childStep.IngredientIndex);
        Assert.Equal(1, childStep.Depth);
        Assert.Null(rootStep.ParentStepIndex);
        Assert.Equal(0, rootStep.Depth);

        // Equivalent trimmed call yields same RequestHash; changed note yields different RequestHash.
        var resSame = await commands.CreateRecipeAsync(
            cmdA with
            {
                Name = "Classic Pilsner",
                InternalNotes = null,
            }
        );
        Assert.True(resSame.IsSuccess);
        Assert.Equal(prepared.RequestHash, repo.LastCreate!.RequestHash);

        var resDifferent = await commands.CreateRecipeAsync(
            cmdA with
            {
                PublicNotes = "Different",
            }
        );
        Assert.True(resDifferent.IsSuccess);
        Assert.NotEqual(prepared.RequestHash, repo.LastCreate!.RequestHash);
    }

    [Fact]
    public async Task CreateRecipeRevisionAsync_validates_and_prepares_revision_with_optional_inheritance_patches()
    {
        var repo = new WriteRepoFake();
        var commands = CreateSut(repo, ownerId);

        Assert.Equal(
            "RecipeId",
            (
                await commands.CreateRecipeRevisionAsync(
                    new CreateRecipeRevisionCommand("k", Guid.Empty, 1L, [ValidMalt()])
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "ExpectedConcurrencyVersion",
            (
                await commands.CreateRecipeRevisionAsync(
                    new CreateRecipeRevisionCommand("k", recipeId, 0L, [ValidMalt()])
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "Source",
            (
                await commands.CreateRecipeRevisionAsync(
                    new CreateRecipeRevisionCommand(
                        "k",
                        recipeId,
                        1L,
                        [ValidMalt()],
                        Source: RecipeFieldPatch<RecipeSourceInput>.Clear
                    )
                )
            )
                .Error!
                .Field
        );

        var revRes = await commands.CreateRecipeRevisionAsync(
            new CreateRecipeRevisionCommand(
                "rev-1",
                recipeId,
                2L,
                [ValidMalt()],
                NameSnapshot: "  Bohemian Pilsner v3  ",
                BeerStyleId: RecipeFieldPatch<Guid?>.Clear,
                CalculationPolicyId: RecipeFieldPatch<Guid?>.Set(policyId),
                Source: RecipeFieldPatch<RecipeSourceInput>.Unchanged
            )
        );
        Assert.True(revRes.IsSuccess);
        var prepared = repo.LastRevision!;
        Assert.Equal("Bohemian Pilsner v3", prepared.NameSnapshot);
        Assert.True(prepared.BeerStyleId.IsSpecified);
        Assert.Null(prepared.BeerStyleId.Value);
        Assert.True(prepared.CalculationPolicyId.IsSpecified);
        Assert.Equal(policyId, prepared.CalculationPolicyId.Value);
        Assert.False(prepared.Source.IsSpecified);
        Assert.Equal(64, prepared.RequestHash.Length);
    }

    [Fact]
    public async Task UpdateRecipeMetadataAsync_and_ArchiveRecipeAsync_validate_and_normalize()
    {
        var repo = new WriteRepoFake();
        var commands = CreateSut(repo, ownerId);

        // Empty patch must fail.
        var emptyUpdate = await commands.UpdateRecipeMetadataAsync(
            new UpdateRecipeMetadataCommand("m1", recipeId, 1L)
        );
        Assert.False(emptyUpdate.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, emptyUpdate.Error!.Kind);

        // Name cannot be cleared or whitespace.
        Assert.Equal(
            "Name",
            (
                await commands.UpdateRecipeMetadataAsync(
                    new UpdateRecipeMetadataCommand(
                        "m1",
                        recipeId,
                        1L,
                        Name: RecipeFieldPatch<string>.Clear
                    )
                )
            )
                .Error!
                .Field
        );

        // InternalNotes rejects whitespace on Set, allows Clear.
        Assert.Equal(
            "InternalNotes",
            (
                await commands.UpdateRecipeMetadataAsync(
                    new UpdateRecipeMetadataCommand(
                        "m1",
                        recipeId,
                        1L,
                        InternalNotes: RecipeFieldPatch<string?>.Set("   ")
                    )
                )
            )
                .Error!
                .Field
        );

        var validMeta = await commands.UpdateRecipeMetadataAsync(
            new UpdateRecipeMetadataCommand(
                "m1",
                recipeId,
                1L,
                Visibility: RecipeFieldPatch<string>.Set("PUBLIC"),
                InternalNotes: RecipeFieldPatch<string?>.Clear,
                BeerStyleId: RecipeFieldPatch<Guid?>.Set(styleId)
            )
        );
        Assert.True(validMeta.IsSuccess);
        Assert.Equal("Public", repo.LastUpdate!.Visibility.Value);
        Assert.True(repo.LastUpdate.InternalNotes.IsSpecified);
        Assert.Null(repo.LastUpdate.InternalNotes.Value);
        Assert.Equal(styleId, repo.LastUpdate.BeerStyleId.Value);

        // Archive validation.
        Assert.Equal(
            "RecipeId",
            (await commands.ArchiveRecipeAsync(new ArchiveRecipeCommand("a1", Guid.Empty, 1L)))
                .Error!
                .Field
        );
        Assert.Equal(
            "ExpectedConcurrencyVersion",
            (await commands.ArchiveRecipeAsync(new ArchiveRecipeCommand("a1", recipeId, 0L)))
                .Error!
                .Field
        );

        var validArch = await commands.ArchiveRecipeAsync(
            new ArchiveRecipeCommand("  a1  ", recipeId, 3L)
        );
        Assert.True(validArch.IsSuccess);
        Assert.Equal("a1", repo.LastArchive!.IdempotencyKey);
        Assert.Equal(recipeId, repo.LastArchive.RecipeId);
        Assert.Equal(3L, repo.LastArchive.ExpectedConcurrencyVersion);
        Assert.Equal(64, repo.LastArchive.RequestHash.Length);
    }

    private static RecipeIngredientInput ValidMalt() =>
        new("Pilsner Malt", 4500m, "g", 0, "Mash", IngredientKind: "Malt");

    private static RecipeCommands CreateSut(
        WriteRepoFake repo,
        Guid userId,
        bool canMutateDomain = true
    ) => new(repo, new CommandAccessService(new ActorFake(userId, canMutateDomain)));

    private sealed class ActorFake(Guid userId, bool canMutateDomain = true)
        : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain { get; } = canMutateDomain;
    }

    private sealed class WriteRepoFake : IRecipeWriteRepository
    {
        public int CallCount { get; private set; }
        public PreparedCreateRecipe? LastCreate { get; private set; }
        public PreparedCreateRecipeRevision? LastRevision { get; private set; }
        public PreparedUpdateRecipeMetadata? LastUpdate { get; private set; }
        public PreparedArchiveRecipe? LastArchive { get; private set; }

        public Task<CommandResult<CreateRecipeResult>> CreateRecipeAsync(
            Guid ownerId,
            PreparedCreateRecipe create,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastCreate = create;
            return Task.FromResult(
                CommandResult<CreateRecipeResult>.Success(
                    new CreateRecipeResult(Guid.NewGuid(), SampleDetails(), fixedNow, false)
                )
            );
        }

        public Task<CommandResult<CreateRecipeRevisionResult>> CreateRecipeRevisionAsync(
            Guid ownerId,
            PreparedCreateRecipeRevision revision,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastRevision = revision;
            return Task.FromResult(
                CommandResult<CreateRecipeRevisionResult>.Success(
                    new CreateRecipeRevisionResult(Guid.NewGuid(), SampleDetails(), fixedNow, false)
                )
            );
        }

        public Task<CommandResult<UpdateRecipeMetadataResult>> UpdateRecipeMetadataAsync(
            Guid ownerId,
            PreparedUpdateRecipeMetadata update,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastUpdate = update;
            return Task.FromResult(
                CommandResult<UpdateRecipeMetadataResult>.Success(
                    new UpdateRecipeMetadataResult(
                        Guid.NewGuid(),
                        SampleDetails(),
                        update.BeerStyleId.IsSpecified || update.Source.IsSpecified,
                        fixedNow,
                        false
                    )
                )
            );
        }

        public Task<CommandResult<ArchiveRecipeResult>> ArchiveRecipeAsync(
            Guid ownerId,
            PreparedArchiveRecipe archive,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastArchive = archive;
            return Task.FromResult(
                CommandResult<ArchiveRecipeResult>.Success(
                    new ArchiveRecipeResult(
                        Guid.NewGuid(),
                        archive.RecipeId,
                        "Pilsner",
                        fixedNow,
                        archive.ExpectedConcurrencyVersion + 1L,
                        0,
                        fixedNow,
                        false
                    )
                )
            );
        }

        private static RecipeDetails SampleDetails() =>
            new(
                new RecipeMetadata(
                    recipeId,
                    "Pilsner",
                    "Private",
                    fixedNow,
                    fixedNow,
                    null,
                    null,
                    null,
                    null,
                    1L
                ),
                versionId,
                true,
                new RecipeVersionSummary(
                    versionId,
                    recipeId,
                    1,
                    "Pilsner",
                    null,
                    fixedNow,
                    fixedNow,
                    null,
                    new RecipeTargets(null, null, null, null, null, null, null, null, null),
                    null
                ),
                new RecipeSource("Manual", null, null, null, null),
                [],
                []
            );
    }
}
