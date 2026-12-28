using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Queries;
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

public sealed class BrewSessionWriteReplayTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid otherOwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    private static readonly Guid planId = Guid.Parse("77777777-7777-7777-7777-777777777701");
    private static readonly Guid revisionId = Guid.Parse("77777777-7777-7777-7777-777777777702");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly Guid recipeVersionId = Guid.Parse(
        "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1"
    );
    private static readonly Guid maltCanonicalId = Guid.Parse(
        "eeeeeeee-eeee-eeee-eeee-eeeeeeeeeee1"
    );
    private static readonly Guid kettleId = Guid.Parse("ffffffff-ffff-ffff-ffff-fffffffffff1");
    private static readonly DateTimeOffset fixedNow = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);
    private static readonly string validHash = new('a', 64);
    private static readonly string otherHash = new('b', 64);

    [Fact]
    public async Task Boundary_guards_reject_null_deps_cancelled_empty_owner_and_null_commands()
    {
        var uow = new CapturingUnitOfWork();
        var db = CreateDummyDbContext(fixedNow);
        var resRepo = new BrewPlanReservationReadRepository(uow);
        var calc = new BrewVolumeAndEquipmentCalculator();
        var recalc = new NoOpAutoRecalculator();
        var time = new FixedTimeProvider(fixedNow);

        Assert.Throws<ArgumentNullException>(() =>
            new BrewSessionWriteRepository(null!, db, resRepo, calc, recalc, time)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewSessionWriteRepository(uow, null!, resRepo, calc, recalc, time)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewSessionWriteRepository(uow, db, null!, calc, recalc, time)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewSessionWriteRepository(uow, db, resRepo, null!, recalc, time)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewSessionWriteRepository(uow, db, resRepo, calc, null!, time)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewSessionWriteRepository(uow, db, resRepo, calc, recalc, null!)
        );

        var repo = new BrewSessionWriteRepository(uow, db, resRepo, calc, recalc, time);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var startCmd = new PreparedStartBrewSession(
            "k1",
            validHash,
            planId,
            1L,
            false,
            null,
            null,
            null,
            null
        );
        var metaCmd = new PreparedUpdateBrewSessionMetadata(
            "k2",
            validHash,
            sessionId,
            1L,
            BrewSessionFieldPatch<string?>.Of("X"),
            default,
            default
        );
        var stepId = Guid.NewGuid();
        var stepStartCmd = new PreparedStartBrewSessionStep(
            "k3",
            validHash,
            sessionId,
            stepId,
            1L,
            null,
            null,
            null
        );
        var stepCompleteCmd = new PreparedCompleteBrewSessionStep(
            "k4",
            validHash,
            sessionId,
            stepId,
            1L,
            null,
            null,
            null,
            null
        );
        var tempCmd = new PreparedReportBrewTemperatureReached(
            "k5",
            validHash,
            sessionId,
            stepId,
            1L,
            null,
            null,
            null,
            true,
            null
        );
        var correctCmd = new PreparedCorrectBrewSessionStepTiming(
            "k6",
            validHash,
            sessionId,
            stepId,
            1L,
            null,
            BrewSessionFieldPatch<DateTimeOffset>.Of(fixedNow),
            default,
            null
        );

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.StartSessionAsync(ownerId, startCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.UpdateSessionMetadataAsync(ownerId, metaCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.StartStepAsync(ownerId, stepStartCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.CompleteStepAsync(ownerId, stepCompleteCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.ReportTemperatureReachedAsync(ownerId, tempCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.CorrectStepTimingAsync(ownerId, correctCmd, cts.Token)
        );

        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.StartSessionAsync(Guid.Empty, startCmd)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.UpdateSessionMetadataAsync(Guid.Empty, metaCmd)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.StartStepAsync(Guid.Empty, stepStartCmd)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.CompleteStepAsync(Guid.Empty, stepCompleteCmd)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.ReportTemperatureReachedAsync(Guid.Empty, tempCmd)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.CorrectStepTimingAsync(Guid.Empty, correctCmd)
        );

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.StartSessionAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.UpdateSessionMetadataAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() => repo.StartStepAsync(ownerId, null!));
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.CompleteStepAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.ReportTemperatureReachedAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.CorrectStepTimingAsync(ownerId, null!)
        );
    }

    [Fact]
    public async Task StartSessionAsync_requires_confirmation_on_shortfall_then_freezes_clones_steps_in_waves_and_emits_warnings_without_touching_stock()
    {
        var capturedLocks = new List<long>();
        var uow = new CapturingUnitOfWork();
        var plan = SeedStartablePlan(uow, "Planned");

        var planIngId = Guid.NewGuid();
        var pStep1 = Guid.NewGuid();
        var pStepChild = Guid.NewGuid();
        var pStep2 = Guid.NewGuid();

        uow.RegisterTable([
            new CanonicalIngredientRow
            {
                Id = maltCanonicalId,
                Kind = "Malt",
                Name = "Pilsner",
                IsActive = true,
            },
        ]);
        uow.RegisterTable([
            new BrewPlanIngredientRow
            {
                Id = planIngId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                SourceRecipeVersionId = recipeVersionId,
                CanonicalIngredientId = maltCanonicalId,
                OriginalName = "Pilsner",
                Amount = 5000m,
                Unit = "g",
                Position = 0,
                Stage = "Mash",
                PropertyBasis = "Recipe",
                StockMode = "Tracked",
            },
        ]);
        var maltPkg = new InventoryItemRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            CanonicalIngredientId = maltCanonicalId,
            OriginalName = "Pilsner Bag",
            InitialUnit = "g",
            CurrentAmount = 3000m,
        };
        uow.RegisterTable([maltPkg]);
        var planRes = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = revisionId,
            PlanIngredientId = planIngId,
            CanonicalIngredientId = maltCanonicalId,
            RequiredAmount = 5000m,
            ReservedAmount = 3000m,
            FulfilledAmount = 0m,
            RequiredUnit = "g",
            Status = "Active",
        };
        uow.RegisterTable([planRes]);
        uow.RegisterTable([
            new BrewPlanStepRow
            {
                Id = pStep1,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                SourceRecipeVersionId = recipeVersionId,
                Kind = "Timed",
                Position = 0,
                Name = "Mash 62C",
                DurationSeconds = 2400,
            },
            new BrewPlanStepRow
            {
                Id = pStepChild,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                SourceRecipeVersionId = recipeVersionId,
                ParentStepId = pStep1,
                Kind = "Measurement",
                Position = 0,
                Name = "Mash pH check",
                RelativeOffsetSeconds = 900,
                ExpectedMeasurement = "PH",
            },
            new BrewPlanStepRow
            {
                Id = pStep2,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                SourceRecipeVersionId = recipeVersionId,
                Kind = "Timed",
                Position = 1,
                Name = "Boil",
                DurationSeconds = 3600,
            },
        ]);
        uow.RegisterTable([
            new BrewPlanEquipmentRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                EquipmentId = kettleId,
                Role = "Kettle",
                NameSnapshot = "Kettle 20L",
                CapacityMl = 20000m,
            },
        ]);
        uow.RegisterTable([
            new EquipmentRow
            {
                Id = kettleId,
                UserId = ownerId,
                Kind = "Kettle",
                Name = "Kettle 20L",
                OperationalStatus = "Serviceable",
                CapacityMl = 20000m,
                ArchivedAt = fixedNow.AddDays(-1),
            },
        ]);

        var repo = new BrewSessionWriteRepository(
            uow,
            CreateDummyDbContext(fixedNow, capturedLocks),
            new BrewPlanReservationReadRepository(uow),
            new BrewVolumeAndEquipmentCalculator(),
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );

        // 1. Unconfirmed start with shortfall -> RequiresShortfallConfirmation = true, ZERO DB writes!
        var gateRes = await repo.StartSessionAsync(
            ownerId,
            new PreparedStartBrewSession(
                "k-gate",
                validHash,
                planId,
                1L,
                ConfirmStartWithShortfalls: false,
                Name: "Batch 1",
                StartedAt: null,
                InternalNotes: null,
                PublicNotes: null
            )
        );
        Assert.True(gateRes.IsSuccess, $"Unexpected error: {gateRes.Error}");
        Assert.False(gateRes.Value!.Started);
        Assert.True(gateRes.Value.RequiresShortfallConfirmation);
        Assert.Null(gateRes.Value.OperationId);
        Assert.Null(gateRes.Value.SessionDetails);
        Assert.Equal(1L, gateRes.Value.PlanConcurrencyVersion);
        Assert.Equal(1, gateRes.Value.Coverage.ShortfallLineCount);
        Assert.Contains(gateRes.Value.EquipmentWarnings, w => w.WarningCode == "EquipmentArchived");
        Assert.Empty(uow.AddedEntities);
        Assert.Equal("Planned", plan.Status);
        Assert.Null(plan.FrozenRevisionId);
        Assert.Equal(0, uow.CommittedTransactionCount);
        Assert.Equal(1, uow.CleanRolledBackTransactionCount);
        Assert.Empty(uow.PhaseStates);
        Assert.Equal(0, uow.DisposedUncommittedTransactionCount);

        // 2. Confirmed start -> 4-phase save, topological step waves, advisory lock order, zero stock/reservation/equipment-use mutations
        capturedLocks.Clear();
        uow.PhaseStates.Clear();
        var confirmedRes = await repo.StartSessionAsync(
            ownerId,
            new PreparedStartBrewSession(
                "k-start-go",
                otherHash,
                planId,
                1L,
                ConfirmStartWithShortfalls: true,
                Name: "Batch 1",
                StartedAt: fixedNow,
                InternalNotes: "Check pH",
                PublicNotes: "Brew day!"
            )
        );
        Assert.True(confirmedRes.IsSuccess, $"Unexpected error: {confirmedRes.Error}");
        var val = confirmedRes.Value!;
        Assert.True(val.Started);
        Assert.False(val.RequiresShortfallConfirmation);
        Assert.NotNull(val.OperationId);
        Assert.Equal(1L, val.SessionConcurrencyVersion);
        Assert.Equal(2L, val.PlanConcurrencyVersion);
        Assert.Equal("Started", val.Coverage.PlanStatus);
        Assert.True(val.Coverage.IsFrozen);
        Assert.Equal("Brewing", val.SessionDetails!.Metadata.Status);
        Assert.Equal(revisionId, val.SessionDetails.FrozenPlanReference.PlanRevisionId);
        Assert.Equal(3, val.SessionDetails.ActualSteps.Count);

        // Check topological wave count & lock order:
        // Phase 1: Prepared op + plan frozen
        // Phase 2: BrewSession
        // Phase 3: Wave 0 (2 root steps), Wave 1 (1 child step)
        // Phase 4: Committed op + TargetSessionId + BrewEvent + DomainAudit
        Assert.Equal(5, uow.PhaseStates.Count);
        Assert.Equal("Prepared", uow.PhaseStates[0].OpStatus);
        Assert.Equal("Started", uow.PhaseStates[0].PlanStatus);
        Assert.Equal(1, uow.PhaseStates[1].SessionCount);
        Assert.Equal(2, uow.PhaseStates[2].StepCount); // Wave 0: root1 & root2
        Assert.Equal(3, uow.PhaseStates[3].StepCount); // Wave 1: child
        Assert.Equal("Committed", uow.PhaseStates[4].OpStatus);
        Assert.NotNull(uow.PhaseStates[4].TargetSessionId);

        Assert.Equal(
            [
                InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "k-start-go"),
                ComputeOwnerPlanLockKey(ownerId),
                BrewSessionWriteLocks.ComputeOwnerSessionLockKey(ownerId),
            ],
            capturedLocks
        );

        // Physical stock, reservation, and BrewEquipmentUse remain untouched!
        Assert.Equal(3000m, maltPkg.CurrentAmount);
        Assert.Equal(3000m, planRes.ReservedAmount);
        Assert.Equal("Active", planRes.Status);
        Assert.Empty(uow.AddedEntities.OfType<BrewEquipmentUseRow>());
        Assert.Single(uow.AddedEntities.OfType<BrewEventRow>());
        Assert.Equal("SessionStarted", uow.AddedEntities.OfType<BrewEventRow>().Single().Kind);

        // 3. Replay returns exact snapshot
        var phasesBeforeReplay = uow.PhaseStates.Count;
        var replay = await repo.StartSessionAsync(
            ownerId,
            new PreparedStartBrewSession(
                "k-start-go",
                otherHash,
                planId,
                1L,
                ConfirmStartWithShortfalls: true,
                Name: "Batch 1",
                StartedAt: fixedNow,
                InternalNotes: "Check pH",
                PublicNotes: "Brew day!"
            )
        );
        Assert.True(replay.IsSuccess);
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(
            val.SessionDetails.Metadata.BrewSessionId,
            replay.Value.SessionDetails!.Metadata.BrewSessionId
        );
        Assert.Equal(1, uow.CommittedTransactionCount);
        Assert.Equal(2, uow.CleanRolledBackTransactionCount);
        Assert.Equal(phasesBeforeReplay, uow.PhaseStates.Count);
        Assert.Equal(0, uow.DisposedUncommittedTransactionCount);
    }

    [Fact]
    public async Task Example_D_step_workflow_metadata_and_SYS04_timing_correction_cascade_work_and_replay()
    {
        var capturedLocks = new List<long>();
        var uow = new CapturingUnitOfWork();
        var session = SeedBrewSessionWithSteps(uow, "Brewing");
        var steps = uow.GetTable<BrewSessionStepRow>().ToList();
        var rest62 = steps[0];
        var heat72 = steps[1];
        var rest72 = steps[2];
        var rest72Child = steps[3];
        var boil = steps[4];

        var repo = new BrewSessionWriteRepository(
            uow,
            CreateDummyDbContext(fixedNow, capturedLocks),
            new BrewPlanReservationReadRepository(uow),
            new BrewVolumeAndEquipmentCalculator(),
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow.AddMinutes(45)) // "Now" = 10:45
        );

        // 1. Update metadata on Brewing session
        var metaRes = await repo.UpdateSessionMetadataAsync(
            ownerId,
            new PreparedUpdateBrewSessionMetadata(
                "k-meta",
                validHash,
                sessionId,
                1L,
                BrewSessionFieldPatch<string?>.Of("Example D Pilsner"),
                BrewSessionFieldPatch<string?>.Of("Keep an eye on 72C"),
                default
            )
        );
        Assert.True(metaRes.IsSuccess, $"Unexpected error: {metaRes.Error}");
        Assert.Equal(2L, metaRes.Value!.SessionConcurrencyVersion);
        Assert.Equal("Example D Pilsner", metaRes.Value.SessionDetails.Metadata.Name);
        Assert.Equal("Keep an eye on 72C", metaRes.Value.SessionDetails.InternalNotes);
        Assert.Equal(
            [
                InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "k-meta"),
                BrewSessionWriteLocks.ComputeOwnerSessionLockKey(ownerId),
            ],
            capturedLocks
        );

        // 2. Start & Complete rest62
        var s1 = await repo.StartStepAsync(
            ownerId,
            new PreparedStartBrewSessionStep(
                "k-s1",
                validHash,
                sessionId,
                rest62.Id,
                2L,
                1L,
                fixedNow,
                null
            )
        );
        Assert.True(s1.IsSuccess);
        Assert.Equal("Active", s1.Value!.UpdatedStep.Status);
        Assert.Equal(3L, s1.Value.SessionConcurrencyVersion);

        var c1 = await repo.CompleteStepAsync(
            ownerId,
            new PreparedCompleteBrewSessionStep(
                "k-c1",
                validHash,
                sessionId,
                rest62.Id,
                3L,
                2L,
                fixedNow.AddMinutes(40),
                null,
                "Conversion good"
            )
        );
        Assert.True(c1.IsSuccess);
        Assert.Equal("Completed", c1.Value!.UpdatedStep.Status);
        Assert.Equal(4L, c1.Value.SessionConcurrencyVersion);

        // 3. Start heat72 at 10:40, then at 10:45 user says "It reached 72C one minute ago" -> ReachedAt = 10:44!
        var s2 = await repo.StartStepAsync(
            ownerId,
            new PreparedStartBrewSessionStep(
                "k-s2",
                validHash,
                sessionId,
                heat72.Id,
                4L,
                null,
                fixedNow.AddMinutes(40),
                null
            )
        );
        Assert.True(s2.IsSuccess);

        var reachedAt = fixedNow.AddMinutes(44); // 10:44 (Now - 1 min)
        var tempRes = await repo.ReportTemperatureReachedAsync(
            ownerId,
            new PreparedReportBrewTemperatureReached(
                "k-temp",
                validHash,
                sessionId,
                heat72.Id,
                5L,
                null,
                reachedAt,
                72m,
                AutoStartNextStep: true,
                Notes: "Reached early"
            )
        );
        Assert.True(tempRes.IsSuccess, $"Unexpected error: {tempRes.Error}");
        var tv = tempRes.Value!;
        Assert.Equal("Completed", tv.UpdatedStep.Status);
        Assert.Equal(reachedAt, tv.UpdatedStep.ActualEndAt);
        Assert.NotNull(tv.StartedNextStep);
        Assert.Equal(rest72.Id, tv.StartedNextStep!.StepId);
        Assert.Equal("Active", tv.StartedNextStep.Status);
        Assert.Equal(reachedAt, tv.StartedNextStep.ActualStartAt);
        Assert.Equal(reachedAt.AddMinutes(20), tv.StartedNextStep.EstimatedEndAt); // 11:04
        Assert.Equal(2, tv.Events.Count);
        Assert.Equal("TemperatureReached", tv.Events[0].Kind);
        Assert.Equal("StepStarted", tv.Events[1].Kind);

        // Verify downstream pending child & boil cascaded from 10:44!
        var childItem = tv.Steps.Single(s => s.StepId == rest72Child.Id);
        Assert.Equal(reachedAt.AddMinutes(10), childItem.EstimatedStartAt); // 10:54
        var boilItem = tv.Steps.Single(s => s.StepId == boil.Id);
        Assert.Equal(reachedAt.AddMinutes(20), boilItem.EstimatedStartAt); // 11:04
        Assert.Equal(reachedAt.AddMinutes(80), boilItem.EstimatedEndAt); // 12:04

        // 4. SYS-04 CorrectStepTimingAsync on Active rest72: shift ActualStartAt to 10:42 -> rest72 EstEnd=11:02, boil=11:02..12:02!
        var corrRes = await repo.CorrectStepTimingAsync(
            ownerId,
            new PreparedCorrectBrewSessionStepTiming(
                "k-corr",
                validHash,
                sessionId,
                rest72.Id,
                6L,
                null,
                BrewSessionFieldPatch<DateTimeOffset>.Of(fixedNow.AddMinutes(42)),
                default,
                "Actually started at 10:42"
            )
        );
        Assert.True(corrRes.IsSuccess, $"Unexpected error: {corrRes.Error}");
        Assert.Equal(fixedNow.AddMinutes(42), corrRes.Value!.UpdatedStep.ActualStartAt);
        Assert.Equal(fixedNow.AddMinutes(62), corrRes.Value.UpdatedStep.EstimatedEndAt);
        var shiftedBoil = corrRes.Value.Steps.Single(s => s.StepId == boil.Id);
        Assert.Equal(fixedNow.AddMinutes(62), shiftedBoil.EstimatedStartAt);
        Assert.Equal(fixedNow.AddMinutes(122), shiftedBoil.EstimatedEndAt);
        Assert.Equal("StepTimingCorrected", corrRes.Value.Events[0].Kind);

        // Verify BrewEvent.Metadata JSON payloads were persisted cleanly before disposal
        var tempEvent = uow
            .AddedEntities.OfType<BrewEventRow>()
            .Last(e => e.Kind == "TemperatureReached");
        using (var tempMetaDoc = JsonDocument.Parse(uow.GetEventMetadataJson(tempEvent.Id)!))
        {
            Assert.Equal(
                72m,
                tempMetaDoc.RootElement.GetProperty("reportedTemperatureC").GetDecimal()
            );
        }

        var corrEvent = uow
            .AddedEntities.OfType<BrewEventRow>()
            .Last(e => e.Kind == "StepTimingCorrected");
        using (var corrMetaDoc = JsonDocument.Parse(uow.GetEventMetadataJson(corrEvent.Id)!))
        {
            Assert.Equal(
                "Actually started at 10:42",
                corrMetaDoc.RootElement.GetProperty("reason").GetString()
            );
        }

        // 5. Complete Pending step directly + verify idempotent replay + hash mismatch + corrupt audit across step & metadata commands
        var compPending = await repo.CompleteStepAsync(
            ownerId,
            new PreparedCompleteBrewSessionStep(
                "k-comp-child",
                validHash,
                sessionId,
                rest72Child.Id,
                7L,
                null,
                fixedNow.AddMinutes(55),
                fixedNow.AddMinutes(54),
                null
            )
        );
        Assert.True(compPending.IsSuccess);
        Assert.Equal("Completed", compPending.Value!.UpdatedStep.Status);
        Assert.Equal(fixedNow.AddMinutes(54), compPending.Value.UpdatedStep.ActualStartAt);

        // Replay metadata, step start, step complete, temp reached, timing correction
        Assert.True(
            (
                await repo.UpdateSessionMetadataAsync(
                    ownerId,
                    new PreparedUpdateBrewSessionMetadata(
                        "k-meta",
                        validHash,
                        sessionId,
                        1L,
                        BrewSessionFieldPatch<string?>.Of("Example D Pilsner"),
                        BrewSessionFieldPatch<string?>.Of("Keep an eye on 72C"),
                        default
                    )
                )
            )
                .Value!
                .WasReplayed
        );
        Assert.True(
            (
                await repo.StartStepAsync(
                    ownerId,
                    new PreparedStartBrewSessionStep(
                        "k-s1",
                        validHash,
                        sessionId,
                        rest62.Id,
                        2L,
                        1L,
                        fixedNow,
                        null
                    )
                )
            )
                .Value!
                .WasReplayed
        );
        Assert.True(
            (
                await repo.CompleteStepAsync(
                    ownerId,
                    new PreparedCompleteBrewSessionStep(
                        "k-c1",
                        validHash,
                        sessionId,
                        rest62.Id,
                        3L,
                        2L,
                        fixedNow.AddMinutes(40),
                        null,
                        "Conversion good"
                    )
                )
            )
                .Value!
                .WasReplayed
        );
        Assert.True(
            (
                await repo.ReportTemperatureReachedAsync(
                    ownerId,
                    new PreparedReportBrewTemperatureReached(
                        "k-temp",
                        validHash,
                        sessionId,
                        heat72.Id,
                        5L,
                        null,
                        reachedAt,
                        72m,
                        true,
                        "Reached early"
                    )
                )
            )
                .Value!
                .WasReplayed
        );
        Assert.True(
            (
                await repo.CorrectStepTimingAsync(
                    ownerId,
                    new PreparedCorrectBrewSessionStepTiming(
                        "k-corr",
                        validHash,
                        sessionId,
                        rest72.Id,
                        6L,
                        null,
                        BrewSessionFieldPatch<DateTimeOffset>.Of(fixedNow.AddMinutes(42)),
                        default,
                        "Actually started at 10:42"
                    )
                )
            )
                .Value!
                .WasReplayed
        );
        Assert.Equal(0, uow.DisposedUncommittedTransactionCount);

        // Hash mismatch -> Conflict("IdempotencyKey")
        var mismatch = await repo.CorrectStepTimingAsync(
            ownerId,
            new PreparedCorrectBrewSessionStepTiming(
                "k-corr",
                otherHash,
                sessionId,
                rest72.Id,
                6L,
                null,
                BrewSessionFieldPatch<DateTimeOffset>.Of(fixedNow.AddMinutes(42)),
                default,
                "Actually started at 10:42"
            )
        );
        Assert.False(mismatch.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, mismatch.Error!.Kind);
        Assert.Equal("IdempotencyKey", mismatch.Error.Field);

        // Corrupt audit -> InvalidData("IdempotencyKey")
        var audit = uow
            .AddedEntities.OfType<DomainAuditRow>()
            .Last(a => a.Action == "BrewSessionStepTimingCorrected");
        uow.OverrideAuditJson(audit.Id, "{\"schemaVersion\":999}");
        var corrupt = await repo.CorrectStepTimingAsync(
            ownerId,
            new PreparedCorrectBrewSessionStepTiming(
                "k-corr",
                validHash,
                sessionId,
                rest72.Id,
                6L,
                null,
                BrewSessionFieldPatch<DateTimeOffset>.Of(fixedNow.AddMinutes(42)),
                default,
                "Actually started at 10:42"
            )
        );
        Assert.False(corrupt.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, corrupt.Error!.Kind);
        Assert.Equal("IdempotencyKey", corrupt.Error.Field);
    }

    [Fact]
    public async Task Negative_conflict_and_ownership_guards_are_enforced_across_all_commands()
    {
        var uow = new CapturingUnitOfWork();
        var session = SeedBrewSessionWithSteps(uow, "Completed");
        var plan = uow.GetTable<BrewPlanRow>().Single();
        plan.Status = "Cancelled";
        session.CompletedAt = fixedNow.AddHours(2);
        var steps = uow.GetTable<BrewSessionStepRow>().ToList();
        steps[0].Status = "Completed";
        steps[0].ActualStartAt = fixedNow;
        steps[0].ActualEndAt = fixedNow.AddMinutes(40);
        steps[1].Status = "Pending";

        var repo = new BrewSessionWriteRepository(
            uow,
            CreateDummyDbContext(fixedNow),
            new BrewPlanReservationReadRepository(uow),
            new BrewVolumeAndEquipmentCalculator(),
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );

        // StartSession rejects Cancelled/Started/Completed/Archived/StaleVersion/Foreign
        Assert.Equal(
            "Status",
            (
                await repo.StartSessionAsync(
                    ownerId,
                    new PreparedStartBrewSession(
                        "ns-1",
                        validHash,
                        planId,
                        1L,
                        true,
                        null,
                        null,
                        null,
                        null
                    )
                )
            )
                .Error!
                .Field
        );
        plan.Status = "Draft";
        plan.ArchivedAt = fixedNow;
        Assert.Equal(
            "ArchivedAt",
            (
                await repo.StartSessionAsync(
                    ownerId,
                    new PreparedStartBrewSession(
                        "ns-2",
                        validHash,
                        planId,
                        1L,
                        true,
                        null,
                        null,
                        null,
                        null
                    )
                )
            )
                .Error!
                .Field
        );
        plan.ArchivedAt = null;
        Assert.Equal(
            "ExpectedPlanConcurrencyVersion",
            (
                await repo.StartSessionAsync(
                    ownerId,
                    new PreparedStartBrewSession(
                        "ns-3",
                        validHash,
                        planId,
                        99L,
                        true,
                        null,
                        null,
                        null,
                        null
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            CommandFailureKind.NotFound,
            (
                await repo.StartSessionAsync(
                    otherOwnerId,
                    new PreparedStartBrewSession(
                        "ns-4",
                        validHash,
                        planId,
                        1L,
                        true,
                        null,
                        null,
                        null,
                        null
                    )
                )
            )
                .Error!
                .Kind
        );

        // CorrectStepTiming & UpdateSessionMetadata are ALLOWED on Completed session (without changing Completed status)
        var corrCompleted = await repo.CorrectStepTimingAsync(
            ownerId,
            new PreparedCorrectBrewSessionStepTiming(
                "nc-1",
                validHash,
                sessionId,
                steps[0].Id,
                1L,
                1L,
                default,
                BrewSessionFieldPatch<DateTimeOffset>.Of(fixedNow.AddMinutes(42)),
                "Actual end fix"
            )
        );
        Assert.True(corrCompleted.IsSuccess);
        Assert.Equal("Completed", corrCompleted.Value!.SessionStatus);

        var metaCompleted = await repo.UpdateSessionMetadataAsync(
            ownerId,
            new PreparedUpdateBrewSessionMetadata(
                "nm-1",
                validHash,
                sessionId,
                2L,
                BrewSessionFieldPatch<string?>.Of(null), // clears Name
                default,
                BrewSessionFieldPatch<string?>.Of("Great beer")
            )
        );
        Assert.True(metaCompleted.IsSuccess);
        Assert.Null(metaCompleted.Value!.SessionDetails.Metadata.Name);
        Assert.Equal("Completed", metaCompleted.Value.SessionDetails.Metadata.Status);

        // StartStep / CompleteStep / ReportTemperatureReached reject Completed session
        Assert.Equal(
            "Status",
            (
                await repo.StartStepAsync(
                    ownerId,
                    new PreparedStartBrewSessionStep(
                        "ns-step",
                        validHash,
                        sessionId,
                        steps[1].Id,
                        3L,
                        null,
                        null,
                        null
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "Status",
            (
                await repo.CompleteStepAsync(
                    ownerId,
                    new PreparedCompleteBrewSessionStep(
                        "nc-step",
                        validHash,
                        sessionId,
                        steps[1].Id,
                        3L,
                        null,
                        null,
                        null,
                        null
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "Status",
            (
                await repo.ReportTemperatureReachedAsync(
                    ownerId,
                    new PreparedReportBrewTemperatureReached(
                        "nt-step",
                        validHash,
                        sessionId,
                        steps[1].Id,
                        3L,
                        null,
                        null,
                        null,
                        false,
                        null
                    )
                )
            )
                .Error!
                .Field
        );

        // CorrectStepTiming rejects Pending step & setting ActualEndAt on Active step & end < start
        session.Status = "Brewing";
        session.CompletedAt = null;
        Assert.Equal(
            "Status",
            (
                await repo.CorrectStepTimingAsync(
                    ownerId,
                    new PreparedCorrectBrewSessionStepTiming(
                        "nc-pend",
                        validHash,
                        sessionId,
                        steps[1].Id,
                        3L,
                        null,
                        BrewSessionFieldPatch<DateTimeOffset>.Of(fixedNow),
                        default,
                        null
                    )
                )
            )
                .Error!
                .Field
        );
        steps[1].Status = "Active";
        steps[1].ActualStartAt = fixedNow.AddMinutes(40);
        Assert.Equal(
            "Status",
            (
                await repo.CorrectStepTimingAsync(
                    ownerId,
                    new PreparedCorrectBrewSessionStepTiming(
                        "nc-act-end",
                        validHash,
                        sessionId,
                        steps[1].Id,
                        3L,
                        null,
                        default,
                        BrewSessionFieldPatch<DateTimeOffset>.Of(fixedNow.AddMinutes(45)),
                        null
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "OccurredAt",
            (
                await repo.CompleteStepAsync(
                    ownerId,
                    new PreparedCompleteBrewSessionStep(
                        "nc-early",
                        validHash,
                        sessionId,
                        steps[1].Id,
                        3L,
                        null,
                        fixedNow.AddMinutes(30), // before ActualStartAt (40)
                        null,
                        null
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "ReachedAt",
            (
                await repo.ReportTemperatureReachedAsync(
                    ownerId,
                    new PreparedReportBrewTemperatureReached(
                        "nt-early",
                        validHash,
                        sessionId,
                        steps[1].Id,
                        3L,
                        null,
                        fixedNow.AddMinutes(30),
                        72m,
                        false,
                        null
                    )
                )
            )
                .Error!
                .Field
        );

        // Stale step version & missing step & cross-owner session
        Assert.Equal(
            "ExpectedStepConcurrencyVersion",
            (
                await repo.CompleteStepAsync(
                    ownerId,
                    new PreparedCompleteBrewSessionStep(
                        "nc-sv",
                        validHash,
                        sessionId,
                        steps[1].Id,
                        3L,
                        99L,
                        null,
                        null,
                        null
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "StepId",
            (
                await repo.CompleteStepAsync(
                    ownerId,
                    new PreparedCompleteBrewSessionStep(
                        "nc-miss",
                        validHash,
                        sessionId,
                        Guid.NewGuid(),
                        3L,
                        null,
                        null,
                        null,
                        null
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            CommandFailureKind.NotFound,
            (
                await repo.UpdateSessionMetadataAsync(
                    otherOwnerId,
                    new PreparedUpdateBrewSessionMetadata(
                        "nm-xo",
                        validHash,
                        sessionId,
                        3L,
                        BrewSessionFieldPatch<string?>.Of("Steal"),
                        default,
                        default
                    )
                )
            )
                .Error!
                .Kind
        );

        // Archived session rejected
        session.ArchivedAt = fixedNow;
        Assert.Equal(
            "ArchivedAt",
            (
                await repo.UpdateSessionMetadataAsync(
                    ownerId,
                    new PreparedUpdateBrewSessionMetadata(
                        "nm-arch",
                        validHash,
                        sessionId,
                        3L,
                        BrewSessionFieldPatch<string?>.Of("X"),
                        default,
                        default
                    )
                )
            )
                .Error!
                .Field
        );
    }

    [Fact]
    public async Task Tracked_BrewBotDbContext_advances_ConcurrencyVersion_by_exact_plus_one_on_plan_session_and_modified_steps()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(
                new SuppressSaveChangesInterceptor(),
                new SuppressLockCommandInterceptor()
            )
            .Options;

        await using var db = OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(options, new FixedTimeProvider(fixedNow))
        );
        var uow = new TrackedBrewSessionUnitOfWork(db);

        var planRow = new BrewPlanRow
        {
            Id = planId,
            UserId = ownerId,
            SourceRecipeVersionId = recipeVersionId,
            SourceRecipeName = "Source",
            Name = "Tracked Plan",
            Status = "Draft",
            SchedulePrecision = "Unscheduled",
            CurrentRevisionId = revisionId,
            ConcurrencyVersion = 1L,
            CreatedAt = fixedNow.AddDays(-1),
            UpdatedAt = fixedNow.AddDays(-1),
        };
        var revRow = new BrewPlanRevisionRow
        {
            Id = revisionId,
            UserId = ownerId,
            BrewPlanId = planId,
            SourceRecipeVersionId = recipeVersionId,
            RevisionNumber = 1,
            NameSnapshot = "Tracked v1",
            OperationId = Guid.NewGuid(),
            CreatedAt = fixedNow.AddDays(-1),
        };
        var ps1 = new BrewPlanStepRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = revisionId,
            SourceRecipeVersionId = recipeVersionId,
            Kind = "Heating",
            Position = 0,
            Name = "Heat",
            DurationSeconds = 300,
        };
        var ps2 = new BrewPlanStepRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = revisionId,
            SourceRecipeVersionId = recipeVersionId,
            Kind = "Timed",
            Position = 1,
            Name = "Mash",
            DurationSeconds = 3600,
        };

        db.Attach(planRow);
        db.Attach(revRow);
        db.Attach(ps1);
        db.Attach(ps2);
        uow.RegisterTable([planRow]);
        uow.RegisterTable([revRow]);
        uow.RegisterTable([ps1, ps2]);

        var repo = new BrewSessionWriteRepository(
            uow,
            db,
            new BrewPlanReservationReadRepository(uow),
            new BrewVolumeAndEquipmentCalculator(),
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );

        // StartSession: plan 1 -> 2, session = 1, steps = 1, op = 1
        var startRes = await repo.StartSessionAsync(
            ownerId,
            new PreparedStartBrewSession(
                "tk-start",
                validHash,
                planId,
                1L,
                false,
                "Tracked Brew",
                fixedNow,
                null,
                null
            )
        );
        Assert.True(startRes.IsSuccess, $"Unexpected error: {startRes.Error}");
        Assert.Equal(2L, planRow.ConcurrencyVersion);
        Assert.Equal(1L, startRes.Value!.SessionConcurrencyVersion);
        var createdSessionId = startRes.Value.SessionDetails!.Metadata.BrewSessionId;
        var sessionRow = uow.GetTable<BrewSessionRow>().Single(s => s.Id == createdSessionId);
        Assert.Equal(1L, sessionRow.ConcurrencyVersion);

        var opRow = uow.GetTable<DomainOperationRow>().Single(o => o.IdempotencyKey == "tk-start");
        Assert.Equal(1L, opRow.ConcurrencyVersion);

        var stepRows = uow.GetTable<BrewSessionStepRow>().OrderBy(s => s.Position).ToList();
        Assert.All(stepRows, s => Assert.Equal(1L, s.ConcurrencyVersion));

        // UpdateMetadata: session 1 -> 2
        var metaRes = await repo.UpdateSessionMetadataAsync(
            ownerId,
            new PreparedUpdateBrewSessionMetadata(
                "tk-meta",
                validHash,
                createdSessionId,
                1L,
                BrewSessionFieldPatch<string?>.Of("Renamed"),
                default,
                default
            )
        );
        Assert.True(metaRes.IsSuccess);
        Assert.Equal(2L, sessionRow.ConcurrencyVersion);

        // StartStep on step 0: session 2 -> 3, step 0: 1 -> 2, step 1 unchanged at 1 (Start at same fixedNow keeps estEnd=fixedNow+5m so step 1 estimate didn't change)
        var stepStartRes = await repo.StartStepAsync(
            ownerId,
            new PreparedStartBrewSessionStep(
                "tk-s0",
                validHash,
                createdSessionId,
                stepRows[0].Id,
                2L,
                1L,
                fixedNow,
                null
            )
        );
        Assert.True(stepStartRes.IsSuccess);
        Assert.Equal(3L, sessionRow.ConcurrencyVersion);
        Assert.Equal(2L, stepRows[0].ConcurrencyVersion);
        Assert.Equal(1L, stepRows[1].ConcurrencyVersion);

        // ReportTemperatureReached 1 min early (fixedNow + 4m) with AutoStartNextStep=true:
        // session 3 -> 4, step 0: 2 -> 3, step 1: 1 -> 2!
        var tempRes = await repo.ReportTemperatureReachedAsync(
            ownerId,
            new PreparedReportBrewTemperatureReached(
                "tk-temp",
                validHash,
                createdSessionId,
                stepRows[0].Id,
                3L,
                2L,
                fixedNow.AddMinutes(4),
                72m,
                AutoStartNextStep: true,
                Notes: null
            )
        );
        Assert.True(tempRes.IsSuccess);
        Assert.Equal(4L, sessionRow.ConcurrencyVersion);
        Assert.Equal(3L, stepRows[0].ConcurrencyVersion);
        Assert.Equal(2L, stepRows[1].ConcurrencyVersion);
    }

    [Fact]
    public void WriteRepository_read_projections_translate_cleanly_to_Npgsql_SQL()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=synthetic")
            .Options;
        using var db = new BrewBotDbContext(options, new FixedTimeProvider(fixedNow));

        Assert.Contains(
            "brew_plan_revision",
            BrewSessionWriteRepository
                .BuildStartPlanRevisionQueryable(
                    db.Set<BrewPlanRevisionRow>(),
                    ownerId,
                    planId,
                    revisionId
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "brew_plan_equipment",
            BrewSessionWriteRepository
                .BuildPlanEquipmentSelectionQueryable(
                    db.Set<BrewPlanEquipmentRow>(),
                    ownerId,
                    planId,
                    revisionId
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "brew_plan_step",
            BrewSessionWriteRepository
                .BuildPlanStepsForCloneQueryable(
                    db.Set<BrewPlanStepRow>(),
                    ownerId,
                    planId,
                    revisionId
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "brew_plan_revision",
            BrewSessionWriteRepository
                .BuildFrozenRevisionQueryable(
                    db.Set<BrewPlanRevisionRow>(),
                    ownerId,
                    planId,
                    revisionId
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "brew_session_step",
            BrewSessionWriteRepository
                .BuildSessionStepDetailsQueryable(
                    db.Set<BrewSessionStepRow>(),
                    ownerId,
                    sessionId,
                    planId,
                    revisionId
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        var usagesSql = BrewSessionWriteRepository
            .BuildActiveUsagesQueryable(
                db.Set<BrewIngredientUsageRow>(),
                db.Set<BrewUsageRevisionRow>(),
                ownerId,
                sessionId,
                planId,
                revisionId
            )
            .ToQueryString();
        Assert.Contains("brew_ingredient_usage", usagesSql, StringComparison.Ordinal);
        Assert.Contains("brew_usage_revision", usagesSql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Step_commands_guard_long_MaxValue_on_target_and_cascaded_steps_without_overflow()
    {
        var uow = new CapturingUnitOfWork();
        SeedBrewSessionWithSteps(uow, "Brewing");
        var steps = uow.GetTable<BrewSessionStepRow>()
            .Where(s => !s.ParentStepId.HasValue)
            .OrderBy(s => s.Position)
            .ToList();
        var step0 = steps[0];
        var step1 = steps[1];
        var step2 = steps[2];

        // 1. Target step at long.MaxValue with ExpectedStepConcurrencyVersion == null -> Conflict (no OverflowException)
        step0.ConcurrencyVersion = long.MaxValue;
        var repo = new BrewSessionWriteRepository(
            uow,
            CreateDummyDbContext(fixedNow),
            new BrewPlanReservationReadRepository(uow),
            new BrewVolumeAndEquipmentCalculator(),
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );

        var startMax = await repo.StartStepAsync(
            ownerId,
            new PreparedStartBrewSessionStep(
                "k-max-target",
                validHash,
                sessionId,
                step0.Id,
                1L,
                null,
                fixedNow,
                null
            )
        );
        Assert.False(startMax.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, startMax.Error!.Kind);
        Assert.Equal("ExpectedStepConcurrencyVersion", startMax.Error.Field);

        // 2. Downstream cascaded step at long.MaxValue -> Conflict before mutating DB!
        step0.ConcurrencyVersion = 1L;
        step1.ConcurrencyVersion = long.MaxValue;
        var cascadeMax = await repo.StartStepAsync(
            ownerId,
            new PreparedStartBrewSessionStep(
                "k-max-cascade",
                validHash,
                sessionId,
                step0.Id,
                1L,
                1L,
                fixedNow.AddMinutes(5),
                null
            )
        );
        Assert.False(cascadeMax.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, cascadeMax.Error!.Kind);
        Assert.Equal("ExpectedSessionConcurrencyVersion", cascadeMax.Error.Field);

        // 3. Auto-started next sibling at long.MaxValue on ReportTemperatureReachedAsync -> Conflict
        step1.ConcurrencyVersion = 1L;
        step2.ConcurrencyVersion = long.MaxValue;
        var tempMaxSibling = await repo.ReportTemperatureReachedAsync(
            ownerId,
            new PreparedReportBrewTemperatureReached(
                "k-max-sibling",
                validHash,
                sessionId,
                step1.Id,
                1L,
                1L,
                fixedNow.AddMinutes(44),
                72m,
                AutoStartNextStep: true,
                Notes: null
            )
        );
        Assert.False(tempMaxSibling.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, tempMaxSibling.Error!.Kind);
        Assert.Equal("ExpectedSessionConcurrencyVersion", tempMaxSibling.Error.Field);
    }

    [Fact]
    public async Task UpdateSessionMetadataAsync_projects_active_and_ignores_void_usages_and_works_on_cancelled_session()
    {
        var uow = new CapturingUnitOfWork();
        var session = SeedBrewSessionWithSteps(uow, "Cancelled");
        session.CancelledAt = fixedNow.AddMinutes(30);

        var activeUsageId = Guid.NewGuid();
        var activeRevId = Guid.NewGuid();
        var voidUsageId = Guid.NewGuid();
        var voidRevId = Guid.NewGuid();

        uow.RegisterTable([
            new BrewIngredientUsageRow
            {
                Id = activeUsageId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                StockMode = "Tracked",
                CurrentRevisionId = activeRevId,
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 1L,
            },
            new BrewIngredientUsageRow
            {
                Id = voidUsageId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                StockMode = "Untracked",
                CurrentRevisionId = voidRevId,
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 1L,
            },
        ]);
        uow.RegisterTable([
            new BrewUsageRevisionRow
            {
                Id = activeRevId,
                UserId = ownerId,
                UsageId = activeUsageId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                OriginalName = "Saaz Pellets",
                CanonicalAtUseId = maltCanonicalId,
                Amount = 50m,
                Unit = "g",
                IngredientKind = "Hop",
                AlphaAcidPercent = 3.5m,
                IsVoid = false,
                OccurredAt = fixedNow.AddMinutes(10),
                CreatedAt = fixedNow.AddMinutes(10),
                Notes = "Boil 60m",
            },
            new BrewUsageRevisionRow
            {
                Id = voidRevId,
                UserId = ownerId,
                UsageId = voidUsageId,
                BrewSessionId = sessionId,
                RevisionNumber = 2,
                OperationId = Guid.NewGuid(),
                OriginalName = "Voided Sugar",
                Amount = 100m,
                Unit = "g",
                IngredientKind = "Misc",
                IsVoid = true,
                OccurredAt = fixedNow.AddMinutes(15),
                CreatedAt = fixedNow.AddMinutes(15),
            },
        ]);

        var repo = new BrewSessionWriteRepository(
            uow,
            CreateDummyDbContext(fixedNow),
            new BrewPlanReservationReadRepository(uow),
            new BrewVolumeAndEquipmentCalculator(),
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );

        var cmd = new PreparedUpdateBrewSessionMetadata(
            "k-cancelled-meta",
            validHash,
            sessionId,
            1L,
            BrewSessionFieldPatch<string?>.Of("Cancelled Batch Note"),
            default,
            BrewSessionFieldPatch<string?>.Of("Public post-mortem")
        );

        var res = await repo.UpdateSessionMetadataAsync(ownerId, cmd);
        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.Equal("Cancelled", res.Value!.SessionDetails.Metadata.Status);
        Assert.Equal("Cancelled Batch Note", res.Value.SessionDetails.Metadata.Name);
        var activeActual = Assert.Single(res.Value.SessionDetails.ActualIngredients);
        Assert.Equal(activeUsageId, activeActual.UsageId);
        Assert.Equal(activeRevId, activeActual.RevisionId);
        Assert.Equal("Saaz Pellets", activeActual.OriginalName);
        Assert.Equal(50m, activeActual.Amount);

        var replay = await repo.UpdateSessionMetadataAsync(ownerId, cmd);
        Assert.True(replay.IsSuccess);
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(
            res.Value.SessionDetails.ActualIngredients,
            replay.Value.SessionDetails.ActualIngredients
        );
    }

    [Fact]
    public async Task StartSessionAsync_covers_physical_shortfall_gate_draft_plans_existing_session_conflict_and_equipment_occupied_warning()
    {
        // 1. Draft plan with sufficient stock + EquipmentOccupied warning (live occupancy)
        var uow = new CapturingUnitOfWork();
        SeedStartablePlan(uow, "Draft");
        var fermenterId = Guid.NewGuid();
        var otherSessionId = Guid.NewGuid();

        uow.RegisterTable([
            new BrewPlanEquipmentRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                EquipmentId = fermenterId,
                Role = "Fermenter",
                NameSnapshot = "Fermenter 30L",
                CapacityMl = 30000m,
            },
        ]);
        uow.RegisterTable([
            new EquipmentRow
            {
                Id = fermenterId,
                UserId = ownerId,
                Kind = "Fermenter",
                Name = "Fermenter 30L",
                OperationalStatus = "Serviceable",
                CapacityMl = 30000m,
                FermentationMaxMl = 27000m,
            },
        ]);
        uow.RegisterTable([
            new BrewSessionRow
            {
                Id = otherSessionId,
                UserId = ownerId,
                BrewPlanId = Guid.NewGuid(),
                PlanRevisionId = Guid.NewGuid(),
                Name = "Active IPA",
                Status = "Fermenting",
                StartedAt = fixedNow.AddDays(-3),
                ConcurrencyVersion = 1L,
            },
        ]);
        uow.RegisterTable([
            new BrewEquipmentUseRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = otherSessionId,
                BrewPlanId = Guid.NewGuid(),
                PlanRevisionId = Guid.NewGuid(),
                EquipmentId = fermenterId,
                Role = "Fermenter",
                NameSnapshot = "Fermenter 30L",
                StartedAt = fixedNow.AddDays(-3),
                EndedAt = null,
                CreatedAt = fixedNow.AddDays(-3),
                UpdatedAt = fixedNow.AddDays(-3),
                ConcurrencyVersion = 1L,
            },
        ]);

        var repo = new BrewSessionWriteRepository(
            uow,
            CreateDummyDbContext(fixedNow),
            new BrewPlanReservationReadRepository(uow),
            new BrewVolumeAndEquipmentCalculator(),
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );

        var startDraftOk = await repo.StartSessionAsync(
            ownerId,
            new PreparedStartBrewSession(
                "k-draft-ok",
                validHash,
                planId,
                1L,
                ConfirmStartWithShortfalls: false,
                Name: null,
                StartedAt: null,
                InternalNotes: null,
                PublicNotes: null
            )
        );
        Assert.True(startDraftOk.IsSuccess, $"Unexpected error: {startDraftOk.Error}");
        Assert.True(startDraftOk.Value!.Started);
        Assert.Contains(
            startDraftOk.Value.EquipmentWarnings,
            w =>
                w.WarningCode == "EquipmentOccupied"
                && w.RelatedSessionId == otherSessionId
                && w.RelatedSessionName == "Active IPA"
        );

        // 2. Plan that already has an existing session -> Conflict("BrewPlanId")
        var dupPlanUow = new CapturingUnitOfWork();
        SeedStartablePlan(dupPlanUow, "Planned");
        dupPlanUow.RegisterTable([
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                Status = "Brewing",
                StartedAt = fixedNow,
                ConcurrencyVersion = 1L,
            },
        ]);
        var dupPlanRepo = new BrewSessionWriteRepository(
            dupPlanUow,
            CreateDummyDbContext(fixedNow),
            new BrewPlanReservationReadRepository(dupPlanUow),
            new BrewVolumeAndEquipmentCalculator(),
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );
        var dupRes = await dupPlanRepo.StartSessionAsync(
            ownerId,
            new PreparedStartBrewSession(
                "k-dup-plan",
                validHash,
                planId,
                1L,
                false,
                null,
                null,
                null,
                null
            )
        );
        Assert.False(dupRes.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, dupRes.Error!.Kind);
        Assert.Equal("BrewPlanId", dupRes.Error.Field);

        // 3. Draft plan with physical shortfall only (ShortfallLineCount == 0, PhysicalBackingShortfallAmount > 0m)
        var physUow = new CapturingUnitOfWork();
        SeedStartablePlan(physUow, "Draft");
        var ingId = Guid.NewGuid();
        physUow.RegisterTable([
            new CanonicalIngredientRow
            {
                Id = maltCanonicalId,
                Kind = "Malt",
                Name = "Pilsner",
                IsActive = true,
            },
        ]);
        physUow.RegisterTable([
            new BrewPlanIngredientRow
            {
                Id = ingId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                SourceRecipeVersionId = recipeVersionId,
                CanonicalIngredientId = maltCanonicalId,
                OriginalName = "Pilsner",
                Amount = 5000m,
                Unit = "g",
                Position = 0,
                Stage = "Mash",
                PropertyBasis = "Recipe",
                StockMode = "Tracked",
            },
        ]);
        // Only 3000g physically on hand, even though 5000g was recorded reserved -> PhysicalBackingShortfallAmount = 2000m!
        physUow.RegisterTable([
            new InventoryItemRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                CanonicalIngredientId = maltCanonicalId,
                OriginalName = "Pilsner Bag",
                InitialUnit = "g",
                CurrentAmount = 3000m,
            },
        ]);
        physUow.RegisterTable([
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                PlanIngredientId = ingId,
                CanonicalIngredientId = maltCanonicalId,
                RequiredAmount = 5000m,
                ReservedAmount = 5000m,
                FulfilledAmount = 0m,
                RequiredUnit = "g",
                Status = "Active",
            },
        ]);

        var physRepo = new BrewSessionWriteRepository(
            physUow,
            CreateDummyDbContext(fixedNow),
            new BrewPlanReservationReadRepository(physUow),
            new BrewVolumeAndEquipmentCalculator(),
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );
        var physGate = await physRepo.StartSessionAsync(
            ownerId,
            new PreparedStartBrewSession(
                "k-phys-gate",
                validHash,
                planId,
                1L,
                ConfirmStartWithShortfalls: false,
                null,
                null,
                null,
                null
            )
        );
        Assert.True(physGate.IsSuccess);
        Assert.False(physGate.Value!.Started);
        Assert.True(physGate.Value.RequiresShortfallConfirmation);
        Assert.Equal(0, physGate.Value.Coverage.ShortfallLineCount);
        Assert.Contains(physGate.Value.Coverage.Lines, l => l.PhysicalBackingShortfallAmount > 0m);
    }

    [Fact]
    public async Task Step_and_replay_edge_cases_cover_temperature_without_autostart_pending_last_step_cancelled_timing_and_operation_conflicts()
    {
        var uow = new CapturingUnitOfWork();
        var session = SeedBrewSessionWithSteps(uow, "Brewing");
        var steps = uow.GetTable<BrewSessionStepRow>()
            .Where(s => !s.ParentStepId.HasValue)
            .OrderBy(s => s.Position)
            .ToList();
        var step0 = steps[0]; // Rest 62C (Pending)
        var step4 = steps[3]; // Boil (last Pending root step)

        var repo = new BrewSessionWriteRepository(
            uow,
            CreateDummyDbContext(fixedNow),
            new BrewPlanReservationReadRepository(uow),
            new BrewVolumeAndEquipmentCalculator(),
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );

        // 1. ReportTemperatureReachedAsync on Pending step with AutoStartNextStep = false -> single event, next sibling stays Pending & cascaded
        var reached0 = fixedNow.AddMinutes(35);
        var noAuto = await repo.ReportTemperatureReachedAsync(
            ownerId,
            new PreparedReportBrewTemperatureReached(
                "k-temp-noauto",
                validHash,
                sessionId,
                step0.Id,
                1L,
                1L,
                reached0,
                62m,
                AutoStartNextStep: false,
                Notes: null
            )
        );
        Assert.True(noAuto.IsSuccess);
        Assert.Null(noAuto.Value!.StartedNextStep);
        Assert.Single(noAuto.Value.Events);
        Assert.Equal("Pending", noAuto.Value.Steps.Single(s => s.StepId == steps[1].Id).Status);
        Assert.Equal(
            reached0,
            noAuto.Value.Steps.Single(s => s.StepId == steps[1].Id).EstimatedStartAt
        );

        // 2. ReportTemperatureReachedAsync on last step with AutoStartNextStep = true -> StartedNextStep is null
        var lastTemp = await repo.ReportTemperatureReachedAsync(
            ownerId,
            new PreparedReportBrewTemperatureReached(
                "k-temp-last",
                validHash,
                sessionId,
                step4.Id,
                2L,
                2L,
                fixedNow.AddMinutes(90),
                100m,
                AutoStartNextStep: true,
                Notes: "Boiling"
            )
        );
        Assert.True(lastTemp.IsSuccess);
        Assert.Null(lastTemp.Value!.StartedNextStep);
        Assert.Single(lastTemp.Value.Events);

        // 3. Cross-command IdempotencyKey reuse (same key + hash, different Kind) -> Conflict("IdempotencyKey")
        var crossKind = await repo.StartStepAsync(
            ownerId,
            new PreparedStartBrewSessionStep(
                "k-temp-noauto",
                validHash,
                sessionId,
                steps[1].Id,
                3L,
                null,
                fixedNow,
                null
            )
        );
        Assert.False(crossKind.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, crossKind.Error!.Kind);
        Assert.Equal("IdempotencyKey", crossKind.Error.Field);

        // 4. Non-Committed ("Prepared") DomainOperation on replay -> Conflict("IdempotencyKey")
        uow.RegisterTable([
            new DomainOperationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                Kind = "BrewSessionStepStart",
                IdempotencyKey = "k-prepared-op",
                RequestHash = validHash,
                Status = "Prepared",
                CreatedAt = fixedNow,
            },
        ]);
        var preparedReplay = await repo.StartStepAsync(
            ownerId,
            new PreparedStartBrewSessionStep(
                "k-prepared-op",
                validHash,
                sessionId,
                steps[1].Id,
                3L,
                null,
                fixedNow,
                null
            )
        );
        Assert.False(preparedReplay.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, preparedReplay.Error!.Kind);
        Assert.Equal("IdempotencyKey", preparedReplay.Error.Field);

        // 5. CorrectStepTimingAsync on Cancelled session keeps Status == "Cancelled" and does NOT cascade Pending steps
        session.Status = "Cancelled";
        session.CancelledAt = fixedNow.AddMinutes(100);
        var pendingBefore = steps[1].EstimatedStartAt;
        var cancelledCorr = await repo.CorrectStepTimingAsync(
            ownerId,
            new PreparedCorrectBrewSessionStepTiming(
                "k-corr-cancelled",
                validHash,
                sessionId,
                step0.Id,
                3L,
                null,
                BrewSessionFieldPatch<DateTimeOffset>.Of(fixedNow.AddMinutes(5)),
                BrewSessionFieldPatch<DateTimeOffset>.Of(fixedNow.AddMinutes(25)),
                "Fix after cancel"
            )
        );
        Assert.True(cancelledCorr.IsSuccess, $"Unexpected error: {cancelledCorr.Error}");
        Assert.Equal("Cancelled", cancelledCorr.Value!.SessionStatus);
        Assert.Equal(
            pendingBefore,
            cancelledCorr.Value.Steps.Single(s => s.StepId == steps[1].Id).EstimatedStartAt
        );
    }

    [Fact]
    public async Task Stabilization_fixes_cover_step_estimates_error_fields_cycles_fk_audit_cross_check_and_detachment()
    {
        // 1. MINOR-2: StartStepAsync clears stale EstimatedEndAt when DurationSeconds is null;
        //    ReportTemperatureReachedAsync preserves original EstimatedStartAt on auto-started sibling.
        var uow = new CapturingUnitOfWork();
        var session = SeedBrewSessionWithSteps(uow, "Brewing");
        var steps = uow.GetTable<BrewSessionStepRow>()
            .Where(s => !s.ParentStepId.HasValue)
            .OrderBy(s => s.Position)
            .ToList();
        var planSteps = uow.GetTable<BrewPlanStepRow>().ToList();

        // Step 0: remove DurationSeconds on its plan step, give it stale EstimatedEndAt
        planSteps.Single(p => p.Id == steps[0].PlanStepId).DurationSeconds = null;
        steps[0].EstimatedEndAt = fixedNow.AddMinutes(99);
        var origEstStart1 = steps[1].EstimatedStartAt;
        var origEstStart2 = steps[2].EstimatedStartAt;

        var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewSessionWriteRepository(
            uow,
            db,
            new BrewPlanReservationReadRepository(uow),
            new BrewVolumeAndEquipmentCalculator(),
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );

        var startOpen = await repo.StartStepAsync(
            ownerId,
            new PreparedStartBrewSessionStep(
                "k-open-start",
                validHash,
                sessionId,
                steps[0].Id,
                1L,
                1L,
                fixedNow.AddMinutes(2),
                null
            )
        );
        Assert.True(startOpen.IsSuccess, $"Unexpected error: {startOpen.Error}");
        Assert.Null(startOpen.Value!.UpdatedStep.EstimatedEndAt);

        // 2. MINOR-3: CompleteStepAsync on Pending step with OccurredAt=null & ActualStartAt > now -> InvalidRequest("ActualStartAt")
        var badStart = await repo.CompleteStepAsync(
            ownerId,
            new PreparedCompleteBrewSessionStep(
                "k-bad-actual-start",
                validHash,
                sessionId,
                steps[1].Id,
                startOpen.Value.SessionConcurrencyVersion,
                ExpectedStepConcurrencyVersion: null,
                OccurredAt: null,
                ActualStartAt: fixedNow.AddMinutes(10),
                Notes: null
            )
        );
        Assert.False(badStart.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, badStart.Error!.Kind);
        Assert.Equal("ActualStartAt", badStart.Error.Field);
        Assert.Equal(1, uow.CleanRolledBackTransactionCount);

        // 3. NIT-2 + MINOR-2: ReportTemperatureReachedAsync with 72.345m preserves exact decimal & nextSibling.EstimatedStartAt
        steps[2].EstimatedStartAt = origEstStart2;
        var tempExact = await repo.ReportTemperatureReachedAsync(
            ownerId,
            new PreparedReportBrewTemperatureReached(
                "k-temp-exact",
                validHash,
                sessionId,
                steps[1].Id,
                startOpen.Value.SessionConcurrencyVersion,
                ExpectedStepConcurrencyVersion: null,
                fixedNow.AddMinutes(44),
                72.345m,
                AutoStartNextStep: true,
                Notes: null
            )
        );
        Assert.True(tempExact.IsSuccess, $"Unexpected error: {tempExact.Error}");
        Assert.Contains("72.345°C", tempExact.Value!.Events[0].Description);
        Assert.Equal(origEstStart2, tempExact.Value.StartedNextStep!.EstimatedStartAt);
        Assert.Equal(fixedNow.AddMinutes(44), tempExact.Value.StartedNextStep.ActualStartAt);
        Assert.Equal(fixedNow.AddMinutes(64), tempExact.Value.StartedNextStep.EstimatedEndAt);

        // Also check 72.00m strips trailing zeros ("72°C")
        var tempTrailingZero = await repo.ReportTemperatureReachedAsync(
            ownerId,
            new PreparedReportBrewTemperatureReached(
                "k-temp-zero",
                validHash,
                sessionId,
                steps[2].Id,
                tempExact.Value.SessionConcurrencyVersion,
                ExpectedStepConcurrencyVersion: null,
                fixedNow.AddMinutes(64),
                72.00m,
                AutoStartNextStep: false,
                Notes: null
            )
        );
        Assert.True(tempTrailingZero.IsSuccess);
        Assert.Contains("72°C", tempTrailingZero.Value!.Events[0].Description);

        // 4. MINOR-4: DomainAuditRow and BrewEventRow are detached after commit so DetectChanges never touches disposed JsonDocuments
        Assert.Empty(db.ChangeTracker.Entries<DomainAuditRow>());
        Assert.Empty(db.ChangeTracker.Entries<BrewEventRow>());
        db.ChangeTracker.DetectChanges();

        // 5. NIT-4: Replay audit payload with mismatched BrewSessionId -> InvalidData("IdempotencyKey")
        var tempAudit = uow
            .AddedEntities.OfType<DomainAuditRow>()
            .Single(a =>
                a.Action == "BrewSessionTemperatureReached"
                && a.OperationId == tempExact.Value.OperationId
            );
        uow.OverrideAuditJson(
            tempAudit.Id,
            uow.GetTable<DomainAuditRow>()
                .Where(a => a.Id == tempAudit.Id)
                .Select(a => a.Details!)
                .Single()
                .RootElement.GetRawText()
                .Replace(
                    sessionId.ToString("D"),
                    Guid.NewGuid().ToString("D"),
                    StringComparison.Ordinal
                )
        );
        var corruptReplay = await repo.ReportTemperatureReachedAsync(
            ownerId,
            new PreparedReportBrewTemperatureReached(
                "k-temp-exact",
                validHash,
                sessionId,
                steps[1].Id,
                startOpen.Value.SessionConcurrencyVersion,
                ExpectedStepConcurrencyVersion: null,
                fixedNow.AddMinutes(44),
                72.345m,
                AutoStartNextStep: true,
                Notes: null
            )
        );
        Assert.False(corruptReplay.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, corruptReplay.Error!.Kind);
        Assert.Equal("IdempotencyKey", corruptReplay.Error.Field);
    }

    [Fact]
    public async Task StartSessionAsync_rejects_step_cycles_before_phase_1_and_maps_coverage_errors()
    {
        var uow = new CapturingUnitOfWork();
        SeedStartablePlan(uow, "Planned");
        var stepA = Guid.NewGuid();
        var stepB = Guid.NewGuid();
        uow.RegisterTable([
            new BrewPlanStepRow
            {
                Id = stepA,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                SourceRecipeVersionId = recipeVersionId,
                ParentStepId = stepB,
                Kind = "Action",
                Position = 0,
                Name = "Cycle A",
            },
            new BrewPlanStepRow
            {
                Id = stepB,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                SourceRecipeVersionId = recipeVersionId,
                ParentStepId = stepA,
                Kind = "Action",
                Position = 1,
                Name = "Cycle B",
            },
        ]);

        var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewSessionWriteRepository(
            uow,
            db,
            new BrewPlanReservationReadRepository(uow),
            new BrewVolumeAndEquipmentCalculator(),
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );

        var res = await repo.StartSessionAsync(
            ownerId,
            new PreparedStartBrewSession(
                "k-cycle",
                validHash,
                planId,
                1L,
                true,
                null,
                null,
                null,
                null
            )
        );
        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
        Assert.Equal("PlanSteps", res.Error.Field);
        Assert.Empty(uow.PhaseStates);
        Assert.Equal(1, uow.CleanRolledBackTransactionCount);

        var authRepo = new BrewSessionWriteRepository(
            uow,
            db,
            new StubCoverageReadRepo(new QueryError(QueryFailureKind.AuthenticationRequired)),
            new BrewVolumeAndEquipmentCalculator(),
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );
        var authRes = await authRepo.StartSessionAsync(
            ownerId,
            new PreparedStartBrewSession(
                "k-auth",
                validHash,
                planId,
                1L,
                true,
                null,
                null,
                null,
                null
            )
        );
        Assert.Equal(CommandFailureKind.AuthenticationRequired, authRes.Error!.Kind);
    }

    [Fact]
    public async Task UpdateSessionMetadataAsync_rejects_null_usage_revision_cleanly_without_mutating_session()
    {
        var uow = new CapturingUnitOfWork();
        var session = SeedBrewSessionWithSteps(uow, "Brewing");
        uow.RegisterTable([
            new BrewIngredientUsageRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                StockMode = "Tracked",
                CurrentRevisionId = Guid.NewGuid(),
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 1L,
            },
        ]);

        var repo = new BrewSessionWriteRepository(
            uow,
            CreateDummyDbContext(fixedNow),
            new BrewPlanReservationReadRepository(uow),
            new BrewVolumeAndEquipmentCalculator(),
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );

        var res = await repo.UpdateSessionMetadataAsync(
            ownerId,
            new PreparedUpdateBrewSessionMetadata(
                "k-null-rev",
                validHash,
                sessionId,
                1L,
                BrewSessionFieldPatch<string?>.Of("Changed"),
                default,
                default
            )
        );
        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
        Assert.Equal("CurrentRevisionId", res.Error.Field);
        Assert.Equal("Initial Name", session.Name);
        Assert.Equal(1, uow.CleanRolledBackTransactionCount);
    }

    [Fact]
    public async Task Real_EfUnitOfWork_is_not_poisoned_by_early_business_errors_in_BrewSessionWriteRepository()
    {
        var memSession = new NonPoisoningInMemorySession();
        var plan = new BrewPlanRow
        {
            Id = planId,
            UserId = ownerId,
            SourceRecipeVersionId = recipeVersionId,
            SourceRecipeName = "Pilsner",
            Name = "Weekend Pilsner",
            Status = "Planned",
            SchedulePrecision = "Unscheduled",
            CurrentRevisionId = revisionId,
            ConcurrencyVersion = 1L,
            CreatedAt = fixedNow,
            UpdatedAt = fixedNow,
        };
        memSession.RegisterTable([plan]);

        await using var uow = new EfUnitOfWork(memSession, new FixedTimeProvider(fixedNow));
        var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewSessionWriteRepository(
            uow,
            db,
            new BrewPlanReservationReadRepository(uow),
            new BrewVolumeAndEquipmentCalculator(),
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );

        // 1. Early Conflict on StartSessionAsync -> RollbackCleanAsync -> UoW remains usable
        var conflict = await repo.StartSessionAsync(
            ownerId,
            new PreparedStartBrewSession(
                "k-conf",
                validHash,
                planId,
                99L,
                true,
                null,
                null,
                null,
                null
            )
        );
        Assert.False(conflict.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, conflict.Error!.Kind);
        Assert.Equal(1, memSession.RollbackCount);

        // 2. Subsequent operation in the SAME EfUnitOfWork scope succeeds without InvalidOperationException
        var notFound = await repo.UpdateSessionMetadataAsync(
            ownerId,
            new PreparedUpdateBrewSessionMetadata(
                "k-nf",
                validHash,
                Guid.NewGuid(),
                1L,
                BrewSessionFieldPatch<string?>.Of("X"),
                default,
                default
            )
        );
        Assert.False(notFound.IsSuccess);
        Assert.Equal(CommandFailureKind.NotFound, notFound.Error!.Kind);
        Assert.Equal(2, memSession.RollbackCount);

        await uow.SaveChangesAsync();
        Assert.Equal(1, memSession.FlushCount);
    }

    private sealed class StubCoverageReadRepo(QueryError error) : IBrewPlanReservationReadRepository
    {
        public Task<QueryResult<BrewPlanCoverage>> GetPlanCoverageAsync(
            Guid ownerId,
            BrewPlanCoverageQuery query,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(QueryResult<BrewPlanCoverage>.Failure(error));

        public Task<QueryResult<BrewPlanReservationsDetails>> GetPlanReservationsAsync(
            Guid ownerId,
            BrewPlanReservationsQuery query,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();
    }

    private sealed class NonPoisoningInMemorySession : IUnitOfWorkSession
    {
        private readonly Dictionary<Type, object> tables = new();
        public bool HasQueryFault { get; set; }
        public bool HasPendingChanges => false;
        public int FlushCount { get; private set; }
        public int RollbackCount { get; private set; }

        public void RegisterTable<T>(IEnumerable<T> rows)
            where T : class => this.tables[typeof(T)] = rows.ToList();

        public IQueryable<T> GetTable<T>()
            where T : class =>
            this.tables.TryGetValue(typeof(T), out var rows) && rows is IEnumerable<T> typed
                ? typed.AsTestAsyncQueryable()
                : Enumerable.Empty<T>().AsTestAsyncQueryable();

        public void Add<T>(T entity)
            where T : class { }

        public void AddRange<T>(IReadOnlyCollection<T> entities)
            where T : class { }

        public void Remove<T>(T entity)
            where T : class { }

        public void RemoveRange<T>(IReadOnlyCollection<T> entities)
            where T : class { }

        public Task BeginAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task FlushAsync(CancellationToken cancellationToken)
        {
            this.FlushCount++;
            return Task.CompletedTask;
        }

        public Task CommitAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task RollbackAsync(CancellationToken cancellationToken)
        {
            this.RollbackCount++;
            return Task.CompletedTask;
        }

        public Task DisposeTransactionAsync(CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static BrewPlanRow SeedStartablePlan(CapturingUnitOfWork uow, string status)
    {
        var plan = new BrewPlanRow
        {
            Id = planId,
            UserId = ownerId,
            SourceRecipeVersionId = recipeVersionId,
            SourceRecipeName = "Pilsner",
            Name = "Weekend Pilsner",
            Status = status,
            SchedulePrecision = "Unscheduled",
            CurrentRevisionId = revisionId,
            ConcurrencyVersion = 1L,
            CreatedAt = fixedNow.AddDays(-1),
            UpdatedAt = fixedNow.AddDays(-1),
        };
        var rev = new BrewPlanRevisionRow
        {
            Id = revisionId,
            UserId = ownerId,
            BrewPlanId = planId,
            SourceRecipeVersionId = recipeVersionId,
            RevisionNumber = 1,
            NameSnapshot = "Weekend Pilsner v1",
            TargetVolumeMl = 25000m,
            TargetVolumeBasis = "IntoFermenter",
            OperationId = Guid.NewGuid(),
            CreatedAt = fixedNow.AddDays(-1),
        };
        uow.RegisterTable([plan]);
        uow.RegisterTable([rev]);
        return plan;
    }

    private static BrewSessionRow SeedBrewSessionWithSteps(CapturingUnitOfWork uow, string status)
    {
        SeedStartablePlan(uow, "Started");
        var ps1 = Guid.NewGuid();
        var ps2 = Guid.NewGuid();
        var ps3 = Guid.NewGuid();
        var ps4 = Guid.NewGuid();
        var ps5 = Guid.NewGuid();

        uow.RegisterTable([
            new BrewPlanStepRow
            {
                Id = ps1,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                SourceRecipeVersionId = recipeVersionId,
                Kind = "Timed",
                Position = 0,
                Name = "Rest 62C",
                DurationSeconds = 2400,
            },
            new BrewPlanStepRow
            {
                Id = ps2,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                SourceRecipeVersionId = recipeVersionId,
                Kind = "Heating",
                Position = 1,
                Name = "Heat to 72C",
                DurationSeconds = 300,
            },
            new BrewPlanStepRow
            {
                Id = ps3,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                SourceRecipeVersionId = recipeVersionId,
                Kind = "Timed",
                Position = 2,
                Name = "Rest 72C",
                DurationSeconds = 1200,
            },
            new BrewPlanStepRow
            {
                Id = ps4,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                SourceRecipeVersionId = recipeVersionId,
                ParentStepId = ps3,
                Kind = "Measurement",
                Position = 0,
                Name = "Check pH",
                RelativeOffsetSeconds = 600,
                ExpectedMeasurement = "PH",
            },
            new BrewPlanStepRow
            {
                Id = ps5,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                SourceRecipeVersionId = recipeVersionId,
                Kind = "Timed",
                Position = 3,
                Name = "Boil",
                DurationSeconds = 3600,
            },
        ]);

        var session = new BrewSessionRow
        {
            Id = sessionId,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = revisionId,
            Name = "Initial Name",
            Status = status,
            StartedAt = fixedNow,
            RemindersEnabled = true,
            ConcurrencyVersion = 1L,
            CreatedAt = fixedNow,
            UpdatedAt = fixedNow,
        };
        uow.RegisterTable([session]);

        var s1Id = Guid.NewGuid();
        var s2Id = Guid.NewGuid();
        var s3Id = Guid.NewGuid();
        var s4Id = Guid.NewGuid();
        var s5Id = Guid.NewGuid();

        uow.RegisterTable([
            new BrewSessionStepRow
            {
                Id = s1Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                PlanStepId = ps1,
                Kind = "Timed",
                NameSnapshot = "Rest 62C",
                Position = 0,
                Status = "Pending",
                EstimatedStartAt = fixedNow,
                EstimatedEndAt = fixedNow.AddMinutes(40),
                ConcurrencyVersion = 1L,
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
            },
            new BrewSessionStepRow
            {
                Id = s2Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                PlanStepId = ps2,
                Kind = "Heating",
                NameSnapshot = "Heat to 72C",
                Position = 1,
                Status = "Pending",
                EstimatedStartAt = fixedNow.AddMinutes(40),
                EstimatedEndAt = fixedNow.AddMinutes(45),
                ConcurrencyVersion = 1L,
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
            },
            new BrewSessionStepRow
            {
                Id = s3Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                PlanStepId = ps3,
                Kind = "Timed",
                NameSnapshot = "Rest 72C",
                Position = 2,
                Status = "Pending",
                EstimatedStartAt = fixedNow.AddMinutes(45),
                EstimatedEndAt = fixedNow.AddMinutes(65),
                ConcurrencyVersion = 1L,
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
            },
            new BrewSessionStepRow
            {
                Id = s4Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                PlanStepId = ps4,
                ParentStepId = s3Id,
                Kind = "Measurement",
                NameSnapshot = "Check pH",
                Position = 0,
                Status = "Pending",
                EstimatedStartAt = fixedNow.AddMinutes(55),
                ConcurrencyVersion = 1L,
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
            },
            new BrewSessionStepRow
            {
                Id = s5Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                PlanStepId = ps5,
                Kind = "Timed",
                NameSnapshot = "Boil",
                Position = 3,
                Status = "Pending",
                EstimatedStartAt = fixedNow.AddMinutes(65),
                EstimatedEndAt = fixedNow.AddMinutes(125),
                ConcurrencyVersion = 1L,
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
            },
        ]);

        return session;
    }

    private static long ComputeOwnerPlanLockKey(Guid id)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"brewbot:brew-plan:v1:{id:N}"));
        return System.Buffers.Binary.BinaryPrimitives.ReadInt64BigEndian(hash);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class CapturingUnitOfWork : IUnitOfWork
    {
        private readonly RepositoryTestUnitOfWork inner = new();
        private readonly Dictionary<Guid, string> capturedAuditJson = [];
        private readonly Dictionary<Guid, string> capturedEventMetadataJson = [];

        public string? GetEventMetadataJson(Guid eventId) =>
            this.capturedEventMetadataJson.TryGetValue(eventId, out var json) ? json : null;

        public List<(
            string? OpStatus,
            string? PlanStatus,
            int SessionCount,
            int StepCount,
            Guid? TargetSessionId
        )> PhaseStates { get; } = [];

        public int CommittedTransactionCount { get; private set; }
        public int CleanRolledBackTransactionCount { get; private set; }
        public int DisposedUncommittedTransactionCount { get; private set; }

        public IReadOnlyList<object> AddedEntities => this.inner.AddedEntities;

        public void RegisterTable<T>(IEnumerable<T> rows)
            where T : class => this.inner.RegisterTable(rows);

        public IRepository<T> GetRepository<T>()
            where T : class => this.inner.GetRepository<T>();

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (typeof(T) == typeof(DomainAuditRow))
            {
                this.RehydrateAudits();
            }

            var registered = this.inner.GetTable<T>().ToList();
            var added = this.inner.AddedEntities.OfType<T>();
            return registered.Concat(added).AsTestAsyncQueryable();
        }

        private void RehydrateAudits()
        {
            foreach (var audit in this.inner.AddedEntities.OfType<DomainAuditRow>())
            {
                if (this.capturedAuditJson.TryGetValue(audit.Id, out var json))
                {
                    audit.Details = JsonDocument.Parse(json);
                }
            }
        }

        public void OverrideAuditJson(Guid auditId, string json)
        {
            this.capturedAuditJson[auditId] = json;
            foreach (var audit in this.inner.AddedEntities.OfType<DomainAuditRow>())
            {
                if (audit.Id == auditId)
                {
                    audit.Details = JsonDocument.Parse(json);
                }
            }
        }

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
            var plan = this.inner.GetTable<BrewPlanRow>().FirstOrDefault();
            var sessionCount = this.inner.AddedEntities.OfType<BrewSessionRow>().Count();
            var stepCount = this.inner.AddedEntities.OfType<BrewSessionStepRow>().Count();
            this.PhaseStates.Add(
                (latestOp?.Status, plan?.Status, sessionCount, stepCount, latestOp?.TargetSessionId)
            );

            foreach (var audit in this.inner.AddedEntities.OfType<DomainAuditRow>())
            {
                if (!this.capturedAuditJson.ContainsKey(audit.Id) && audit.Details is not null)
                {
                    var json = JsonSerializer.Serialize(audit.Details.RootElement);
                    this.capturedAuditJson[audit.Id] = json;
                }
            }

            foreach (var ev in this.inner.AddedEntities.OfType<BrewEventRow>())
            {
                if (!this.capturedEventMetadataJson.ContainsKey(ev.Id) && ev.Metadata is not null)
                {
                    var json = JsonSerializer.Serialize(ev.Metadata.RootElement);
                    this.capturedEventMetadataJson[ev.Id] = json;
                }
            }

            return this.inner.SaveChangesAsync(cancellationToken);
        }

        public async Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        )
        {
            var innerTx = await this.inner.BeginTransactionAsync(cancellationToken);
            return new TrackingTransaction(this, innerTx);
        }

        private sealed class TrackingTransaction(
            CapturingUnitOfWork owner,
            IUnitOfWorkTransaction inner
        ) : IUnitOfWorkTransaction
        {
            private bool committed;
            private bool rolledBackClean;

            public async Task CommitAsync(CancellationToken cancellationToken = default)
            {
                await owner.SaveChangesAsync(cancellationToken);
                await inner.CommitAsync(cancellationToken);
                this.committed = true;
                owner.CommittedTransactionCount++;
            }

            public async Task RollbackCleanAsync(CancellationToken cancellationToken = default)
            {
                await inner.RollbackCleanAsync(cancellationToken);
                this.rolledBackClean = true;
                owner.CleanRolledBackTransactionCount++;
            }

            public async ValueTask DisposeAsync()
            {
                if (!this.committed && !this.rolledBackClean)
                {
                    owner.DisposedUncommittedTransactionCount++;
                }

                await inner.DisposeAsync();
            }
        }

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => this.inner.ExecuteAsync(action, cancellationToken);

        public ValueTask DisposeAsync() => this.inner.DisposeAsync();
    }

    private sealed class TrackedBrewSessionUnitOfWork(BrewBotDbContext dbContext) : IUnitOfWork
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
                this.tables[typeof(T)] = new List<T> { entity };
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

        private sealed class DummyTransaction(TrackedBrewSessionUnitOfWork owner)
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

    private sealed class SuppressLockCommandInterceptor(List<long>? capturedLockKeys = null)
        : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (
                capturedLockKeys is not null
                && command.CommandText.Contains("pg_advisory_xact_lock", StringComparison.Ordinal)
                && command.Parameters.Count > 0
                && command.Parameters[0].Value is long lockKey
            )
            {
                capturedLockKeys.Add(lockKey);
            }

            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));
        }
    }

    private static BrewBotDbContext CreateDummyDbContext(
        DateTimeOffset now,
        List<long>? capturedLockKeys = null
    )
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(new SuppressLockCommandInterceptor(capturedLockKeys))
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

    private sealed class NoOpAutoRecalculator : IBrewActualResultAutoRecalculator
    {
        public Task<
            CommandResult<BrewActualResultAutoRecalculationResult>
        > ApplyAfterDomainFlushAsync(
            BrewSessionRow session,
            BrewActualResultWriteContext context,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                CommandResult<BrewActualResultAutoRecalculationResult>.Success(
                    new BrewActualResultAutoRecalculationResult(null)
                )
            );
    }
}
