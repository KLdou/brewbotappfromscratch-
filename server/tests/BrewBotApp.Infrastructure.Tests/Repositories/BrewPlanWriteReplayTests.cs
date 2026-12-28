using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Application.BrewPlans.Models.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.BrewingCalculations.Volumes;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewPlanWriteReplayTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid otherOwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    private static readonly Guid sourceRecipeVersionId = Guid.Parse(
        "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1"
    );
    private static readonly Guid styleId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc1");
    private static readonly Guid policyId = Guid.Parse("dddddddd-dddd-dddd-dddd-ddddddddddd1");
    private static readonly Guid maltCanonicalId = Guid.Parse(
        "eeeeeeee-eeee-eeee-eeee-eeeeeeeeeee1"
    );
    private static readonly Guid hopCanonicalId = Guid.Parse(
        "eeeeeeee-eeee-eeee-eeee-eeeeeeeeeee2"
    );
    private static readonly Guid acidCanonicalId = Guid.Parse(
        "eeeeeeee-eeee-eeee-eeee-eeeeeeeeeee3"
    );
    private static readonly Guid kettleId = Guid.Parse("ffffffff-ffff-ffff-ffff-fffffffffff1");
    private static readonly Guid powerId = Guid.Parse("ffffffff-ffff-ffff-ffff-fffffffffff2");
    private static readonly Guid waterProfileId = Guid.Parse(
        "99999999-9999-9999-9999-999999999991"
    );
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888881");
    private static readonly Guid planId = Guid.Parse("77777777-7777-7777-7777-777777777771");
    private static readonly Guid revision1Id = Guid.Parse("77777777-7777-7777-7777-777777777772");
    private static readonly string validHash = new('a', 64);
    private static readonly string otherHash = new('b', 64);

    [Fact]
    public async Task Boundary_guards_reject_null_dependencies_cancelled_empty_owner_and_null_commands()
    {
        var uow = new BrewPlanCapturingUnitOfWork();
        var db = CreateDummyDbContext(DateTimeOffset.UtcNow);
        var calc = new BrewVolumeAndEquipmentCalculator();
        var time = new FixedTimeProvider(DateTimeOffset.UtcNow);

        Assert.Throws<ArgumentNullException>(() =>
            new BrewPlanWriteRepository(null!, db, calc, time)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewPlanWriteRepository(uow, null!, calc, time)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewPlanWriteRepository(uow, db, null!, time)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewPlanWriteRepository(uow, db, calc, null!)
        );

        var repo = new BrewPlanWriteRepository(uow, db, calc, time);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var create = ValidCreateCommand("k-create");
        var update = new PreparedUpdateBrewPlanDraft(
            "k-update",
            validHash,
            planId,
            1L,
            BrewPlanFieldPatch<string>.Set("Renamed"),
            BrewPlanFieldPatch<string?>.Unchanged,
            BrewPlanFieldPatch<string>.Unchanged,
            BrewPlanFieldPatch<PreparedBrewPlanTargets?>.Unchanged,
            BrewPlanFieldPatch<Guid?>.Unchanged,
            BrewPlanFieldPatch<Guid?>.Unchanged,
            null,
            null
        );
        var equip = new PreparedSetBrewPlanEquipment("k-eq", validHash, planId, 1L, [], null);
        var water = new PreparedSetBrewPlanWater("k-wa", validHash, planId, 1L, [], null);
        var sub = new PreparedApplyBrewPlanSubstitution(
            "k-sub",
            validHash,
            planId,
            1L,
            Guid.NewGuid(),
            "Magnum",
            10m,
            "g",
            "Package",
            "Tracked",
            hopCanonicalId,
            null,
            null,
            "Hop",
            "Boil",
            null,
            null,
            "Pellet",
            null,
            12m,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null
        );

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.CreateDraftPlanAsync(ownerId, create, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.UpdateDraftPlanAsync(ownerId, update, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.SetDraftEquipmentAsync(ownerId, equip, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.SetDraftWaterAsync(ownerId, water, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.ApplyDraftSubstitutionAsync(ownerId, sub, cts.Token)
        );

        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.CreateDraftPlanAsync(Guid.Empty, create)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.CreateDraftPlanAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.UpdateDraftPlanAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.SetDraftEquipmentAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.SetDraftWaterAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.ApplyDraftSubstitutionAsync(ownerId, null!)
        );
    }

    [Fact]
    public async Task CreateDraftPlanAsync_persists_five_phases_with_topological_step_waves_and_replays_cleanly()
    {
        var now = new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
        var uow = new BrewPlanCapturingUnitOfWork();
        SeedBaseTables(uow, now);
        var repo = CreateRepository(uow, now);

        var command = ValidCreateCommand("create-5-phase");
        var res = await repo.CreateDraftPlanAsync(ownerId, command);

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.False(res.Value!.WasReplayed);
        Assert.Equal(1L, res.Value.PlanDetails.Metadata.ConcurrencyVersion);
        Assert.Equal("Draft", res.Value.PlanDetails.Metadata.Status);
        Assert.Equal(2, res.Value.PlanDetails.Steps.Count);
        Assert.Null(res.Value.PlanDetails.Steps[0].ParentStepId);
        Assert.Equal(
            res.Value.PlanDetails.Steps[0].StepId,
            res.Value.PlanDetails.Steps[1].ParentStepId
        );

        // 6 saves: Phase1 Op(Prepared) -> Phase2 Plan(Draft) -> Phase3 Rev+Children -> Phase4 Wave0 -> Phase4 Wave1 -> Phase5 Op(Committed)+Audit
        Assert.Equal(6, uow.PhaseStates.Count);
        Assert.Equal("Prepared", uow.PhaseStates[0].OperationStatus);
        Assert.Null(uow.PhaseStates[0].PlanStatus);
        Assert.Equal("Draft", uow.PhaseStates[1].PlanStatus);
        Assert.Equal(1, uow.PhaseStates[2].RevisionCount);
        Assert.Equal(0, uow.PhaseStates[2].StepCount);
        Assert.Equal(1, uow.PhaseStates[3].StepCount);
        Assert.Equal(2, uow.PhaseStates[4].StepCount);
        Assert.Equal("Committed", uow.PhaseStates[5].OperationStatus);
        Assert.Single(uow.CapturedAuditJson);

        // Replaying with the same key & hash returns identical snapshot with WasReplayed = true
        uow.RegisterTable([
            new DomainOperationRow
            {
                Id = res.Value.OperationId,
                UserId = ownerId,
                Kind = "CreateBrewPlanDraft",
                IdempotencyKey = command.IdempotencyKey,
                RequestHash = command.RequestHash,
                Status = "Committed",
                TargetPlanId = res.Value.PlanDetails.Metadata.PlanId,
                CommittedAt = now,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);
        uow.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = res.Value.OperationId,
                EntityKind = "BrewPlan",
                EntityId = res.Value.PlanDetails.Metadata.PlanId,
                Action = "BrewPlanDraftCreated",
                Details = JsonDocument.Parse(uow.CapturedAuditJson[0]),
                CreatedAt = now,
            },
        ]);

        var commitsBeforeReplay = uow.CommitCallCount;
        var rollbacksCleanBeforeReplay = uow.RollbackCleanCallCount;
        var replay = await repo.CreateDraftPlanAsync(ownerId, command);
        Assert.True(replay.IsSuccess, $"Unexpected replay error: {replay.Error}");
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(commitsBeforeReplay, uow.CommitCallCount);
        Assert.Equal(rollbacksCleanBeforeReplay + 1, uow.RollbackCleanCallCount);
        Assert.Equal(res.Value.OperationId, replay.Value.OperationId);
        Assert.Equal(
            res.Value.PlanDetails.Metadata.PlanId,
            replay.Value.PlanDetails.Metadata.PlanId
        );

        // Same key with mismatched RequestHash -> Conflict("IdempotencyKey")
        var hashConflict = await repo.CreateDraftPlanAsync(
            ownerId,
            command with
            {
                RequestHash = otherHash,
            }
        );
        Assert.False(hashConflict.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, hashConflict.Error!.Kind);
        Assert.Equal("IdempotencyKey", hashConflict.Error.Field);
    }

    [Fact]
    public async Task Draft_update_guards_reject_cross_owner_non_draft_archived_frozen_and_stale_version()
    {
        var now = new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
        var uow = new BrewPlanCapturingUnitOfWork();
        SeedBaseTables(uow, now);

        var nonDraftId = Guid.NewGuid();
        var archivedId = Guid.NewGuid();
        var frozenId = Guid.NewGuid();
        uow.RegisterTable([
            DraftPlanRow(planId, ownerId, revision1Id, status: "Draft", version: 2L, now: now),
            DraftPlanRow(
                nonDraftId,
                ownerId,
                revision1Id,
                status: "Planned",
                version: 1L,
                now: now
            ),
            new BrewPlanRow
            {
                Id = archivedId,
                UserId = ownerId,
                SourceRecipeVersionId = sourceRecipeVersionId,
                SourceRecipeName = "Base Recipe",
                Name = "Archived",
                Status = "Draft",
                SchedulePrecision = "Unscheduled",
                CurrentRevisionId = revision1Id,
                CreatedAt = now,
                UpdatedAt = now,
                ArchivedAt = now,
                ConcurrencyVersion = 1L,
            },
            new BrewPlanRow
            {
                Id = frozenId,
                UserId = ownerId,
                SourceRecipeVersionId = sourceRecipeVersionId,
                SourceRecipeName = "Base Recipe",
                Name = "Frozen",
                Status = "Draft",
                SchedulePrecision = "Unscheduled",
                CurrentRevisionId = revision1Id,
                FrozenAt = now,
                FrozenRevisionId = revision1Id,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);

        var repo = CreateRepository(uow, now);

        var foreign = await repo.UpdateDraftPlanAsync(
            otherOwnerId,
            RootRenameCommand("g-foreign", planId, 2L)
        );
        Assert.Equal(CommandFailureKind.NotFound, foreign.Error!.Kind);

        var nonDraft = await repo.SetDraftEquipmentAsync(
            ownerId,
            new PreparedSetBrewPlanEquipment("g-nondraft", validHash, nonDraftId, 1L, [], null)
        );
        Assert.Equal(CommandFailureKind.Conflict, nonDraft.Error!.Kind);
        Assert.Equal("Status", nonDraft.Error.Field);

        var archived = await repo.SetDraftWaterAsync(
            ownerId,
            new PreparedSetBrewPlanWater("g-archived", validHash, archivedId, 1L, [], null)
        );
        Assert.Equal(CommandFailureKind.Conflict, archived.Error!.Kind);
        Assert.Equal("ArchivedAt", archived.Error.Field);

        var frozen = await repo.UpdateDraftPlanAsync(
            ownerId,
            RootRenameCommand("g-frozen", frozenId, 1L)
        );
        Assert.Equal(CommandFailureKind.Conflict, frozen.Error!.Kind);
        Assert.Equal("Status", frozen.Error.Field);

        var stale = await repo.UpdateDraftPlanAsync(
            ownerId,
            RootRenameCommand("g-stale", planId, 1L)
        );
        Assert.Equal(CommandFailureKind.Conflict, stale.Error!.Kind);
        Assert.Equal("ExpectedConcurrencyVersion", stale.Error.Field);
    }

    [Fact]
    public async Task All_five_commands_handle_corrupt_audit_and_four_update_commands_replay_cleanly()
    {
        var now = new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
        var uow = new BrewPlanCapturingUnitOfWork();
        SeedBaseTables(uow, now);

        var existingIngId = Guid.NewGuid();
        var existingStepId = Guid.NewGuid();
        var existingWaterGroupId = Guid.NewGuid();
        var existingWaterAddId = Guid.NewGuid();

        var plan = DraftPlanRow(planId, ownerId, revision1Id, "Draft", 1L, now);
        var rev = RevisionRow(planId, revision1Id, ownerId, 1, now);
        var hopIng = HopIngredientRow(planId, revision1Id, existingIngId, ownerId, now);
        var step = new BrewPlanStepRow
        {
            Id = existingStepId,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = revision1Id,
            SourceRecipeVersionId = sourceRecipeVersionId,
            IngredientId = existingIngId,
            Kind = "Action",
            Position = 0,
            Name = "Add Hop",
            CreatedAt = now,
        };
        var wg = new BrewPlanWaterRow
        {
            Id = existingWaterGroupId,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = revision1Id,
            Kind = "Mash",
            TreatmentState = "NotCalculated",
            CreatedAt = now,
        };
        var wa = new BrewPlanWaterAdditionRow
        {
            Id = existingWaterAddId,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = revision1Id,
            WaterGroupId = existingWaterGroupId,
            IngredientId = existingIngId,
            CreatedAt = now,
        };

        uow.RegisterTable([plan]);
        uow.RegisterTable([rev]);
        uow.RegisterTable([hopIng]);
        uow.RegisterTable([step]);
        uow.RegisterTable([wg]);
        uow.RegisterTable([wa]);

        var repo = CreateRepository(uow, now);

        // 1. UpdateDraftPlanAsync root-only -> CreatedNewRevision=false
        var rootCmd = RootRenameCommand("upd-root", planId, 1L);
        var rootRes = await repo.UpdateDraftPlanAsync(ownerId, rootCmd);
        Assert.True(rootRes.IsSuccess, $"Unexpected error: {rootRes.Error}");
        Assert.False(rootRes.Value!.CreatedNewRevision);
        Assert.Equal(2L, rootRes.Value.PlanDetails.Metadata.ConcurrencyVersion);

        // 2. SetDraftEquipmentAsync (plan version now 2L) -> captures occupancy & capacity warning
        var eqCmd = new PreparedSetBrewPlanEquipment(
            "set-eq",
            validHash,
            planId,
            2L,
            [new PreparedBrewPlanEquipmentSelection(kettleId, "Boil", powerId)],
            "Equipment Rev"
        );
        var eqRes = await repo.SetDraftEquipmentAsync(ownerId, eqCmd);
        Assert.True(eqRes.IsSuccess, $"Unexpected error: {eqRes.Error}");
        Assert.Equal(3L, eqRes.Value!.ConcurrencyVersion);
        Assert.Contains(eqRes.Value.EquipmentWarnings, w => w.WarningCode == "EquipmentOccupied");
        Assert.Single(eqRes.Value.Equipment);
        Assert.Equal(3500, eqRes.Value.Equipment[0].Watts);

        // Sync rev2 cloned entities into fake UoW tables so Step 3 operates on CurrentRevisionId = eqRes.Value.RevisionId
        uow.RegisterTable<BrewPlanRevisionRow>([
            rev,
            .. uow.AddedEntities.OfType<BrewPlanRevisionRow>(),
        ]);
        uow.RegisterTable<BrewPlanIngredientRow>([
            hopIng,
            .. uow.AddedEntities.OfType<BrewPlanIngredientRow>(),
        ]);
        uow.RegisterTable<BrewPlanStepRow>([step, .. uow.AddedEntities.OfType<BrewPlanStepRow>()]);
        uow.RegisterTable<BrewPlanWaterRow>([wg, .. uow.AddedEntities.OfType<BrewPlanWaterRow>()]);
        uow.RegisterTable<BrewPlanWaterAdditionRow>([
            wa,
            .. uow.AddedEntities.OfType<BrewPlanWaterAdditionRow>(),
        ]);
        var rev2IngId = uow
            .AddedEntities.OfType<BrewPlanIngredientRow>()
            .Single(i => i.PlanRevisionId == eqRes.Value.RevisionId)
            .Id;

        // 3. ApplyDraftSubstitutionAsync (version now 3L) -> re-links cloned step and water addition IngredientId
        var subCmd = new PreparedApplyBrewPlanSubstitution(
            "apply-sub",
            validHash,
            planId,
            3L,
            rev2IngId,
            "Magnum Substitution",
            20m,
            "g",
            "Package",
            "Tracked",
            hopCanonicalId,
            null,
            null,
            "Hop",
            "Boil",
            "Hallertau",
            "DE",
            "Pellet",
            2025,
            12.0m,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            "Sub Rev"
        );
        var subRes = await repo.ApplyDraftSubstitutionAsync(ownerId, subCmd);
        Assert.True(subRes.IsSuccess, $"Unexpected error: {subRes.Error}");
        Assert.Equal(4L, subRes.Value!.ConcurrencyVersion);
        var newReplacedIngId = subRes.Value.AppliedIngredient.IngredientId;
        Assert.NotEqual(existingIngId, newReplacedIngId);
        var clonedStep = uow
            .AddedEntities.OfType<BrewPlanStepRow>()
            .Last(s => s.PlanRevisionId == subRes.Value.RevisionId);
        var clonedAddition = uow
            .AddedEntities.OfType<BrewPlanWaterAdditionRow>()
            .Last(a => a.PlanRevisionId == subRes.Value.RevisionId);
        Assert.Equal(newReplacedIngId, clonedStep.IngredientId);
        Assert.Equal(newReplacedIngId, clonedAddition.IngredientId);

        // 4. Corrupt audit on missing DomainAuditRow returns InvalidData("IdempotencyKey") across update/equipment/water/sub
        var badOpId = Guid.NewGuid();
        uow.RegisterTable<DomainOperationRow>([
            new DomainOperationRow
            {
                Id = badOpId,
                UserId = ownerId,
                Kind = "SetBrewPlanWater",
                IdempotencyKey = "bad-water-audit",
                RequestHash = validHash,
                Status = "Committed",
                TargetPlanId = planId,
                CommittedAt = now,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);
        uow.RegisterTable<DomainAuditRow>([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = badOpId,
                EntityKind = "BrewPlan",
                EntityId = planId,
                Action = "BrewPlanWaterSet",
                Details = JsonDocument.Parse("{\"schemaVersion\":999}"),
                CreatedAt = now,
            },
        ]);

        var badReplay = await repo.SetDraftWaterAsync(
            ownerId,
            new PreparedSetBrewPlanWater("bad-water-audit", validHash, planId, 4L, [], null)
        );
        Assert.False(badReplay.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, badReplay.Error!.Kind);
        Assert.Equal("IdempotencyKey", badReplay.Error.Field);

        // Verify captured audit documents replay cleanly for root update, equipment, and substitution
        Assert.Equal(3, uow.CapturedAuditJson.Count);
        RegisterCommittedReplay(
            uow,
            rootRes.Value.OperationId,
            "UpdateBrewPlanDraft",
            rootCmd.IdempotencyKey,
            rootCmd.RequestHash,
            1L,
            planId,
            "BrewPlanDraftUpdated",
            uow.CapturedAuditJson[0],
            now
        );
        var commitsBeforeReplays = uow.CommitCallCount;
        var rollbacksCleanBeforeReplays = uow.RollbackCleanCallCount;
        var rootReplay = await repo.UpdateDraftPlanAsync(ownerId, rootCmd);
        Assert.True(rootReplay.IsSuccess);
        Assert.True(rootReplay.Value!.WasReplayed);
        Assert.Equal(commitsBeforeReplays, uow.CommitCallCount);
        Assert.Equal(rollbacksCleanBeforeReplays + 1, uow.RollbackCleanCallCount);

        RegisterCommittedReplay(
            uow,
            eqRes.Value.OperationId,
            "SetBrewPlanEquipment",
            eqCmd.IdempotencyKey,
            eqCmd.RequestHash,
            2L,
            planId,
            "BrewPlanEquipmentSet",
            uow.CapturedAuditJson[1],
            now
        );
        var eqReplay = await repo.SetDraftEquipmentAsync(ownerId, eqCmd);
        Assert.True(eqReplay.IsSuccess);
        Assert.True(eqReplay.Value!.WasReplayed);
        Assert.Equal(commitsBeforeReplays, uow.CommitCallCount);
        Assert.Equal(rollbacksCleanBeforeReplays + 2, uow.RollbackCleanCallCount);

        RegisterCommittedReplay(
            uow,
            subRes.Value.OperationId,
            "ApplyBrewPlanSubstitution",
            subCmd.IdempotencyKey,
            subCmd.RequestHash,
            3L,
            planId,
            "BrewPlanSubstitutionApplied",
            uow.CapturedAuditJson[2],
            now
        );
        var subReplay = await repo.ApplyDraftSubstitutionAsync(ownerId, subCmd);
        Assert.True(subReplay.IsSuccess);
        Assert.True(subReplay.Value!.WasReplayed);
        Assert.Equal(commitsBeforeReplays, uow.CommitCallCount);
        Assert.Equal(rollbacksCleanBeforeReplays + 3, uow.RollbackCleanCallCount);
    }

    [Fact]
    public async Task SetDraftWaterAsync_drops_old_water_additions_retains_non_water_ingredients_and_replays()
    {
        var now = new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
        var uow = new BrewPlanCapturingUnitOfWork();
        SeedBaseTables(uow, now);

        var maltIngId = Guid.NewGuid();
        var oldWaterIngId = Guid.NewGuid();
        uow.RegisterTable([DraftPlanRow(planId, ownerId, revision1Id, "Draft", 1L, now)]);
        uow.RegisterTable([RevisionRow(planId, revision1Id, ownerId, 1, now)]);
        uow.RegisterTable([
            new BrewPlanIngredientRow
            {
                Id = maltIngId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                SourceRecipeVersionId = sourceRecipeVersionId,
                CanonicalIngredientId = maltCanonicalId,
                OriginalName = "Pilsner Malt",
                Amount = 4000m,
                Unit = "g",
                IngredientKind = "Malt",
                PropertyBasis = "Recipe",
                StockMode = "Tracked",
                Position = 0,
                Stage = "Mash",
                CreatedAt = now,
            },
            new BrewPlanIngredientRow
            {
                Id = oldWaterIngId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                SourceRecipeVersionId = sourceRecipeVersionId,
                CanonicalIngredientId = acidCanonicalId,
                OriginalName = "Old Lactic Acid",
                Amount = 2m,
                Unit = "ml",
                IngredientKind = "WaterAddition",
                PropertyBasis = "Recipe",
                StockMode = "Tracked",
                Position = 1,
                Stage = "Mash",
                CreatedAt = now,
            },
        ]);
        var oldWaterGroupId = Guid.NewGuid();
        uow.RegisterTable<BrewPlanWaterRow>([
            new BrewPlanWaterRow
            {
                Id = oldWaterGroupId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                Kind = "Mash",
                TreatmentState = "Calculated",
                CreatedAt = now,
            },
        ]);
        uow.RegisterTable<BrewPlanWaterAdditionRow>([
            new BrewPlanWaterAdditionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                WaterGroupId = oldWaterGroupId,
                IngredientId = oldWaterIngId,
                CreatedAt = now,
            },
        ]);

        var repo = CreateRepository(uow, now);
        var cmd = new PreparedSetBrewPlanWater(
            "set-water-replace",
            validHash,
            planId,
            1L,
            [
                new PreparedBrewPlanWaterGroup(
                    "Mash",
                    waterProfileId,
                    "RO Water",
                    18000m,
                    1m,
                    0m,
                    2m,
                    1m,
                    0m,
                    5m,
                    6.8m,
                    50m,
                    100m,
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
                    60m,
                    5m,
                    4m,
                    10m,
                    20m,
                    15m,
                    "Calculated",
                    "Manual",
                    null,
                    [
                        new PreparedBrewPlanWaterAddition(
                            null,
                            new PreparedBrewPlanIngredient(
                                null,
                                null,
                                acidCanonicalId,
                                null,
                                null,
                                "Fresh Lactic Acid 80%",
                                4.5m,
                                "ml",
                                "WaterAddition",
                                null,
                                null,
                                "Liquid",
                                null,
                                null,
                                null,
                                null,
                                null,
                                null,
                                80m,
                                "MassFraction",
                                1.2m,
                                null,
                                "Reference",
                                "Tracked",
                                0,
                                "Mash"
                            )
                        ),
                    ]
                ),
            ],
            "Water Rev 2"
        );

        var res = await repo.SetDraftWaterAsync(ownerId, cmd);
        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.Equal(2L, res.Value!.ConcurrencyVersion);
        var revId = res.Value.RevisionId;

        var revIngredients = uow
            .AddedEntities.OfType<BrewPlanIngredientRow>()
            .Where(i => i.PlanRevisionId == revId)
            .ToList();
        Assert.Equal(2, revIngredients.Count);
        Assert.Contains(revIngredients, i => i.OriginalName == "Pilsner Malt");
        Assert.Contains(revIngredients, i => i.OriginalName == "Fresh Lactic Acid 80%");
        Assert.DoesNotContain(revIngredients, i => i.OriginalName == "Old Lactic Acid");

        var group = Assert.Single(res.Value.WaterGroups);
        var addition = Assert.Single(group.Additions);
        Assert.Equal("Fresh Lactic Acid 80%", addition.Ingredient.OriginalName);

        RegisterCommittedReplay(
            uow,
            res.Value.OperationId,
            "SetBrewPlanWater",
            cmd.IdempotencyKey,
            cmd.RequestHash,
            1L,
            planId,
            "BrewPlanWaterSet",
            uow.CapturedAuditJson[0],
            now
        );
        var commitsBeforeReplay = uow.CommitCallCount;
        var rollbacksCleanBeforeReplay = uow.RollbackCleanCallCount;
        var replay = await repo.SetDraftWaterAsync(ownerId, cmd);
        Assert.True(replay.IsSuccess);
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(commitsBeforeReplay, uow.CommitCallCount);
        Assert.Equal(rollbacksCleanBeforeReplay + 1, uow.RollbackCleanCallCount);
    }

    [Fact]
    public async Task UpdateDraftPlanAsync_creates_new_revision_drops_old_water_on_ingredient_replace_and_allows_carried_inactive_style()
    {
        var now = new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
        var inactiveStyleId = Guid.NewGuid();
        var uow = new BrewPlanCapturingUnitOfWork();
        SeedBaseTables(uow, now);
        uow.RegisterTable<BeerStyleRow>([
            ActiveStyle(styleId),
            new BeerStyleRow
            {
                Id = inactiveStyleId,
                Standard = "BJCP",
                StandardVersion = "2021",
                DatasetRevision = "2021-v1",
                Code = "99A",
                Name = "Retired Style",
                IsActive = false,
                CreatedAt = now,
            },
        ]);

        var oldIngId = Guid.NewGuid();
        var oldEquipId = Guid.NewGuid();
        var oldWgId = Guid.NewGuid();
        var plan = DraftPlanRow(planId, ownerId, revision1Id, "Draft", 1L, now);
        var rev = new BrewPlanRevisionRow
        {
            Id = revision1Id,
            UserId = ownerId,
            BrewPlanId = planId,
            SourceRecipeVersionId = sourceRecipeVersionId,
            RevisionNumber = 1,
            NameSnapshot = "Rev 1",
            TargetVolumeMl = 20000m,
            TargetVolumeBasis = "IntoFermenter",
            EfficiencyPercent = 75m,
            EfficiencyBasis = "IntoFermenter",
            BeerStyleId = inactiveStyleId,
            CalculationPolicyId = policyId,
            OperationId = Guid.NewGuid(),
            CreatedAt = now,
        };
        var oldIng = HopIngredientRow(planId, revision1Id, oldIngId, ownerId, now);
        var oldEq = new BrewPlanEquipmentRow
        {
            Id = oldEquipId,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = revision1Id,
            EquipmentId = kettleId,
            PowerId = powerId,
            Role = "Boil",
            NameSnapshot = "Kettle 20L",
            CapacityMl = 20000m,
            CreatedAt = now,
        };
        var oldWg = new BrewPlanWaterRow
        {
            Id = oldWgId,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = revision1Id,
            Kind = "Mash",
            TreatmentState = "NotCalculated",
            CreatedAt = now,
        };
        var oldWa = new BrewPlanWaterAdditionRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = revision1Id,
            WaterGroupId = oldWgId,
            IngredientId = oldIngId,
            CreatedAt = now,
        };

        uow.RegisterTable<BrewPlanRow>([plan]);
        uow.RegisterTable<BrewPlanRevisionRow>([rev]);
        uow.RegisterTable<BrewPlanIngredientRow>([oldIng]);
        uow.RegisterTable<BrewPlanEquipmentRow>([oldEq]);
        uow.RegisterTable<BrewPlanWaterRow>([oldWg]);
        uow.RegisterTable<BrewPlanWaterAdditionRow>([oldWa]);

        var repo = CreateRepository(uow, now);

        // Explicitly assigning an inactive BeerStyleId is rejected with NotFound("BeerStyleId")
        var explicitInactive = await repo.UpdateDraftPlanAsync(
            ownerId,
            new PreparedUpdateBrewPlanDraft(
                "upd-explicit-inactive",
                validHash,
                planId,
                1L,
                BrewPlanFieldPatch<string>.Unchanged,
                BrewPlanFieldPatch<string?>.Unchanged,
                BrewPlanFieldPatch<string>.Unchanged,
                BrewPlanFieldPatch<PreparedBrewPlanTargets?>.Unchanged,
                BrewPlanFieldPatch<Guid?>.Set(inactiveStyleId),
                BrewPlanFieldPatch<Guid?>.Unchanged,
                null,
                null
            )
        );
        Assert.False(explicitInactive.IsSuccess);
        Assert.Equal(CommandFailureKind.NotFound, explicitInactive.Error!.Kind);
        Assert.Equal("BeerStyleId", explicitInactive.Error.Field);

        // Carrying forward previously assigned inactive BeerStyleId while replacing Ingredients & Steps succeeds cleanly
        var updateCmd = new PreparedUpdateBrewPlanDraft(
            "upd-new-rev",
            validHash,
            planId,
            1L,
            BrewPlanFieldPatch<string>.Unchanged,
            BrewPlanFieldPatch<string?>.Unchanged,
            BrewPlanFieldPatch<string>.Set("Adapted Rev 2"),
            BrewPlanFieldPatch<PreparedBrewPlanTargets?>.Set(
                new PreparedBrewPlanTargets(
                    25000m,
                    "IntoFermenter",
                    13.0m,
                    null,
                    null,
                    38m,
                    null,
                    76m,
                    "IntoFermenter"
                )
            ),
            BrewPlanFieldPatch<Guid?>.Unchanged,
            BrewPlanFieldPatch<Guid?>.Unchanged,
            [
                new PreparedBrewPlanIngredient(
                    null,
                    null,
                    maltCanonicalId,
                    null,
                    null,
                    "Replaced Pilsner Malt",
                    5200m,
                    "g",
                    "Malt",
                    null,
                    null,
                    "Grain",
                    null,
                    null,
                    3.5m,
                    80m,
                    "DryBasis",
                    4m,
                    null,
                    null,
                    null,
                    "Whole",
                    "Recipe",
                    "Tracked",
                    0,
                    "Mash"
                ),
            ],
            [
                new PreparedBrewPlanStep(
                    null,
                    null,
                    null,
                    null,
                    "Timed",
                    0,
                    "Main Mash",
                    null,
                    3600,
                    0,
                    66m,
                    66m,
                    null,
                    null,
                    null
                ),
                new PreparedBrewPlanStep(
                    null,
                    0,
                    0,
                    null,
                    "Action",
                    1,
                    "Dough In",
                    null,
                    null,
                    0,
                    null,
                    null,
                    null,
                    null,
                    null
                ),
            ]
        );

        var revRes = await repo.UpdateDraftPlanAsync(ownerId, updateCmd);
        Assert.True(revRes.IsSuccess, $"Unexpected error: {revRes.Error}");
        Assert.True(revRes.Value!.CreatedNewRevision);
        Assert.Equal(2L, revRes.Value.PlanDetails.Metadata.ConcurrencyVersion);
        Assert.Equal(2, revRes.Value.PlanDetails.Revision.RevisionNumber);
        Assert.Equal(inactiveStyleId, revRes.Value.PlanDetails.Revision.BeerStyle!.BeerStyleId);
        Assert.Equal(25000m, revRes.Value.PlanDetails.Revision.Targets.TargetVolumeMl);
        var ingDto = Assert.Single(revRes.Value.PlanDetails.Ingredients);
        Assert.Equal("Replaced Pilsner Malt", ingDto.OriginalName);
        Assert.Equal(2, revRes.Value.PlanDetails.Steps.Count);

        var rev2Id = revRes.Value.PlanDetails.Revision.RevisionId;
        Assert.Single(
            uow.AddedEntities.OfType<BrewPlanEquipmentRow>(),
            e => e.PlanRevisionId == rev2Id
        );
        Assert.Single(
            uow.AddedEntities.OfType<BrewPlanWaterRow>(),
            w => w.PlanRevisionId == rev2Id
        );
        // Wholesale Ingredients replacement MUST NOT carry forward stale oldWaterAdditions
        Assert.DoesNotContain(
            uow.AddedEntities.OfType<BrewPlanWaterAdditionRow>(),
            a => a.PlanRevisionId == rev2Id
        );
    }

    [Fact]
    public async Task Tracked_BrewBotDbContext_keeps_create_at_v1_and_advances_updates_by_strictly_one()
    {
        var now = new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
        var trackedOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(
                new SuppressSaveChangesInterceptor(),
                new SuppressLockCommandInterceptor()
            )
            .Options;

        await using var dbContext = OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(trackedOptions, new FixedTimeProvider(now))
        );

        // Track existing Draft plan at ConcurrencyVersion = 1L
        var plan = DraftPlanRow(planId, ownerId, revision1Id, "Draft", 1L, now);
        dbContext.Attach(plan);
        var rev = RevisionRow(planId, revision1Id, ownerId, 1, now);
        var ingId = Guid.NewGuid();
        var ing = HopIngredientRow(planId, revision1Id, ingId, ownerId, now);

        var trackedUow = new TrackedBrewPlanUnitOfWork(dbContext);
        trackedUow.RegisterTable([ActiveUser(ownerId, now)]);
        trackedUow.RegisterTable([ActiveStyle(styleId)]);
        trackedUow.RegisterTable([PolicyRow(policyId)]);
        trackedUow.RegisterTable([ActiveCanonical(hopCanonicalId, "Hop", "Magnum")]);
        trackedUow.RegisterTable([plan]);
        trackedUow.RegisterTable([rev]);
        trackedUow.RegisterTable([ing]);

        var repo = new BrewPlanWriteRepository(
            trackedUow,
            dbContext,
            new BrewVolumeAndEquipmentCalculator(),
            new FixedTimeProvider(now)
        );

        // 1. UpdateDraftPlanAsync (1L -> 2L)
        var updRes = await repo.UpdateDraftPlanAsync(
            ownerId,
            RootRenameCommand("trk-upd", planId, 1L)
        );
        Assert.True(updRes.IsSuccess, $"Unexpected error: {updRes.Error}");
        Assert.Equal(2L, updRes.Value!.PlanDetails.Metadata.ConcurrencyVersion);
        Assert.Equal(2L, plan.ConcurrencyVersion);

        // 2. SetDraftEquipmentAsync (2L -> 3L)
        var eqRes = await repo.SetDraftEquipmentAsync(
            ownerId,
            new PreparedSetBrewPlanEquipment("trk-eq", validHash, planId, 2L, [], null)
        );
        Assert.True(eqRes.IsSuccess, $"Unexpected error: {eqRes.Error}");
        Assert.Equal(3L, eqRes.Value!.ConcurrencyVersion);
        Assert.Equal(3L, plan.ConcurrencyVersion);

        // 3. SetDraftWaterAsync (3L -> 4L)
        var waRes = await repo.SetDraftWaterAsync(
            ownerId,
            new PreparedSetBrewPlanWater("trk-wa", validHash, planId, 3L, [], null)
        );
        Assert.True(waRes.IsSuccess, $"Unexpected error: {waRes.Error}");
        Assert.Equal(4L, waRes.Value!.ConcurrencyVersion);
        Assert.Equal(4L, plan.ConcurrencyVersion);

        // 4. ApplyDraftSubstitutionAsync (4L -> 5L)
        var currentIngId = trackedUow
            .GetTable<BrewPlanIngredientRow>()
            .Single(i => i.PlanRevisionId == plan.CurrentRevisionId)
            .Id;
        var subRes = await repo.ApplyDraftSubstitutionAsync(
            ownerId,
            new PreparedApplyBrewPlanSubstitution(
                "trk-sub",
                validHash,
                planId,
                4L,
                currentIngId,
                "Magnum New",
                15m,
                "g",
                "Package",
                "Tracked",
                hopCanonicalId,
                null,
                null,
                "Hop",
                "Boil",
                null,
                null,
                "Pellet",
                null,
                14m,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null
            )
        );
        Assert.True(subRes.IsSuccess, $"Unexpected error: {subRes.Error}");
        Assert.Equal(5L, subRes.Value!.ConcurrencyVersion);
        Assert.Equal(5L, plan.ConcurrencyVersion);
    }

    private static BrewPlanWriteRepository CreateRepository(IUnitOfWork uow, DateTimeOffset utcNow)
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(new SuppressLockCommandInterceptor())
            .Options;
        var dbContext = OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(options, new FixedTimeProvider(utcNow))
        );
        return new BrewPlanWriteRepository(
            uow,
            dbContext,
            new BrewVolumeAndEquipmentCalculator(),
            new FixedTimeProvider(utcNow)
        );
    }

    private static void SeedBaseTables(BrewPlanCapturingUnitOfWork uow, DateTimeOffset now)
    {
        uow.RegisterTable([ActiveUser(ownerId, now), ActiveUser(otherOwnerId, now)]);
        uow.RegisterTable([
            new RecipeVersionRow
            {
                Id = sourceRecipeVersionId,
                UserId = ownerId,
                RecipeId = Guid.NewGuid(),
                RevisionNumber = 1,
                NameSnapshot = "Bohemian Pilsner",
                SourceKind = "Manual",
                AcceptedAt = now,
                CreatedAt = now,
                Recipe = new RecipeRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    Name = "Bohemian Pilsner",
                    State = "Saved",
                    Visibility = "Private",
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                },
            },
        ]);
        uow.RegisterTable([ActiveStyle(styleId)]);
        uow.RegisterTable([PolicyRow(policyId)]);
        uow.RegisterTable([
            ActiveCanonical(maltCanonicalId, "Malt", "Pilsner Malt"),
            ActiveCanonical(hopCanonicalId, "Hop", "Magnum"),
            ActiveCanonical(acidCanonicalId, "WaterAddition", "Lactic Acid"),
        ]);
        uow.RegisterTable([
            new EquipmentRow
            {
                Id = kettleId,
                UserId = ownerId,
                Kind = "Kettle",
                Name = "Kettle 20L",
                OperationalStatus = "Available",
                CapacityMl = 20000m,
                WorkingMinMl = 8000m,
                WorkingMaxMl = 18000m,
                BoilOffMlPerHour = 2500m,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
                EquipmentPowerItems =
                [
                    new EquipmentPowerRow
                    {
                        Id = powerId,
                        UserId = ownerId,
                        EquipmentId = kettleId,
                        Watts = 3500,
                        CreatedAt = now,
                        UpdatedAt = now,
                        ConcurrencyVersion = 1L,
                    },
                ],
            },
        ]);
        uow.RegisterTable([
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = Guid.NewGuid(),
                Name = "Concurrent Brew",
                Status = "Started",
                StartedAt = now.AddHours(-1),
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
                PlanRevisionId = Guid.NewGuid(),
            },
        ]);
        uow.RegisterTable([
            new BrewEquipmentUseRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = Guid.NewGuid(),
                BrewSessionId = sessionId,
                EquipmentId = kettleId,
                Role = "Boil",
                StartedAt = now.AddHours(-1),
                EndedAt = null,
                CreatedAt = now,
            },
        ]);
        uow.RegisterTable([
            new WaterProfileRow
            {
                Id = waterProfileId,
                UserId = ownerId,
                Name = "RO Water",
                CaPpm = 1m,
                MgPpm = 0m,
                NaPpm = 2m,
                ClPpm = 1m,
                So4Ppm = 0m,
                Hco3Ppm = 5m,
                Ph = 6.8m,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);
    }

    private static void RegisterCommittedReplay(
        BrewPlanCapturingUnitOfWork uow,
        Guid operationId,
        string kind,
        string key,
        string hash,
        long? expectedVersion,
        Guid targetPlanId,
        string action,
        string auditJson,
        DateTimeOffset now
    )
    {
        uow.RegisterTable(
            uow.GetTable<DomainOperationRow>()
                .Append(
                    new DomainOperationRow
                    {
                        Id = operationId,
                        UserId = ownerId,
                        Kind = kind,
                        IdempotencyKey = key,
                        RequestHash = hash,
                        Status = "Committed",
                        TargetPlanId = targetPlanId,
                        CommittedAt = now,
                        CreatedAt = now,
                        UpdatedAt = now,
                        ConcurrencyVersion = 1L,
                    }
                )
        );
        uow.RegisterTable(
            uow.GetTable<DomainAuditRow>()
                .Append(
                    new DomainAuditRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        OperationId = operationId,
                        EntityKind = "BrewPlan",
                        EntityId = targetPlanId,
                        Action = action,
                        Details = JsonDocument.Parse(auditJson),
                        CreatedAt = now,
                    }
                )
        );
    }

    private static PreparedCreateBrewPlanDraft ValidCreateCommand(string key) =>
        new(
            key,
            validHash,
            sourceRecipeVersionId,
            "Sunday Pilsner Draft",
            "Initial",
            new PreparedBrewPlanTargets(
                20000m,
                "IntoFermenter",
                12.5m,
                2.5m,
                5.2m,
                35m,
                7m,
                75m,
                "IntoFermenter"
            ),
            styleId,
            policyId,
            "Draft notes",
            [
                new PreparedBrewPlanIngredient(
                    null,
                    null,
                    maltCanonicalId,
                    null,
                    null,
                    "Pilsner Malt",
                    4500m,
                    "g",
                    "Malt",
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
                    null,
                    "Reference",
                    "Tracked",
                    0,
                    "Mash"
                ),
            ],
            [
                new PreparedBrewPlanStep(
                    null,
                    null,
                    null,
                    null,
                    "Timed",
                    0,
                    "Mash Rest",
                    null,
                    3600,
                    0,
                    65m,
                    65m,
                    null,
                    null,
                    null
                ),
                new PreparedBrewPlanStep(
                    null,
                    0,
                    0,
                    null,
                    "Action",
                    1,
                    "Mash Malt",
                    null,
                    600,
                    0,
                    65m,
                    65m,
                    null,
                    null,
                    null
                ),
            ],
            [new PreparedBrewPlanEquipmentSelection(kettleId, "Boil", powerId)],
            []
        );

    private static PreparedUpdateBrewPlanDraft RootRenameCommand(
        string key,
        Guid targetPlanId,
        long version
    ) =>
        new(
            key,
            validHash,
            targetPlanId,
            version,
            BrewPlanFieldPatch<string>.Set("Renamed Draft"),
            BrewPlanFieldPatch<string?>.Unchanged,
            BrewPlanFieldPatch<string>.Unchanged,
            BrewPlanFieldPatch<PreparedBrewPlanTargets?>.Unchanged,
            BrewPlanFieldPatch<Guid?>.Unchanged,
            BrewPlanFieldPatch<Guid?>.Unchanged,
            null,
            null
        );

    private static BrewPlanRow DraftPlanRow(
        Guid id,
        Guid userId,
        Guid currentRevisionId,
        string status,
        long version,
        DateTimeOffset now
    ) =>
        new()
        {
            Id = id,
            UserId = userId,
            SourceRecipeVersionId = sourceRecipeVersionId,
            SourceRecipeName = "Bohemian Pilsner",
            Name = "Saturday Pils",
            Status = status,
            SchedulePrecision = "Unscheduled",
            CurrentRevisionId = currentRevisionId,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = version,
        };

    private static BrewPlanRevisionRow RevisionRow(
        Guid targetPlanId,
        Guid revisionId,
        Guid userId,
        int number,
        DateTimeOffset now
    ) =>
        new()
        {
            Id = revisionId,
            UserId = userId,
            BrewPlanId = targetPlanId,
            SourceRecipeVersionId = sourceRecipeVersionId,
            RevisionNumber = number,
            NameSnapshot = $"Rev {number}",
            TargetVolumeMl = 22000m,
            TargetVolumeBasis = "IntoFermenter",
            EfficiencyPercent = 75m,
            EfficiencyBasis = "IntoFermenter",
            BeerStyleId = styleId,
            CalculationPolicyId = policyId,
            OperationId = Guid.NewGuid(),
            CreatedAt = now,
        };

    private static BrewPlanIngredientRow HopIngredientRow(
        Guid targetPlanId,
        Guid revisionId,
        Guid ingId,
        Guid userId,
        DateTimeOffset now
    ) =>
        new()
        {
            Id = ingId,
            UserId = userId,
            BrewPlanId = targetPlanId,
            PlanRevisionId = revisionId,
            SourceRecipeVersionId = sourceRecipeVersionId,
            CanonicalIngredientId = hopCanonicalId,
            OriginalName = "Magnum Hop",
            Amount = 30m,
            Unit = "g",
            IngredientKind = "Hop",
            AlphaAcidPercent = 8.0m,
            PropertyBasis = "Recipe",
            StockMode = "Tracked",
            Position = 0,
            Stage = "Boil",
            CreatedAt = now,
        };

    private static AppUserRow ActiveUser(Guid id, DateTimeOffset createdAt) =>
        new()
        {
            Id = id,
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
            ConcurrencyVersion = 1L,
        };

    private static BeerStyleRow ActiveStyle(Guid id) =>
        new()
        {
            Id = id,
            Standard = "BJCP",
            StandardVersion = "2021",
            DatasetRevision = "2021-v1",
            Code = "3B",
            Name = "Czech Premium Pale Lager",
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
        };

    private static CalculationPolicyRow PolicyRow(Guid id) =>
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

    private static CanonicalIngredientRow ActiveCanonical(Guid id, string kind, string name) =>
        new()
        {
            Id = id,
            CanonicalKey = name.ToLowerInvariant().Replace(' ', '-'),
            Kind = kind,
            Name = name,
            Aliases = [],
            IsActive = true,
            DefaultStockMode = "Tracked",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            ConcurrencyVersion = 1L,
        };

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class BrewPlanCapturingUnitOfWork : IUnitOfWork
    {
        private readonly RepositoryTestUnitOfWork inner = new();
        private readonly HashSet<Guid> capturedAuditIds = [];

        public List<(
            string? OperationStatus,
            string? PlanStatus,
            int RevisionCount,
            int StepCount
        )> PhaseStates { get; } = [];

        public List<string> CapturedAuditJson { get; } = [];
        public IReadOnlyList<object> AddedEntities => this.inner.AddedEntities;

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
            var latestOp = this.inner.AddedEntities.OfType<DomainOperationRow>().LastOrDefault();
            var latestPlan = this.inner.AddedEntities.OfType<BrewPlanRow>().LastOrDefault();
            var revCount = this.inner.AddedEntities.OfType<BrewPlanRevisionRow>().Count();
            var stepCount = this.inner.AddedEntities.OfType<BrewPlanStepRow>().Count();
            this.PhaseStates.Add((latestOp?.Status, latestPlan?.Status, revCount, stepCount));

            foreach (var audit in this.inner.AddedEntities.OfType<DomainAuditRow>())
            {
                if (this.capturedAuditIds.Add(audit.Id) && audit.Details is not null)
                {
                    this.CapturedAuditJson.Add(JsonSerializer.Serialize(audit.Details.RootElement));
                }
            }

            return this.inner.SaveChangesAsync(cancellationToken);
        }

        public int CommitCallCount { get; private set; }
        public int RollbackCleanCallCount { get; private set; }

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        ) => Task.FromResult<IUnitOfWorkTransaction>(new CapturingTransaction(this));

        private sealed class CapturingTransaction(BrewPlanCapturingUnitOfWork owner)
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

    private sealed class TrackedBrewPlanUnitOfWork(BrewBotDbContext dbContext) : IUnitOfWork
    {
        private readonly Dictionary<Type, object> tables = new();

        public void RegisterTable<T>(IEnumerable<T> rows)
            where T : class => this.tables[typeof(T)] = rows.ToList();

        public IRepository<T> GetRepository<T>()
            where T : class => throw new NotSupportedException();

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (this.tables.TryGetValue(typeof(T), out var table))
            {
                return ((List<T>)table).AsTestAsyncQueryable();
            }

            return Enumerable.Empty<T>().AsTestAsyncQueryable();
        }

        public void Add<T>(T entity)
            where T : class
        {
            dbContext.Add(entity);
            if (!this.tables.TryGetValue(typeof(T), out var obj))
            {
                var list = new List<T>();
                this.tables[typeof(T)] = list;
                list.Add(entity);
            }
            else
            {
                ((List<T>)obj).Add(entity);
            }
        }

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class
        {
            foreach (var e in entities)
            {
                this.Add(e);
            }
        }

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

        private sealed class DummyTransaction(TrackedBrewPlanUnitOfWork owner)
            : IUnitOfWorkTransaction
        {
            public Task CommitAsync(CancellationToken cancellationToken = default) =>
                owner.SaveChangesAsync(cancellationToken);

            public Task RollbackAsync(CancellationToken cancellationToken = default) =>
                Task.CompletedTask;

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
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

    private sealed class SuppressLockCommandInterceptor : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));
    }

    private static BrewBotDbContext CreateDummyDbContext(DateTimeOffset now)
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(new SuppressLockCommandInterceptor())
            .Options;
        return OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(options, new FixedTimeProvider(now))
        );
    }

    private sealed class SuppressOpenDbConnection : DbConnection
    {
        [AllowNull]
        public override string ConnectionString { get; set; } =
            "Host=localhost;Database=unused;Username=unused;Password=synthetic";
        public override string Database => "unused";
        public override string DataSource => "localhost";
        public override string ServerVersion => "16.0";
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
        private readonly SuppressParameterCollection parameters = new();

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
