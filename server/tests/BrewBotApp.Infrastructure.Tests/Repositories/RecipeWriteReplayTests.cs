using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Application.Recipes.Models.Commands;
using BrewBotApp.Application.Recipes.Models.Results;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class RecipeWriteReplayTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid otherOwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    private static readonly Guid styleId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");
    private static readonly Guid newStyleId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb2");
    private static readonly Guid inactiveStyleId = Guid.Parse(
        "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb3"
    );
    private static readonly Guid policyId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc1");
    private static readonly Guid maltCanonicalId = Guid.Parse(
        "dddddddd-dddd-dddd-dddd-ddddddddddd1"
    );
    private static readonly Guid hopCanonicalId = Guid.Parse(
        "dddddddd-dddd-dddd-dddd-ddddddddddd2"
    );
    private static readonly Guid inactiveCanonicalId = Guid.Parse(
        "dddddddd-dddd-dddd-dddd-ddddddddddd3"
    );
    private static readonly string validRequestHash = new('a', 64);

    [Fact]
    public async Task Boundary_guards_reject_cancelled_empty_owner_and_null_payload()
    {
        var uow = new RecipeCapturingUnitOfWork();
        var repo = CreateRepository(uow, DateTimeOffset.UtcNow);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var create = new PreparedCreateRecipe(
            "k1",
            validRequestHash,
            "Pilsner",
            "Private",
            null,
            EmptyTargets(),
            null,
            new PreparedRecipeSource("Manual", null, null, null, null, null),
            [ValidMaltIngredient()],
            [],
            null,
            null
        );

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.CreateRecipeAsync(ownerId, create, cts.Token)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.ArchiveRecipeAsync(
                Guid.Empty,
                new PreparedArchiveRecipe("k2", validRequestHash, Guid.NewGuid(), 1L)
            )
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.CreateRecipeAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.CreateRecipeRevisionAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.UpdateRecipeMetadataAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.ArchiveRecipeAsync(ownerId, null!)
        );
    }

    [Fact]
    public async Task CreateRecipeAsync_uses_3_phase_Proposed_to_Saved_ordering_depth_steps_and_replays()
    {
        var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        var uow = new RecipeCapturingUnitOfWork();
        uow.RegisterTable([ActiveUser(ownerId, now.AddDays(-1))]);
        uow.RegisterTable([ActiveBeerStyle(styleId, "3B", "Czech Premium Pale Lager")]);
        uow.RegisterTable([CalculationPolicy(policyId)]);
        uow.RegisterTable([
            ActiveCanonical(maltCanonicalId, "Malt", "Pilsner Malt"),
            ActiveCanonical(hopCanonicalId, "Hop", "Saaz"),
        ]);
        var repo = CreateRepository(uow, now);

        var prepared = new PreparedCreateRecipe(
            "rec-create-1",
            validRequestHash,
            "Bohemian Pilsner",
            "Private",
            styleId,
            new PreparedRecipeTargets(
                20000m,
                "IntoFermenter",
                12.5m,
                2.8m,
                5.0m,
                38m,
                8.0m,
                75m,
                "IntoFermenter"
            ),
            policyId,
            new PreparedRecipeSource("Manual", null, "Notebook", "Brewer", null, "{\"v\":1}"),
            [
                ValidMaltIngredient("malt-1", maltCanonicalId),
                new PreparedRecipeIngredient(
                    "hop-1",
                    hopCanonicalId,
                    "Saaz",
                    40m,
                    "g",
                    "Hop",
                    1,
                    "Boil",
                    null,
                    null,
                    null,
                    "Pellet",
                    null,
                    3.5m,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null
                ),
            ],
            [
                // Depth 1 before depth 0 intentionally to verify staged step insertion.
                new PreparedRecipeStep(
                    "add-saaz",
                    ParentStepIndex: 1,
                    IngredientIndex: 1,
                    Depth: 1,
                    "Action",
                    0,
                    "Add Saaz",
                    null,
                    null,
                    0,
                    null,
                    null,
                    null,
                    null,
                    null
                ),
                new PreparedRecipeStep(
                    "boil",
                    ParentStepIndex: null,
                    IngredientIndex: null,
                    Depth: 0,
                    "Timed",
                    0,
                    "Boil 60 min",
                    null,
                    3600,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null
                ),
            ],
            "Secret note",
            "Public note"
        );

        var first = await repo.CreateRecipeAsync(ownerId, prepared);
        Assert.True(first.IsSuccess, $"Unexpected error: {first.Error}");
        Assert.False(first.Value!.WasReplayed);
        Assert.Equal("Bohemian Pilsner", first.Value.Recipe.Recipe.Name);
        Assert.Equal(1L, first.Value.Recipe.Recipe.ConcurrencyVersion);
        Assert.Equal(1, first.Value.Recipe.Version.RevisionNumber);
        Assert.Equal("3B", first.Value.Recipe.Version.BeerStyle!.Code);
        Assert.Equal(2, first.Value.Recipe.Ingredients.Count);
        Assert.Equal(2, first.Value.Recipe.Steps.Count);

        // Verify Phase A -> Phase B (depth 0, then depth 1) -> Phase C (Saved, ConcurrencyVersion == 1L).
        Assert.Equal("Proposed", uow.PhaseStates[0].RecipeState);
        Assert.Null(uow.PhaseStates[0].CurrentVersionId);
        Assert.Equal(0, uow.PhaseStates[0].StepsCount);
        Assert.Equal(1, uow.PhaseStates[1].StepsCount); // depth 0 added in Phase B
        Assert.Equal(2, uow.PhaseStates[2].StepsCount); // depth 1 added next
        Assert.Equal("Saved", uow.PhaseStates[3].RecipeState);
        Assert.NotNull(uow.PhaseStates[3].CurrentVersionId);
        Assert.Equal(1L, uow.PhaseStates[3].ConcurrencyVersion);

        // Replay hits existing DomainOperationRow and returns exact committed snapshot.
        uow.RegisterTable([
            new DomainOperationRow
            {
                Id = first.Value.OperationId,
                UserId = ownerId,
                Kind = "CreateRecipe",
                IdempotencyKey = prepared.IdempotencyKey,
                RequestHash = prepared.RequestHash,
                Status = "Committed",
                CommittedAt = first.Value.CommittedAt,
                CreatedAt = first.Value.CommittedAt,
                UpdatedAt = first.Value.CommittedAt,
                ConcurrencyVersion = 1L,
            },
        ]);
        uow.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = first.Value.OperationId,
                EntityKind = "Recipe",
                EntityId = first.Value.Recipe.Recipe.RecipeId,
                Action = "RecipeCreated",
                Details = JsonDocument.Parse(Assert.Single(uow.CapturedAuditJson)),
                CreatedAt = first.Value.CommittedAt,
            },
        ]);

        var commitsBeforeReplay = uow.CommitCallCount;
        var rollbacksCleanBeforeReplay = uow.RollbackCleanCallCount;
        var replay = await repo.CreateRecipeAsync(ownerId, prepared);
        Assert.True(replay.IsSuccess);
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(commitsBeforeReplay, uow.CommitCallCount);
        Assert.Equal(rollbacksCleanBeforeReplay + 1, uow.RollbackCleanCallCount);
        Assert.Equal(first.Value.OperationId, replay.Value.OperationId);
        Assert.Equal(first.Value.Recipe.CurrentVersionId, replay.Value.Recipe.CurrentVersionId);

        // Different payload hash with same key triggers Conflict("IdempotencyKey").
        var mismatch = await repo.CreateRecipeAsync(
            ownerId,
            prepared with
            {
                RequestHash = new string('b', 64),
            }
        );
        Assert.Equal(CommandFailureKind.Conflict, mismatch.Error!.Kind);
        Assert.Equal("IdempotencyKey", mismatch.Error.Field);
    }

    [Fact]
    public async Task CreateRecipeRevisionAsync_appends_immutable_revision_inherits_unspecified_fields_and_replays()
    {
        var now = new DateTimeOffset(2026, 12, 8, 13, 0, 0, TimeSpan.Zero);
        var recipeId = Guid.NewGuid();
        var v1Id = Guid.NewGuid();

        var uow = new RecipeCapturingUnitOfWork();
        uow.RegisterTable([ActiveUser(ownerId, now.AddDays(-2))]);
        uow.RegisterTable([ActiveBeerStyle(styleId, "3B", "Czech Premium Pale Lager")]);
        uow.RegisterTable([ActiveCanonical(maltCanonicalId, "Malt", "Pilsner Malt")]);
        uow.RegisterTable([
            new RecipeRow
            {
                Id = recipeId,
                UserId = ownerId,
                Name = "House Pilsner",
                State = "Saved",
                Visibility = "Private",
                CurrentVersionId = v1Id,
                CreatedAt = now.AddDays(-1),
                UpdatedAt = now.AddDays(-1),
                ConcurrencyVersion = 1L,
            },
        ]);
        uow.RegisterTable([
            new RecipeVersionRow
            {
                Id = v1Id,
                UserId = ownerId,
                RecipeId = recipeId,
                RevisionNumber = 1,
                NameSnapshot = "House Pilsner",
                BeerStyleId = styleId,
                CalculationPolicyId = policyId,
                SourceKind = "BeerXML",
                SourceName = "Legacy.xml",
                SourceRaw = JsonDocument.Parse("{\"legacy\":true}"),
                ProposalOperationId = Guid.NewGuid(),
                AcceptedAt = now.AddDays(-1),
                CreatedAt = now.AddDays(-1),
            },
        ]);

        var repo = CreateRepository(uow, now);
        var revPrepared = new PreparedCreateRecipeRevision(
            "rec-rev-1",
            validRequestHash,
            recipeId,
            1L,
            NameSnapshot: "House Pilsner v2",
            BeerStyleId: RecipeFieldPatch<Guid?>.Unchanged,
            Targets: EmptyTargets() with
            {
                TargetVolumeMl = 22000m,
                TargetVolumeBasis = "IntoFermenter",
            },
            CalculationPolicyId: RecipeFieldPatch<Guid?>.Unchanged,
            Source: RecipeFieldPatch<PreparedRecipeSource>.Unchanged,
            Ingredients: [ValidMaltIngredient("malt-1", maltCanonicalId)],
            Steps: []
        );

        var res = await repo.CreateRecipeRevisionAsync(ownerId, revPrepared);
        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.False(res.Value!.WasReplayed);
        Assert.Equal(2, res.Value.Recipe.Version.RevisionNumber);
        Assert.Equal(v1Id, res.Value.Recipe.Version.ParentVersionId);
        Assert.Equal("3B", res.Value.Recipe.Version.BeerStyle!.Code);
        Assert.Equal(policyId, res.Value.Recipe.Version.CalculationPolicyId);
        Assert.Equal("BeerXML", res.Value.Recipe.Source.SourceKind);
        Assert.Equal(2L, res.Value.Recipe.Recipe.ConcurrencyVersion);

        // Replay CreateRecipeRevisionAsync without commit.
        uow.RegisterTable([
            new DomainOperationRow
            {
                Id = res.Value.OperationId,
                UserId = ownerId,
                Kind = "CreateRecipeRevision",
                IdempotencyKey = revPrepared.IdempotencyKey,
                RequestHash = revPrepared.RequestHash,
                Status = "Committed",
                CommittedAt = res.Value.CommittedAt,
                CreatedAt = res.Value.CommittedAt,
                UpdatedAt = res.Value.CommittedAt,
                ConcurrencyVersion = 1L,
            },
        ]);
        using var revAuditDoc = JsonDocument.Parse(Assert.Single(uow.CapturedAuditJson));
        uow.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = res.Value.OperationId,
                EntityKind = "Recipe",
                EntityId = recipeId,
                Action = "RecipeRevisionCreated",
                Details = revAuditDoc,
                CreatedAt = res.Value.CommittedAt,
            },
        ]);
        var commitsBeforeRevReplay = uow.CommitCallCount;
        var rollbacksCleanBeforeRevReplay = uow.RollbackCleanCallCount;
        var revReplay = await repo.CreateRecipeRevisionAsync(ownerId, revPrepared);
        Assert.True(revReplay.IsSuccess, $"Unexpected replay error: {revReplay.Error}");
        Assert.True(revReplay.Value!.WasReplayed);
        Assert.Equal(commitsBeforeRevReplay, uow.CommitCallCount);
        Assert.Equal(rollbacksCleanBeforeRevReplay + 1, uow.RollbackCleanCallCount);

        // Concurrency conflict after revision.
        var stale = await repo.CreateRecipeRevisionAsync(
            ownerId,
            revPrepared with
            {
                IdempotencyKey = "rec-rev-stale",
            }
        );
        Assert.Equal(CommandFailureKind.Conflict, stale.Error!.Kind);
        Assert.Equal("ExpectedConcurrencyVersion", stale.Error.Field);

        // Unaccepted CurrentVersion (AcceptedAt == null) rejects with InvalidData.
        var unacceptedRecipeId = Guid.NewGuid();
        var unacceptedVersionId = Guid.NewGuid();
        uow.RegisterTable([
            new RecipeRow
            {
                Id = unacceptedRecipeId,
                UserId = ownerId,
                Name = "Corrupt Current Version",
                State = "Saved",
                Visibility = "Private",
                CurrentVersionId = unacceptedVersionId,
                CreatedAt = now.AddDays(-1),
                UpdatedAt = now.AddDays(-1),
                ConcurrencyVersion = 1L,
            },
        ]);
        uow.RegisterTable([
            new RecipeVersionRow
            {
                Id = unacceptedVersionId,
                UserId = ownerId,
                RecipeId = unacceptedRecipeId,
                RevisionNumber = 1,
                NameSnapshot = "Corrupt",
                SourceKind = "Manual",
                ProposalOperationId = Guid.NewGuid(),
                AcceptedAt = null,
                CreatedAt = now.AddDays(-1),
            },
        ]);

        var unacceptedRes = await repo.CreateRecipeRevisionAsync(
            ownerId,
            revPrepared with
            {
                IdempotencyKey = "rec-rev-unaccepted",
                RecipeId = unacceptedRecipeId,
                ExpectedConcurrencyVersion = 1L,
            }
        );
        Assert.Equal(CommandFailureKind.InvalidData, unacceptedRes.Error!.Kind);
        Assert.Equal("CurrentVersionId", unacceptedRes.Error.Field);
    }

    [Fact]
    public async Task UpdateRecipeMetadataAsync_distinguishes_root_in_place_from_style_source_clone_with_steps()
    {
        var now = new DateTimeOffset(2026, 12, 8, 14, 0, 0, TimeSpan.Zero);
        var recipeId = Guid.NewGuid();
        var v1Id = Guid.NewGuid();
        var ing1Id = Guid.NewGuid();
        var rootStepId = Guid.NewGuid();
        var childStepId = Guid.NewGuid();

        var recipeRow = new RecipeRow
        {
            Id = recipeId,
            UserId = ownerId,
            Name = "Pale Ale",
            State = "Saved",
            Visibility = "Private",
            CurrentVersionId = v1Id,
            CreatedAt = now.AddDays(-1),
            UpdatedAt = now.AddDays(-1),
            ConcurrencyVersion = 1L,
        };
        var versionRow = new RecipeVersionRow
        {
            Id = v1Id,
            UserId = ownerId,
            RecipeId = recipeId,
            RevisionNumber = 1,
            NameSnapshot = "Pale Ale",
            BeerStyleId = styleId,
            TargetVolumeMl = 20000m,
            TargetVolumeBasis = "IntoFermenter",
            SourceKind = "Manual",
            ProposalOperationId = Guid.NewGuid(),
            AcceptedAt = now.AddDays(-1),
            CreatedAt = now.AddDays(-1),
        };
        var canonical = ActiveCanonical(maltCanonicalId, "Malt", "Pale Malt");
        var ingRow = new RecipeIngredientRow
        {
            Id = ing1Id,
            UserId = ownerId,
            RecipeVersionId = v1Id,
            CanonicalIngredientId = maltCanonicalId,
            CanonicalIngredient = canonical,
            OriginalName = "Pale Malt",
            Amount = 4500m,
            Unit = "g",
            IngredientKind = "Malt",
            Position = 0,
            Stage = "Mash",
            CreatedAt = now.AddDays(-1),
        };
        var rootStep = new RecipeStepRow
        {
            Id = rootStepId,
            UserId = ownerId,
            RecipeVersionId = v1Id,
            Kind = "Timed",
            Position = 0,
            Name = "Mash",
            DurationSeconds = 3600,
            CreatedAt = now.AddDays(-1),
        };
        var childStep = new RecipeStepRow
        {
            Id = childStepId,
            UserId = ownerId,
            RecipeVersionId = v1Id,
            ParentStepId = rootStepId,
            IngredientId = ing1Id,
            Kind = "Action",
            Position = 0,
            Name = "Dough in",
            CreatedAt = now.AddDays(-1),
        };

        var uow = new RecipeCapturingUnitOfWork();
        uow.RegisterTable([ActiveUser(ownerId, now.AddDays(-2))]);
        uow.RegisterTable([
            ActiveBeerStyle(styleId, "3B", "Old Style"),
            ActiveBeerStyle(newStyleId, "18B", "American Pale Ale"),
        ]);
        uow.RegisterTable([recipeRow]);
        uow.RegisterTable([versionRow]);
        uow.RegisterTable([ingRow]);
        uow.RegisterTable([rootStep, childStep]);

        var repo = CreateRepository(uow, now);

        // 1. Root-only update -> CreatedNewRevision = false.
        var rootOnly = await repo.UpdateRecipeMetadataAsync(
            ownerId,
            new PreparedUpdateRecipeMetadata(
                "meta-1",
                validRequestHash,
                recipeId,
                1L,
                RecipeFieldPatch<string>.Set("Renamed Ale"),
                RecipeFieldPatch<string>.Set("Public"),
                RecipeFieldPatch<string?>.Set("Note"),
                RecipeFieldPatch<string?>.Unchanged,
                RecipeFieldPatch<Guid?>.Unchanged,
                RecipeFieldPatch<PreparedRecipeSource>.Unchanged
            )
        );
        Assert.True(rootOnly.IsSuccess, $"Unexpected error: {rootOnly.Error}");
        Assert.False(rootOnly.Value!.CreatedNewRevision);
        Assert.Equal("Renamed Ale", rootOnly.Value.Recipe.Recipe.Name);
        Assert.Equal("Pale Ale", rootOnly.Value.Recipe.Version.NameSnapshot);
        Assert.Equal(v1Id, rootOnly.Value.Recipe.CurrentVersionId);
        Assert.Equal(2L, rootOnly.Value.Recipe.Recipe.ConcurrencyVersion);

        // Replay UpdateRecipeMetadataAsync without commit.
        uow.RegisterTable([
            new DomainOperationRow
            {
                Id = rootOnly.Value.OperationId,
                UserId = ownerId,
                Kind = "UpdateRecipeMetadata",
                IdempotencyKey = "meta-1",
                RequestHash = validRequestHash,
                Status = "Committed",
                CommittedAt = rootOnly.Value.CommittedAt,
                CreatedAt = rootOnly.Value.CommittedAt,
                UpdatedAt = rootOnly.Value.CommittedAt,
                ConcurrencyVersion = 1L,
            },
        ]);
        using var metaAuditDoc = JsonDocument.Parse(uow.CapturedAuditJson[0]);
        uow.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = rootOnly.Value.OperationId,
                EntityKind = "Recipe",
                EntityId = recipeId,
                Action = "RecipeMetadataUpdated",
                Details = metaAuditDoc,
                CreatedAt = rootOnly.Value.CommittedAt,
            },
        ]);
        var commitsBeforeMetaReplay = uow.CommitCallCount;
        var rollbacksCleanBeforeMetaReplay = uow.RollbackCleanCallCount;
        var metaReplay = await repo.UpdateRecipeMetadataAsync(
            ownerId,
            new PreparedUpdateRecipeMetadata(
                "meta-1",
                validRequestHash,
                recipeId,
                1L,
                RecipeFieldPatch<string>.Set("Renamed Ale"),
                RecipeFieldPatch<string>.Set("Public"),
                RecipeFieldPatch<string?>.Set("Note"),
                RecipeFieldPatch<string?>.Unchanged,
                RecipeFieldPatch<Guid?>.Unchanged,
                RecipeFieldPatch<PreparedRecipeSource>.Unchanged
            )
        );
        Assert.True(metaReplay.IsSuccess, $"Unexpected replay error: {metaReplay.Error}");
        Assert.True(metaReplay.Value!.WasReplayed);
        Assert.Equal(commitsBeforeMetaReplay, uow.CommitCallCount);
        Assert.Equal(rollbacksCleanBeforeMetaReplay + 1, uow.RollbackCleanCallCount);

        // 2. Style update -> CreatedNewRevision = true, clones ingredients + hierarchical steps cleanly.
        var styleUpdate = await repo.UpdateRecipeMetadataAsync(
            ownerId,
            new PreparedUpdateRecipeMetadata(
                "meta-2",
                validRequestHash,
                recipeId,
                2L,
                RecipeFieldPatch<string>.Unchanged,
                RecipeFieldPatch<string>.Unchanged,
                RecipeFieldPatch<string?>.Unchanged,
                RecipeFieldPatch<string?>.Unchanged,
                RecipeFieldPatch<Guid?>.Set(newStyleId),
                RecipeFieldPatch<PreparedRecipeSource>.Set(
                    new PreparedRecipeSource(
                        "Book",
                        null,
                        "Brewing Classic Styles",
                        null,
                        null,
                        null
                    )
                )
            )
        );
        Assert.True(styleUpdate.IsSuccess, $"Unexpected error: {styleUpdate.Error}");
        Assert.True(styleUpdate.Value!.CreatedNewRevision);
        Assert.Equal(2, styleUpdate.Value.Recipe.Version.RevisionNumber);
        Assert.Equal(v1Id, styleUpdate.Value.Recipe.Version.ParentVersionId);
        Assert.Equal("18B", styleUpdate.Value.Recipe.Version.BeerStyle!.Code);
        Assert.Equal("Book", styleUpdate.Value.Recipe.Source.SourceKind);
        Assert.Equal(3L, styleUpdate.Value.Recipe.Recipe.ConcurrencyVersion);

        var clonedIng = Assert.Single(styleUpdate.Value.Recipe.Ingredients);
        Assert.NotEqual(ing1Id, clonedIng.IngredientId);
        var clonedRoot = Assert.Single(styleUpdate.Value.Recipe.Steps, s => s.ParentStepId is null);
        var clonedChild = Assert.Single(
            styleUpdate.Value.Recipe.Steps,
            s => s.ParentStepId is not null
        );
        Assert.Equal(clonedRoot.StepId, clonedChild.ParentStepId);
        Assert.Equal(clonedIng.IngredientId, clonedChild.IngredientId);
    }

    [Fact]
    public async Task UpdateRecipeMetadataAsync_combined_root_and_style_patch_advances_tracked_ConcurrencyVersion_once()
    {
        var now = new DateTimeOffset(2026, 12, 8, 14, 30, 0, TimeSpan.Zero);
        var recipeId = Guid.NewGuid();
        var v1Id = Guid.NewGuid();

        var recipeRow = new RecipeRow
        {
            Id = recipeId,
            UserId = ownerId,
            Name = "Before Rename",
            State = "Saved",
            Visibility = "Private",
            CurrentVersionId = v1Id,
            CreatedAt = now.AddDays(-1),
            UpdatedAt = now.AddDays(-1),
            ConcurrencyVersion = 1L,
        };
        var versionRow = new RecipeVersionRow
        {
            Id = v1Id,
            UserId = ownerId,
            RecipeId = recipeId,
            RevisionNumber = 1,
            NameSnapshot = "Before Rename",
            BeerStyleId = styleId,
            TargetVolumeMl = 20000m,
            TargetVolumeBasis = "IntoFermenter",
            SourceKind = "Manual",
            ProposalOperationId = Guid.NewGuid(),
            AcceptedAt = now.AddDays(-1),
            CreatedAt = now.AddDays(-1),
        };

        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(
                new SuppressLockCommandInterceptor(),
                new SuppressSaveChangesInterceptor()
            )
            .Options;
        await using var dbContext = OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(options, new FixedTimeProvider(now))
        );
        dbContext.Attach(recipeRow);

        var trackedUow = new TrackedRecipeUnitOfWork(
            dbContext,
            [ActiveUser(ownerId, now.AddDays(-2))],
            [
                ActiveBeerStyle(styleId, "3B", "Old Style"),
                ActiveBeerStyle(newStyleId, "18B", "American Pale Ale"),
            ],
            [recipeRow],
            [versionRow]
        );
        var repo = new RecipeWriteRepository(trackedUow, dbContext, new FixedTimeProvider(now));

        var result = await repo.UpdateRecipeMetadataAsync(
            ownerId,
            new PreparedUpdateRecipeMetadata(
                "meta-combined-tracked",
                validRequestHash,
                recipeId,
                1L,
                RecipeFieldPatch<string>.Set("After Combined Rename"),
                RecipeFieldPatch<string>.Set("Unlisted"),
                RecipeFieldPatch<string?>.Set("Updated note"),
                RecipeFieldPatch<string?>.Unchanged,
                RecipeFieldPatch<Guid?>.Set(newStyleId),
                RecipeFieldPatch<PreparedRecipeSource>.Unchanged
            )
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.True(result.Value!.CreatedNewRevision);
        Assert.Equal("After Combined Rename", result.Value.Recipe.Recipe.Name);
        Assert.Equal("After Combined Rename", result.Value.Recipe.Version.NameSnapshot);
        Assert.Equal("Unlisted", result.Value.Recipe.Recipe.Visibility);
        Assert.Equal(2L, result.Value.Recipe.Recipe.ConcurrencyVersion);
        Assert.Equal(2L, recipeRow.ConcurrencyVersion);
    }

    [Fact]
    public async Task ArchiveRecipeAsync_counts_linked_plans_prevents_double_archive_and_checks_domain_errors()
    {
        var now = new DateTimeOffset(2026, 12, 8, 15, 0, 0, TimeSpan.Zero);
        var recipeId = Guid.NewGuid();
        var v1Id = Guid.NewGuid();

        var recipeRow = new RecipeRow
        {
            Id = recipeId,
            UserId = ownerId,
            Name = "To Archive",
            State = "Saved",
            Visibility = "Private",
            CurrentVersionId = v1Id,
            CreatedAt = now.AddDays(-1),
            UpdatedAt = now.AddDays(-1),
            ConcurrencyVersion = 1L,
        };
        var versionRow = new RecipeVersionRow
        {
            Id = v1Id,
            UserId = ownerId,
            RecipeId = recipeId,
            RevisionNumber = 1,
            NameSnapshot = "To Archive",
            SourceKind = "Manual",
            ProposalOperationId = Guid.NewGuid(),
            AcceptedAt = now.AddDays(-1),
            CreatedAt = now.AddDays(-1),
        };

        var uow = new RecipeCapturingUnitOfWork();
        uow.RegisterTable([ActiveUser(ownerId, now.AddDays(-2))]);
        uow.RegisterTable([
            ActiveBeerStyle(styleId, "3B", "Active", isActive: true),
            ActiveBeerStyle(inactiveStyleId, "99Z", "Inactive", isActive: false),
        ]);
        uow.RegisterTable([
            ActiveCanonical(inactiveCanonicalId, "Hop", "Old Hop", isActive: false),
            ActiveCanonical(maltCanonicalId, "Malt", "Pilsner", isActive: true),
        ]);
        uow.RegisterTable([recipeRow]);
        uow.RegisterTable([versionRow]);
        uow.RegisterTable([
            new BrewPlanRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                SourceRecipeVersionId = v1Id,
                SourceRecipeName = "To Archive",
                Name = "Linked Plan",
                Status = "Planned",
                SchedulePrecision = "Unscheduled",
                CurrentRevisionId = Guid.NewGuid(),
                RecipeVersion = versionRow,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new BrewPlanRow
            {
                Id = Guid.NewGuid(),
                UserId = otherOwnerId,
                SourceRecipeVersionId = v1Id,
                SourceRecipeName = "Foreign Plan",
                Name = "Foreign",
                Status = "Draft",
                SchedulePrecision = "Unscheduled",
                CurrentRevisionId = Guid.NewGuid(),
                RecipeVersion = versionRow,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);

        var repo = CreateRepository(uow, now);

        // Domain errors: inactive style, inactive canonical, kind mismatch, foreign recipe.
        var badStyle = await repo.CreateRecipeAsync(
            ownerId,
            new PreparedCreateRecipe(
                "bad-style",
                validRequestHash,
                "Test",
                "Private",
                inactiveStyleId,
                EmptyTargets(),
                null,
                new PreparedRecipeSource("Manual", null, null, null, null, null),
                [ValidMaltIngredient()],
                [],
                null,
                null
            )
        );
        Assert.Equal(CommandFailureKind.NotFound, badStyle.Error!.Kind);
        Assert.Equal("BeerStyleId", badStyle.Error.Field);

        var badCanonical = await repo.CreateRecipeAsync(
            ownerId,
            new PreparedCreateRecipe(
                "bad-can",
                validRequestHash,
                "Test",
                "Private",
                null,
                EmptyTargets(),
                null,
                new PreparedRecipeSource("Manual", null, null, null, null, null),
                [ValidMaltIngredient(canonicalId: inactiveCanonicalId)],
                [],
                null,
                null
            )
        );
        Assert.Equal(CommandFailureKind.NotFound, badCanonical.Error!.Kind);
        Assert.Equal("CanonicalIngredientId", badCanonical.Error.Field);

        var kindMismatch = await repo.CreateRecipeAsync(
            ownerId,
            new PreparedCreateRecipe(
                "bad-kind",
                validRequestHash,
                "Test",
                "Private",
                null,
                EmptyTargets(),
                null,
                new PreparedRecipeSource("Manual", null, null, null, null, null),
                [ValidMaltIngredient(canonicalId: maltCanonicalId, kind: "Hop")],
                [],
                null,
                null
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, kindMismatch.Error!.Kind);

        var foreignArch = await repo.ArchiveRecipeAsync(
            otherOwnerId,
            new PreparedArchiveRecipe("arch-foreign", validRequestHash, recipeId, 1L)
        );
        Assert.Equal(CommandFailureKind.NotFound, foreignArch.Error!.Kind);

        // Archive succeeds & counts only owner's linked plans.
        var arch = await repo.ArchiveRecipeAsync(
            ownerId,
            new PreparedArchiveRecipe("arch-1", validRequestHash, recipeId, 1L)
        );
        Assert.True(arch.IsSuccess, $"Unexpected error: {arch.Error}");
        Assert.Equal(1, arch.Value!.LinkedBrewPlanCount);
        Assert.Equal(2L, arch.Value.ConcurrencyVersion);

        // Replay ArchiveRecipeAsync without commit.
        uow.RegisterTable([
            new DomainOperationRow
            {
                Id = arch.Value.OperationId,
                UserId = ownerId,
                Kind = "ArchiveRecipe",
                IdempotencyKey = "arch-1",
                RequestHash = validRequestHash,
                Status = "Committed",
                CommittedAt = arch.Value.CommittedAt,
                CreatedAt = arch.Value.CommittedAt,
                UpdatedAt = arch.Value.CommittedAt,
                ConcurrencyVersion = 1L,
            },
        ]);
        using var archAuditDoc = JsonDocument.Parse(Assert.Single(uow.CapturedAuditJson));
        uow.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = arch.Value.OperationId,
                EntityKind = "Recipe",
                EntityId = recipeId,
                Action = "RecipeArchived",
                Details = archAuditDoc,
                CreatedAt = arch.Value.CommittedAt,
            },
        ]);
        var commitsBeforeArchReplay = uow.CommitCallCount;
        var rollbacksCleanBeforeArchReplay = uow.RollbackCleanCallCount;
        var archReplay = await repo.ArchiveRecipeAsync(
            ownerId,
            new PreparedArchiveRecipe("arch-1", validRequestHash, recipeId, 1L)
        );
        Assert.True(archReplay.IsSuccess, $"Unexpected replay error: {archReplay.Error}");
        Assert.True(archReplay.Value!.WasReplayed);
        Assert.Equal(commitsBeforeArchReplay, uow.CommitCallCount);
        Assert.Equal(rollbacksCleanBeforeArchReplay + 1, uow.RollbackCleanCallCount);

        // Second archive hits Conflict("RecipeId").
        var doubleArch = await repo.ArchiveRecipeAsync(
            ownerId,
            new PreparedArchiveRecipe("arch-2", validRequestHash, recipeId, 2L)
        );
        Assert.Equal(CommandFailureKind.Conflict, doubleArch.Error!.Kind);
        Assert.Equal("RecipeId", doubleArch.Error.Field);
    }

    private static RecipeWriteRepository CreateRepository(
        RecipeCapturingUnitOfWork uow,
        DateTimeOffset utcNow
    )
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(new SuppressLockCommandInterceptor())
            .Options;
        var dbContext = OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(options, new FixedTimeProvider(utcNow))
        );
        return new RecipeWriteRepository(uow, dbContext, new FixedTimeProvider(utcNow));
    }

    private static AppUserRow ActiveUser(Guid id, DateTimeOffset createdAt) =>
        new()
        {
            Id = id,
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
            ConcurrencyVersion = 1L,
        };

    private static BeerStyleRow ActiveBeerStyle(
        Guid id,
        string code,
        string name,
        bool isActive = true
    ) =>
        new()
        {
            Id = id,
            Standard = "BJCP",
            StandardVersion = "2021",
            DatasetRevision = "2021-v1",
            Code = code,
            Name = name,
            IsActive = isActive,
            CreatedAt = DateTimeOffset.UtcNow,
        };

    private static CalculationPolicyRow CalculationPolicy(Guid id) =>
        new()
        {
            Id = id,
            Key = "std",
            RevisionNumber = 1,
            InitialEfficiencyPercent = 75m,
            EfficiencyBasis = "IntoFermenter",
            SourceDocumentVersionId = Guid.NewGuid(),
            Description = "Std",
            CreatedAt = DateTimeOffset.UtcNow,
        };

    private static CanonicalIngredientRow ActiveCanonical(
        Guid id,
        string kind,
        string name,
        bool isActive = true
    ) =>
        new()
        {
            Id = id,
            CanonicalKey = name.ToLowerInvariant().Replace(' ', '-'),
            Kind = kind,
            Name = name,
            Aliases = [],
            IsActive = isActive,
            DefaultStockMode = "Strict",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            ConcurrencyVersion = 1L,
        };

    private static PreparedRecipeTargets EmptyTargets() =>
        new(null, null, null, null, null, null, null, null, null);

    private static PreparedRecipeIngredient ValidMaltIngredient(
        string? clientKey = "m1",
        Guid? canonicalId = null,
        string kind = "Malt"
    ) =>
        new(
            clientKey,
            canonicalId,
            "Pilsner Malt",
            4500m,
            "g",
            kind,
            0,
            "Mash",
            null,
            null,
            null,
            null,
            null,
            null,
            3.5m,
            80m,
            "AsIs",
            null,
            null,
            null,
            null,
            null
        );

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class RecipeCapturingUnitOfWork : IUnitOfWork
    {
        private readonly RepositoryTestUnitOfWork inner = new();
        private readonly List<string> capturedAuditJson = [];
        private readonly HashSet<Guid> capturedAuditIds = [];
        public List<(
            string? RecipeState,
            Guid? CurrentVersionId,
            long? ConcurrencyVersion,
            int StepsCount
        )> PhaseStates { get; } = [];

        public IReadOnlyList<string> CapturedAuditJson => this.capturedAuditJson;

        public void RegisterTable<T>(IEnumerable<T> rows)
            where T : class => this.inner.RegisterTable(rows);

        public IRepository<T> GetRepository<T>()
            where T : class => this.inner.GetRepository<T>();

        public IQueryable<T> GetTable<T>()
            where T : class => this.inner.GetTable<T>();

        public void Add<T>(T entity)
            where T : class => this.inner.Add(entity);

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class => this.inner.AddRange(entities);

        public void Remove<T>(T entity)
            where T : class => this.inner.Remove(entity);

        public void RemoveRange<T>(IEnumerable<T> entities)
            where T : class => this.inner.RemoveRange(entities);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            var latestRecipe = this.inner.AddedEntities.OfType<RecipeRow>().LastOrDefault();
            var stepCount = this.inner.AddedEntities.OfType<RecipeStepRow>().Count();
            this.PhaseStates.Add(
                (
                    latestRecipe?.State,
                    latestRecipe?.CurrentVersionId,
                    latestRecipe?.ConcurrencyVersion,
                    stepCount
                )
            );

            foreach (var audit in this.inner.AddedEntities.OfType<DomainAuditRow>())
            {
                if (this.capturedAuditIds.Add(audit.Id) && audit.Details is not null)
                {
                    this.capturedAuditJson.Add(JsonSerializer.Serialize(audit.Details.RootElement));
                }
            }

            return this.inner.SaveChangesAsync(cancellationToken);
        }

        public int CommitCallCount { get; private set; }
        public int RollbackCleanCallCount { get; private set; }

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        ) => Task.FromResult<IUnitOfWorkTransaction>(new CapturingTransaction(this));

        private sealed class CapturingTransaction(RecipeCapturingUnitOfWork owner)
            : IUnitOfWorkTransaction
        {
            public Task CommitAsync(CancellationToken cancellationToken = default)
            {
                owner.CommitCallCount++;
                return owner.SaveChangesAsync(cancellationToken);
            }

            public Task RollbackAsync(CancellationToken cancellationToken = default) =>
                Task.CompletedTask;

            public Task RollbackCleanAsync(CancellationToken cancellationToken = default)
            {
                owner.RollbackCleanCallCount++;
                return Task.CompletedTask;
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => this.inner.ExecuteAsync(action, cancellationToken);

        public ValueTask DisposeAsync() => this.inner.DisposeAsync();
    }

    private sealed class SuppressSaveChangesInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            eventData.Context!.ChangeTracker.AcceptAllChanges();
            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(1));
        }
    }

    private sealed class TrackedRecipeUnitOfWork(
        BrewBotDbContext dbContext,
        IReadOnlyList<AppUserRow> users,
        IReadOnlyList<BeerStyleRow> styles,
        IReadOnlyList<RecipeRow> recipes,
        IReadOnlyList<RecipeVersionRow> versions
    ) : IUnitOfWork
    {
        public IRepository<T> GetRepository<T>()
            where T : class => throw new NotSupportedException();

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (typeof(T) == typeof(AppUserRow))
            {
                return users.Cast<T>().AsTestAsyncQueryable();
            }

            if (typeof(T) == typeof(BeerStyleRow))
            {
                return styles.Cast<T>().AsTestAsyncQueryable();
            }

            if (typeof(T) == typeof(RecipeRow))
            {
                return recipes.Cast<T>().AsTestAsyncQueryable();
            }

            if (typeof(T) == typeof(RecipeVersionRow))
            {
                return versions.Cast<T>().AsTestAsyncQueryable();
            }

            return Enumerable.Empty<T>().AsTestAsyncQueryable();
        }

        public void Add<T>(T entity)
            where T : class => dbContext.Add(entity);

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class => dbContext.AddRange(entities);

        public void Remove<T>(T entity)
            where T : class => dbContext.Remove(entity);

        public void RemoveRange<T>(IEnumerable<T> entities)
            where T : class => dbContext.RemoveRange(entities);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            dbContext.SaveChangesAsync(cancellationToken);

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        ) => Task.FromResult<IUnitOfWorkTransaction>(new DummyTransaction(this));

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private sealed class DummyTransaction(TrackedRecipeUnitOfWork owner)
            : IUnitOfWorkTransaction
        {
            public Task CommitAsync(CancellationToken cancellationToken = default) =>
                owner.SaveChangesAsync(cancellationToken);

            public Task RollbackAsync(CancellationToken cancellationToken = default) =>
                Task.CompletedTask;

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class SuppressLockCommandInterceptor : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));
    }

    private sealed class SuppressOpenDbConnection : DbConnection
    {
        private string connectionString = "Host=localhost;Database=unused";

        [AllowNull]
        public override string ConnectionString
        {
            get => this.connectionString;
            set => this.connectionString = value ?? string.Empty;
        }

        public override string Database => "unused";
        public override string DataSource => "localhost";
        public override string ServerVersion => "18.6";
        public override System.Data.ConnectionState State => System.Data.ConnectionState.Open;

        public override void ChangeDatabase(string databaseName) { }

        public override void Close() { }

        public override void Open() { }

        public override Task OpenAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        protected override DbTransaction BeginDbTransaction(
            System.Data.IsolationLevel isolationLevel
        ) => throw new NotSupportedException();

        protected override DbCommand CreateDbCommand() => new SuppressDbCommand(this);
    }

    private sealed class SuppressDbCommand(DbConnection connection) : DbCommand
    {
        private readonly DbParameterCollection parameters = new SuppressParameterCollection();

        [AllowNull]
        public override string CommandText { get; set; } = string.Empty;
        public override int CommandTimeout { get; set; }
        public override System.Data.CommandType CommandType { get; set; }
        public override bool DesignTimeVisible { get; set; }
        public override System.Data.UpdateRowSource UpdatedRowSource { get; set; }

        [AllowNull]
        protected override DbConnection DbConnection { get; set; } = connection;
        protected override DbParameterCollection DbParameterCollection => this.parameters;
        protected override DbTransaction? DbTransaction { get; set; }

        public override void Cancel() { }

        public override int ExecuteNonQuery() => 0;

        public override object? ExecuteScalar() => null;

        public override void Prepare() { }

        protected override DbParameter CreateDbParameter() => new SuppressDbParameter();

        protected override DbDataReader ExecuteDbDataReader(System.Data.CommandBehavior behavior) =>
            throw new NotSupportedException();
    }

    private sealed class SuppressDbParameter : DbParameter
    {
        public override System.Data.DbType DbType { get; set; }
        public override System.Data.ParameterDirection Direction { get; set; }
        public override bool IsNullable { get; set; }

        [AllowNull]
        public override string ParameterName { get; set; } = string.Empty;

        [AllowNull]
        public override string SourceColumn { get; set; } = string.Empty;
        public override object? Value { get; set; }
        public override bool SourceColumnNullMapping { get; set; }
        public override int Size { get; set; }

        public override void ResetDbType() { }
    }

    private sealed class SuppressParameterCollection : DbParameterCollection
    {
        private readonly List<object> items = [];
        public override int Count => this.items.Count;
        public override object SyncRoot => this.items;

        public override int Add(object value)
        {
            this.items.Add(value);
            return this.items.Count - 1;
        }

        public override void AddRange(Array values)
        {
            foreach (var v in values)
            {
                this.items.Add(v!);
            }
        }

        public override void Clear() => this.items.Clear();

        public override bool Contains(object value) => this.items.Contains(value);

        public override bool Contains(string value) => false;

        public override void CopyTo(Array array, int index) =>
            this.items.ToArray().CopyTo(array, index);

        public override System.Collections.IEnumerator GetEnumerator() =>
            this.items.GetEnumerator();

        public override int IndexOf(object value) => this.items.IndexOf(value);

        public override int IndexOf(string parameterName) => -1;

        public override void Insert(int index, object value) => this.items.Insert(index, value);

        public override void Remove(object value) => this.items.Remove(value);

        public override void RemoveAt(int index) => this.items.RemoveAt(index);

        public override void RemoveAt(string parameterName) { }

        protected override DbParameter GetParameter(int index) => (DbParameter)this.items[index];

        protected override DbParameter GetParameter(string parameterName) =>
            throw new NotSupportedException();

        protected override void SetParameter(int index, DbParameter value) =>
            this.items[index] = value;

        protected override void SetParameter(string parameterName, DbParameter value) { }
    }
}
