using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Commands;
using BrewBotApp.Application.BrewPlans.Models.Commands;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Models.Ingredients;

namespace BrewBotApp.Application.Tests.BrewPlans;

public sealed class BrewPlanDraftCommandsTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid recipeVersionId = Guid.Parse(
        "22222222-2222-2222-2222-222222222202"
    );
    private static readonly Guid planId = Guid.Parse("33333333-3333-3333-3333-333333333301");
    private static readonly Guid revisionId = Guid.Parse("33333333-3333-3333-3333-333333333302");
    private static readonly Guid canonicalMaltId = Guid.Parse(
        "44444444-4444-4444-4444-444444444401"
    );
    private static readonly Guid equipmentId = Guid.Parse("55555555-5555-5555-5555-555555555501");
    private static readonly Guid waterProfileId = Guid.Parse(
        "66666666-6666-6666-6666-666666666601"
    );
    private static readonly Guid targetIngredientId = Guid.Parse(
        "77777777-7777-7777-7777-777777777701"
    );
    private static readonly DateTimeOffset fixedNow = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var repo = new WriteRepoFake();
        var accessService = new CommandAccessService(new ActorFake(ownerId));

        Assert.Throws<ArgumentNullException>(() => new BrewPlanDraftCommands(null!, repo));
        Assert.Throws<ArgumentNullException>(() => new BrewPlanDraftCommands(accessService, null!));
    }

    [Fact]
    public async Task Commands_check_cancellation_and_authentication()
    {
        var repo = new WriteRepoFake();
        var authed = CreateSut(ownerId, repo);
        var unauthed = CreateSut(Guid.Empty, repo);
        var viewer = CreateSut(ownerId, repo, canMutateDomain: false);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var createCmd = new CreateBrewPlanDraftCommand("k1", recipeVersionId, "Pilsner 25L");
        var updateCmd = new UpdateBrewPlanDraftCommand(
            "k2",
            planId,
            1L,
            Name: BrewPlanFieldPatch<string>.Set("Updated Name")
        );
        var equipCmd = new SetBrewPlanEquipmentCommand(
            "k3",
            planId,
            1L,
            [new BrewPlanEquipmentSelectionInput(equipmentId, "Kettle")]
        );
        var waterCmd = new SetBrewPlanWaterCommand(
            "k4",
            planId,
            1L,
            [new BrewPlanWaterGroupInput("Mash", VolumeMl: 18000m, TreatmentState: "UnknownSource")]
        );
        var subCmd = new ApplyBrewPlanSubstitutionCommand(
            "k5",
            planId,
            1L,
            targetIngredientId,
            "Magnum 14.2%",
            16.9m,
            "g",
            CanonicalIngredientId: canonicalMaltId
        );

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.CreateDraftPlanAsync(createCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.UpdateDraftPlanAsync(updateCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.SetDraftEquipmentAsync(equipCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.SetDraftWaterAsync(waterCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.ApplyDraftSubstitutionAsync(subCmd, cts.Token)
        );

        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.CreateDraftPlanAsync(createCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.UpdateDraftPlanAsync(updateCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.SetDraftEquipmentAsync(equipCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.SetDraftWaterAsync(waterCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.ApplyDraftSubstitutionAsync(subCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await viewer.CreateDraftPlanAsync(createCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await viewer.UpdateDraftPlanAsync(updateCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await viewer.SetDraftEquipmentAsync(equipCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await viewer.SetDraftWaterAsync(waterCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await viewer.ApplyDraftSubstitutionAsync(subCmd)).Error!.Kind
        );
        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task CreateDraftPlanAsync_validates_schema_constraints_and_defaults_volume_basis()
    {
        var repo = new WriteRepoFake();
        var commands = CreateSut(ownerId, repo);

        // Null command, empty SourceRecipeVersionId, blank Name, bad IdempotencyKey
        Assert.Equal(
            CommandFailureKind.InvalidRequest,
            (await commands.CreateDraftPlanAsync(null!)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.InvalidRequest,
            (
                await commands.CreateDraftPlanAsync(
                    new CreateBrewPlanDraftCommand(" ", recipeVersionId, "Plan")
                )
            )
                .Error!
                .Kind
        );
        Assert.Equal(
            CommandFailureKind.InvalidRequest,
            (
                await commands.CreateDraftPlanAsync(
                    new CreateBrewPlanDraftCommand("k1", Guid.Empty, "Plan")
                )
            )
                .Error!
                .Kind
        );
        Assert.Equal(
            CommandFailureKind.InvalidRequest,
            (
                await commands.CreateDraftPlanAsync(
                    new CreateBrewPlanDraftCommand("k1", recipeVersionId, "   ")
                )
            )
                .Error!
                .Kind
        );

        // Tracked unmapped ingredient without UnmappedPackageId violates ck_brew_plan_ingredient_unmapped_tracked
        var unmappedTracked = await commands.CreateDraftPlanAsync(
            new CreateBrewPlanDraftCommand(
                "k1",
                recipeVersionId,
                "Plan",
                Ingredients:
                [
                    new BrewPlanIngredientInput(
                        "Mystery Malt",
                        500m,
                        "g",
                        0,
                        "Mash",
                        StockMode: "Tracked"
                    ),
                ]
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, unmappedTracked.Error!.Kind);

        // Non-integer 'each' violates ck_brew_plan_ingredient_count
        var fractionalEach = await commands.CreateDraftPlanAsync(
            new CreateBrewPlanDraftCommand(
                "k1",
                recipeVersionId,
                "Plan",
                Ingredients:
                [
                    new BrewPlanIngredientInput(
                        "Yeast",
                        1.5m,
                        "each",
                        0,
                        "Fermentation",
                        CanonicalIngredientId: canonicalMaltId
                    ),
                ]
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, fractionalEach.Error!.Kind);

        // Step cycle rejected
        var stepCycle = await commands.CreateDraftPlanAsync(
            new CreateBrewPlanDraftCommand(
                "k1",
                recipeVersionId,
                "Plan",
                Steps:
                [
                    new BrewPlanStepInput(
                        "Action",
                        0,
                        "Step A",
                        ClientKey: "a",
                        ParentStepClientKey: "b"
                    ),
                    new BrewPlanStepInput(
                        "Action",
                        1,
                        "Step B",
                        ClientKey: "b",
                        ParentStepClientKey: "a"
                    ),
                ]
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, stepCycle.Error!.Kind);

        // Duplicate equipment (Role, EquipmentId) rejected
        var duplicateEquip = await commands.CreateDraftPlanAsync(
            new CreateBrewPlanDraftCommand(
                "k1",
                recipeVersionId,
                "Plan",
                Equipment:
                [
                    new BrewPlanEquipmentSelectionInput(equipmentId, "Kettle"),
                    new BrewPlanEquipmentSelectionInput(equipmentId, "Kettle"),
                ]
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, duplicateEquip.Error!.Kind);

        // Valid draft with TargetVolumeMl defaults TargetVolumeBasis to IntoFermenter
        var ok = await commands.CreateDraftPlanAsync(
            new CreateBrewPlanDraftCommand(
                "k-valid",
                recipeVersionId,
                "  Pilsner 25L  ",
                Targets: new BrewPlanTargetsInput(TargetVolumeMl: 25000m, EfficiencyPercent: 75m),
                Ingredients:
                [
                    new BrewPlanIngredientInput(
                        "Pilsner",
                        5000m,
                        "g",
                        0,
                        "Mash",
                        CanonicalIngredientId: canonicalMaltId
                    ),
                ]
            )
        );

        Assert.True(ok.IsSuccess, $"Unexpected error: {ok.Error}");
        Assert.NotNull(repo.LastCreate);
        Assert.Equal("Pilsner 25L", repo.LastCreate!.Name);
        Assert.Equal("IntoFermenter", repo.LastCreate.Targets.TargetVolumeBasis);
        Assert.Equal("IntoFermenter", repo.LastCreate.Targets.EfficiencyBasis);
        Assert.Equal(64, repo.LastCreate.RequestHash.Length);
    }

    [Fact]
    public async Task UpdateDraftPlanAsync_validates_concurrency_patch_presence_and_hashes_deterministically()
    {
        var repo = new WriteRepoFake();
        var commands = CreateSut(ownerId, repo);

        // No fields specified -> InvalidRequest
        var emptyUpdate = await commands.UpdateDraftPlanAsync(
            new UpdateBrewPlanDraftCommand("k1", planId, 1L)
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, emptyUpdate.Error!.Kind);

        // ExpectedConcurrencyVersion < 1 -> InvalidRequest
        var badVersion = await commands.UpdateDraftPlanAsync(
            new UpdateBrewPlanDraftCommand(
                "k1",
                planId,
                0L,
                Name: BrewPlanFieldPatch<string>.Set("Valid")
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, badVersion.Error!.Kind);

        var ok = await commands.UpdateDraftPlanAsync(
            new UpdateBrewPlanDraftCommand(
                "k2",
                planId,
                1L,
                Name: BrewPlanFieldPatch<string>.Set("  Updated Plan  "),
                Notes: BrewPlanFieldPatch<string?>.Clear
            )
        );
        Assert.True(ok.IsSuccess, $"Unexpected error: {ok.Error}");
        Assert.Equal("Updated Plan", repo.LastUpdate!.Name.Value);
        Assert.True(repo.LastUpdate.Notes.IsSpecified);
        Assert.Null(repo.LastUpdate.Notes.Value);
        var hash1 = repo.LastUpdate.RequestHash;

        // Identical inputs with another key produce the exact same RequestHash
        await commands.UpdateDraftPlanAsync(
            new UpdateBrewPlanDraftCommand(
                "k2-dup",
                planId,
                1L,
                Name: BrewPlanFieldPatch<string>.Set("Updated Plan"),
                Notes: BrewPlanFieldPatch<string?>.Clear
            )
        );
        Assert.Equal(hash1, repo.LastUpdate.RequestHash);

        // Changing a patch value alters RequestHash
        await commands.UpdateDraftPlanAsync(
            new UpdateBrewPlanDraftCommand(
                "k3",
                planId,
                1L,
                Name: BrewPlanFieldPatch<string>.Set("Another Name"),
                Notes: BrewPlanFieldPatch<string?>.Clear
            )
        );
        Assert.NotEqual(hash1, repo.LastUpdate.RequestHash);
    }

    [Fact]
    public async Task SetDraftEquipmentAsync_and_SetDraftWaterAsync_validate_groups_unknown_chemistry_and_additions()
    {
        var repo = new WriteRepoFake();
        var commands = CreateSut(ownerId, repo);

        var duplicateWaterKind = await commands.SetDraftWaterAsync(
            new SetBrewPlanWaterCommand(
                "k1",
                planId,
                1L,
                [
                    new BrewPlanWaterGroupInput("Mash", VolumeMl: 18000m),
                    new BrewPlanWaterGroupInput("Mash", VolumeMl: 15000m),
                ]
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, duplicateWaterKind.Error!.Kind);

        var badIonRange = await commands.SetDraftWaterAsync(
            new SetBrewPlanWaterCommand(
                "k2",
                planId,
                1L,
                [new BrewPlanWaterGroupInput("Mash", TargetCaMinPpm: 120m, TargetCaMaxPpm: 80m)]
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, badIonRange.Error!.Kind);

        // Valid unknown source chemistry + inline water addition + Sparge profile
        var validWater = await commands.SetDraftWaterAsync(
            new SetBrewPlanWaterCommand(
                "k3",
                planId,
                1L,
                [
                    new BrewPlanWaterGroupInput(
                        "Mash",
                        VolumeMl: 18000m,
                        TreatmentState: "UnknownSource",
                        Additions:
                        [
                            new BrewPlanWaterAdditionInput(
                                OriginalName: "Lactic Acid 80%",
                                Amount: 3m,
                                Unit: "ml",
                                CanonicalIngredientId: canonicalMaltId,
                                ConcentrationPercent: 80m,
                                ConcentrationBasis: "MassFraction",
                                DensityGPerMl: 1.2m
                            ),
                        ]
                    ),
                    new BrewPlanWaterGroupInput(
                        "Sparge",
                        WaterProfileId: waterProfileId,
                        VolumeMl: 14000m
                    ),
                ]
            )
        );

        Assert.True(validWater.IsSuccess, $"Unexpected error: {validWater.Error}");
        Assert.Equal(2, repo.LastWater!.WaterGroups.Count);
        Assert.Equal("UnknownSource", repo.LastWater.WaterGroups[0].TreatmentState);
        Assert.Equal(
            "WaterAddition",
            repo.LastWater.WaterGroups[0].Additions[0].InlineIngredient!.IngredientKind
        );
        Assert.Equal(
            "WaterTreatment",
            repo.LastWater.WaterGroups[0].Additions[0].InlineIngredient!.Stage
        );

        var validEquip = await commands.SetDraftEquipmentAsync(
            new SetBrewPlanEquipmentCommand(
                "k4",
                planId,
                1L,
                [new BrewPlanEquipmentSelectionInput(equipmentId, "Kettle")]
            )
        );
        Assert.True(validEquip.IsSuccess, $"Unexpected error: {validEquip.Error}");
        Assert.Single(repo.LastEquipment!.Equipment);
    }

    [Fact]
    public async Task ApplyDraftSubstitutionAsync_validates_target_and_quantity()
    {
        var repo = new WriteRepoFake();
        var commands = CreateSut(ownerId, repo);

        var missingTarget = await commands.ApplyDraftSubstitutionAsync(
            new ApplyBrewPlanSubstitutionCommand(
                "k1",
                planId,
                1L,
                Guid.Empty,
                "Magnum",
                16.9m,
                "g",
                CanonicalIngredientId: canonicalMaltId
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, missingTarget.Error!.Kind);

        var ok = await commands.ApplyDraftSubstitutionAsync(
            new ApplyBrewPlanSubstitutionCommand(
                "k2",
                planId,
                1L,
                targetIngredientId,
                "  Magnum 14.2%  ",
                16.901408m,
                "g",
                PropertyBasis: "Package",
                StockMode: "Tracked",
                CanonicalIngredientId: canonicalMaltId,
                AlphaAcidPercent: 14.2m
            )
        );

        Assert.True(ok.IsSuccess, $"Unexpected error: {ok.Error}");
        Assert.Equal("Magnum 14.2%", repo.LastSubstitution!.OriginalName);
        Assert.Equal(16.901408m, repo.LastSubstitution.Amount);
        Assert.Equal(64, repo.LastSubstitution.RequestHash.Length);
    }

    private static BrewPlanDraftCommands CreateSut(
        Guid userId,
        WriteRepoFake repo,
        bool canMutateDomain = true
    ) => new(new CommandAccessService(new ActorFake(userId, canMutateDomain)), repo);

    private sealed class ActorFake(Guid userId, bool canMutateDomain = true)
        : IApplicationActorContext
    {
        public Guid UserId => userId;

        public bool CanMutateDomain => canMutateDomain;
    }

    private sealed class WriteRepoFake : IBrewPlanWriteRepository
    {
        public int CallCount { get; private set; }
        public PreparedCreateBrewPlanDraft? LastCreate { get; private set; }
        public PreparedUpdateBrewPlanDraft? LastUpdate { get; private set; }
        public PreparedSetBrewPlanEquipment? LastEquipment { get; private set; }
        public PreparedSetBrewPlanWater? LastWater { get; private set; }
        public PreparedApplyBrewPlanSubstitution? LastSubstitution { get; private set; }

        public Task<CommandResult<CreateBrewPlanDraftResult>> CreateDraftPlanAsync(
            Guid ownerId,
            PreparedCreateBrewPlanDraft command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastCreate = command;
            return Task.FromResult(
                CommandResult<CreateBrewPlanDraftResult>.Success(
                    new CreateBrewPlanDraftResult(
                        Guid.NewGuid(),
                        DummyDetails(),
                        DummyResources(),
                        [],
                        fixedNow,
                        false
                    )
                )
            );
        }

        public Task<CommandResult<UpdateBrewPlanDraftResult>> UpdateDraftPlanAsync(
            Guid ownerId,
            PreparedUpdateBrewPlanDraft command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastUpdate = command;
            return Task.FromResult(
                CommandResult<UpdateBrewPlanDraftResult>.Success(
                    new UpdateBrewPlanDraftResult(
                        Guid.NewGuid(),
                        DummyDetails(),
                        true,
                        fixedNow,
                        false
                    )
                )
            );
        }

        public Task<CommandResult<SetBrewPlanEquipmentResult>> SetDraftEquipmentAsync(
            Guid ownerId,
            PreparedSetBrewPlanEquipment command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastEquipment = command;
            return Task.FromResult(
                CommandResult<SetBrewPlanEquipmentResult>.Success(
                    new SetBrewPlanEquipmentResult(
                        Guid.NewGuid(),
                        planId,
                        revisionId,
                        2,
                        2L,
                        [],
                        [],
                        fixedNow,
                        false
                    )
                )
            );
        }

        public Task<CommandResult<SetBrewPlanWaterResult>> SetDraftWaterAsync(
            Guid ownerId,
            PreparedSetBrewPlanWater command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastWater = command;
            return Task.FromResult(
                CommandResult<SetBrewPlanWaterResult>.Success(
                    new SetBrewPlanWaterResult(
                        Guid.NewGuid(),
                        planId,
                        revisionId,
                        2,
                        2L,
                        [],
                        fixedNow,
                        false
                    )
                )
            );
        }

        public Task<CommandResult<ApplyBrewPlanSubstitutionResult>> ApplyDraftSubstitutionAsync(
            Guid ownerId,
            PreparedApplyBrewPlanSubstitution command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastSubstitution = command;
            return Task.FromResult(
                CommandResult<ApplyBrewPlanSubstitutionResult>.Success(
                    new ApplyBrewPlanSubstitutionResult(
                        Guid.NewGuid(),
                        planId,
                        revisionId,
                        2,
                        2L,
                        targetIngredientId,
                        new BrewPlanIngredient(
                            Guid.NewGuid(),
                            new IngredientIdentity("Malt", canonicalMaltId),
                            "Malt",
                            "Malt",
                            recipeVersionId,
                            null,
                            null,
                            null,
                            command.OriginalName,
                            command.Amount,
                            command.Unit,
                            0,
                            "Mash",
                            command.PropertyBasis,
                            command.StockMode,
                            null,
                            null,
                            null,
                            null,
                            null,
                            null,
                            null,
                            null,
                            null,
                            null,
                            null,
                            null,
                            null
                        ),
                        fixedNow,
                        false
                    )
                )
            );
        }

        private static BrewPlanDetails DummyDetails() =>
            new(
                new BrewPlanMetadata(
                    planId,
                    "Dummy",
                    "Draft",
                    recipeVersionId,
                    "Source",
                    new BrewPlanSchedule("Unscheduled", null, null, null),
                    revisionId,
                    null,
                    null,
                    null,
                    1L,
                    null,
                    fixedNow,
                    fixedNow,
                    null
                ),
                new BrewPlanRevisionSummary(
                    revisionId,
                    1,
                    "Dummy v1",
                    recipeVersionId,
                    fixedNow,
                    null,
                    new BrewPlanTargets(null, null, null, null, null, null, null, null, null),
                    null
                ),
                true,
                false,
                [],
                [],
                null
            );

        private static BrewPlanResources DummyResources() =>
            new(
                new BrewPlanResourceContext(
                    planId,
                    revisionId,
                    1,
                    recipeVersionId,
                    recipeVersionId,
                    true,
                    false
                ),
                [],
                []
            );
    }
}
