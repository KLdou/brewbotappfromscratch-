using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionPostBrewAutoRecalculationTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly Guid planId = Guid.Parse("77777777-7777-7777-7777-777777777701");
    private static readonly Guid planRevisionId = Guid.Parse(
        "66666666-6666-6666-6666-666666666601"
    );
    private static readonly Guid boilStepId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid nonBoilStepId = Guid.Parse("10000000-0000-0000-0000-000000000002");
    private static readonly Guid planBoilStepId = Guid.Parse(
        "20000000-0000-0000-0000-000000000001"
    );
    private static readonly Guid planNonBoilStepId = Guid.Parse(
        "20000000-0000-0000-0000-000000000002"
    );
    private static readonly Guid equipmentId1 = Guid.Parse("99999999-9999-9999-9999-999999999901");
    private static readonly Guid equipmentId2 = Guid.Parse("99999999-9999-9999-9999-999999999902");
    private static readonly DateTimeOffset baseNow = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly string validHash = new('a', 64);

    [Fact]
    public void Constructor_rejects_null_dependencies()
    {
        var session = new PostBrewAutoRecalcTestSession();
        var clock = new FixedTimeProvider(baseNow);
        var uow = new EfUnitOfWork(session, clock);
        var db = CreateDummyDbContext(baseNow);
        var recalc = new TrackingAutoRecalculator();

        Assert.Throws<ArgumentNullException>(() =>
            new BrewSessionPostBrewWriteRepository(null!, db, recalc, clock)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewSessionPostBrewWriteRepository(uow, null!, recalc, clock)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewSessionPostBrewWriteRepository(uow, db, null!, clock)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewSessionPostBrewWriteRepository(uow, db, recalc, null!)
        );
    }

    [Fact]
    public async Task TransitionStageAsync_skips_when_no_steps_or_non_boil_step_and_recalculates_for_selected_boil_step_complete_and_start()
    {
        var boilStart = baseNow.AddHours(-1);
        var boilEnd = baseNow;

        // 1. CompleteStepId == session.BoilStepId -> exact Tinseth IBU = 41.52m, single version + 1, 0 extra audit rows, replay works
        var session = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 4L,
            boilStepId: boilStepId,
            hopOccurredAt: boilStart
        );
        var forecastId = Guid.NewGuid();
        session.Calculations.Add(MakeForecastCalc(forecastId, 4L));
        session.Sessions[0].CurrentCalculationId = forecastId;

        session.Steps.Add(
            CreateStep(
                nonBoilStepId,
                planNonBoilStepId,
                "Whirlpool",
                position: 0,
                status: "Pending",
                concurrencyVersion: 1L
            )
        );
        session.Steps.Add(
            CreateStep(
                boilStepId,
                planBoilStepId,
                "Boil",
                position: 1,
                status: "Active",
                concurrencyVersion: 2L,
                actualStartAt: boilStart
            )
        );

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        // 1a. Transition with no steps -> 0 new calcs, CurrentCalculationId preserved
        var noStepsCmd = new PreparedTransitionBrewSessionStage(
            "pb-no-steps",
            validHash,
            sessionId,
            4L,
            "Fermenting",
            "PrimaryFermentation",
            null,
            boilEnd,
            18m,
            20m,
            StartStepId: null,
            CompleteStepId: null,
            FillEquipmentId: null,
            FillPlanEquipmentId: null,
            FillRole: null,
            Notes: null
        );
        var noStepsRes = await repo.TransitionStageAsync(ownerId, noStepsCmd);
        Assert.True(noStepsRes.IsSuccess, $"Unexpected error: {noStepsRes.Error}");
        Assert.Equal(5L, noStepsRes.Value!.SessionConcurrencyVersion);
        Assert.Single(session.Calculations);
        Assert.Equal(forecastId, session.Sessions[0].CurrentCalculationId);

        // 1b. Non-boil StartStepId -> 0 new calcs, CurrentCalculationId preserved
        var nonBoilRes = await repo.TransitionStageAsync(
            ownerId,
            new PreparedTransitionBrewSessionStage(
                "pb-non-boil",
                validHash,
                sessionId,
                5L,
                "Fermenting",
                "SecondaryFermentation",
                null,
                boilEnd,
                null,
                null,
                StartStepId: nonBoilStepId,
                CompleteStepId: null,
                FillEquipmentId: null,
                FillPlanEquipmentId: null,
                FillRole: null,
                Notes: null
            )
        );
        Assert.True(nonBoilRes.IsSuccess, $"Unexpected error: {nonBoilRes.Error}");
        Assert.Equal(6L, nonBoilRes.Value!.SessionConcurrencyVersion);
        Assert.Single(session.Calculations);
        Assert.Equal(forecastId, session.Sessions[0].CurrentCalculationId);

        // 1c. CompleteStepId == session.BoilStepId -> new ActualResult with 41.52 IBU, single version+1, 0 extra audit rows
        var completeBoilCmd = new PreparedTransitionBrewSessionStage(
            "pb-comp-boil",
            validHash,
            sessionId,
            6L,
            "Fermenting",
            "Conditioning",
            null,
            boilEnd,
            null,
            null,
            StartStepId: null,
            CompleteStepId: boilStepId,
            FillEquipmentId: null,
            FillPlanEquipmentId: null,
            FillRole: null,
            Notes: null
        );
        var completeBoilRes = await repo.TransitionStageAsync(ownerId, completeBoilCmd);
        Assert.True(completeBoilRes.IsSuccess, $"Unexpected error: {completeBoilRes.Error}");
        Assert.Equal(7L, completeBoilRes.Value!.SessionConcurrencyVersion);
        Assert.Equal(7L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(2, session.Calculations.Count);
        var calcId = session.Sessions[0].CurrentCalculationId!.Value;
        Assert.NotEqual(forecastId, calcId);
        var calc = session.Calculations.Single(c => c.Id == calcId);
        Assert.Equal("ActualResult", calc.Scope);
        Assert.Equal(7L, calc.SessionVersion);
        Assert.Equal(41.52m, calc.Ibu);
        Assert.Equal(5.32m, calc.AbvPercent);
        Assert.Equal(boilStepId, calc.BoilStepId);
        Assert.Equal(3L, calc.BoilStepVersion);
        Assert.Equal("Completed", calc.BoilStepStatus);
        Assert.Equal(boilStart, calc.BoilStartedAt);
        Assert.Equal(boilEnd, calc.BoilEndedAt);
        Assert.Single(session.Audits, a => a.OperationId == completeBoilRes.Value.OperationId);

        // 1d. Replay works without extra calculations or writes
        Assert.Equal(3, session.CommitCount);
        var commitsBeforeReplay = session.CommitCount;
        var flushesBeforeReplay = session.FlushCount;
        var rollbacksBeforeReplay = session.RollbackCount;
        var opsBeforeReplay = session.Operations.Count;
        var eventsBeforeReplay = session.Events.Count;
        var auditsBeforeReplay = session.Audits.Count;
        var replay = await repo.TransitionStageAsync(ownerId, completeBoilCmd);
        Assert.True(replay.IsSuccess && replay.Value!.WasReplayed);
        Assert.Equal(completeBoilRes.Value.OperationId, replay.Value.OperationId);
        Assert.Equal(2, session.Calculations.Count);
        Assert.Equal(opsBeforeReplay, session.Operations.Count);
        Assert.Equal(eventsBeforeReplay, session.Events.Count);
        Assert.Equal(auditsBeforeReplay, session.Audits.Count);
        Assert.Equal(flushesBeforeReplay, session.FlushCount);
        Assert.Equal(commitsBeforeReplay, session.CommitCount);
        Assert.Equal(rollbacksBeforeReplay + 1, session.RollbackCount);
        Assert.False(db.ChangeTracker.HasChanges());
        Assert.Equal(calc.Id, session.Sessions[0].CurrentCalculationId);

        // 2. StartStepId == session.BoilStepId -> new ActualResult with BoilStepStatus = "Active"
        var startSession = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 1L,
            boilStepId: boilStepId
        );
        startSession.Steps.Add(
            CreateStep(
                boilStepId,
                planBoilStepId,
                "Boil",
                position: 0,
                status: "Pending",
                concurrencyVersion: 1L
            )
        );
        var startRepo = CreateRealRepo(startSession);
        var startBoilRes = await startRepo.TransitionStageAsync(
            ownerId,
            new PreparedTransitionBrewSessionStage(
                "pb-start-boil",
                validHash,
                sessionId,
                1L,
                "Fermenting",
                "PrimaryFermentation",
                null,
                baseNow,
                null,
                null,
                StartStepId: boilStepId,
                CompleteStepId: null,
                FillEquipmentId: null,
                FillPlanEquipmentId: null,
                FillRole: null,
                Notes: null
            )
        );
        Assert.True(startBoilRes.IsSuccess, $"Unexpected error: {startBoilRes.Error}");
        Assert.Equal(2L, startSession.Sessions[0].ConcurrencyVersion);
        var startCalc = Assert.Single(startSession.Calculations);
        Assert.Equal(startSession.Sessions[0].CurrentCalculationId, startCalc.Id);
        Assert.Equal("ActualResult", startCalc.Scope);
        Assert.Equal(boilStepId, startCalc.BoilStepId);
        Assert.Equal("Active", startCalc.BoilStepStatus);
        Assert.Equal(baseNow, startCalc.BoilStartedAt);
        Assert.Null(startCalc.BoilEndedAt);
    }

    [Fact]
    public async Task StageAsync_failure_inside_TransitionStageAsync_rolls_back_cleanly_without_commit()
    {
        var boilStart = baseNow.AddHours(-1);
        var failure = new CommandError(CommandFailureKind.InvalidData, "BrewPlanId");

        // 1. Writer failure path — shared real UoW, DbContext, and AutoRecalculator
        {
            var session = CreateStandardSession(
                status: "Brewing",
                concurrencyVersion: 4L,
                boilStepId: boilStepId
            );
            session.Steps.Add(
                CreateStep(
                    boilStepId,
                    planBoilStepId,
                    "Boil",
                    position: 0,
                    status: "Active",
                    concurrencyVersion: 2L,
                    actualStartAt: boilStart
                )
            );
            var baseline = session.ReadDurableSnapshot();
            using var db = CreateDummyDbContext(baseNow);
            var clock = new FixedTimeProvider(baseNow);
            var uow = new EfUnitOfWork(session, clock);
            session.TrackedContext = db;
            var spy = new StepRecalculationSpyWriter(
                inner: null,
                failWith: failure,
                () => session.FlushCount,
                () => session.Store.TentativeSnapshot
            );
            var recalc = new BrewActualResultAutoRecalculator(uow, db, spy);
            var repo = new BrewSessionPostBrewWriteRepository(uow, db, recalc, clock);

            var res = await repo.TransitionStageAsync(
                ownerId,
                new PreparedTransitionBrewSessionStage(
                    "pb-fail-boil",
                    validHash,
                    sessionId,
                    4L,
                    "Fermenting",
                    "PrimaryFermentation",
                    null,
                    baseNow,
                    null,
                    null,
                    StartStepId: null,
                    CompleteStepId: boilStepId,
                    FillEquipmentId: null,
                    FillPlanEquipmentId: null,
                    FillRole: null,
                    Notes: null
                )
            );

            Assert.False(res.IsSuccess);
            Assert.Equal(failure, res.Error);
            Assert.Equal(1, spy.CallCount);
            Assert.Equal(1, spy.FlushCountAtEntry.Single());
            Assert.Equal(1, session.FlushCount);
            Assert.Equal(0, session.CommitCount);
            Assert.Equal(1, session.RollbackCount);
            Assert.Null(session.Store.TentativeSnapshot);

            // Actual tentative changes reached flush BEFORE writer failure.
            var tentative = spy.TentativeAtEntry.Single();
            var tSession = tentative.Sessions.Single(s => s.Id == sessionId);
            Assert.Equal("Fermenting", tSession.Status);
            Assert.Equal(5L, tSession.ConcurrencyVersion);
            var tStep = tentative.Steps.Single(s => s.Id == boilStepId);
            Assert.Equal("Completed", tStep.Status);
            Assert.Equal(boilStart, tStep.ActualStartAt);
            Assert.Equal(baseNow, tStep.ActualEndAt);
            Assert.Single(tentative.Operations);
            Assert.Single(tentative.Audits);
            Assert.Single(tentative.Events);

            // Fresh reader confirms durable state matches baseline (zero leaked rows or mutations).
            StepRecalculationTestStore.AssertSnapshotsEqual(
                baseline,
                session.ReadDurableSnapshot()
            );
        }

        // 2. Durable success control — same shared UoW/DbContext/AutoRecalculator with real writer
        {
            var session = CreateStandardSession(
                status: "Brewing",
                concurrencyVersion: 4L,
                boilStepId: boilStepId
            );
            session.Steps.Add(
                CreateStep(
                    boilStepId,
                    planBoilStepId,
                    "Boil",
                    position: 0,
                    status: "Active",
                    concurrencyVersion: 2L,
                    actualStartAt: boilStart
                )
            );
            using var db = CreateDummyDbContext(baseNow);
            var clock = new FixedTimeProvider(baseNow);
            var uow = new EfUnitOfWork(session, clock);
            session.TrackedContext = db;
            var realWriter = new BrewActualResultWriter(
                uow,
                new BrewActualResultCalculator(
                    new BrewMeasurementCorrectionService(
                        new MeasurementCorrectionCalculator(),
                        new UnitConversionCalculator()
                    ),
                    new MeasurementCorrectionCalculator(),
                    new BrewRecipeAndBatchCalculator()
                )
            );
            var spy = new StepRecalculationSpyWriter(
                realWriter,
                failWith: null,
                () => session.FlushCount,
                () => session.Store.TentativeSnapshot
            );
            var recalc = new BrewActualResultAutoRecalculator(uow, db, spy);
            var repo = new BrewSessionPostBrewWriteRepository(uow, db, recalc, clock);

            var frozenExpectations = StepRecalculationTestStore.FreezeSeededExpectations(
                userId: ownerId,
                brewSessionId: sessionId,
                brewPlanId: planId,
                planRevisionId: planRevisionId,
                session.Selections,
                session.Measurements,
                session.UsageRevisions,
                _ => true
            );

            var ok = await repo.TransitionStageAsync(
                ownerId,
                new PreparedTransitionBrewSessionStage(
                    "pb-ok-boil",
                    validHash,
                    sessionId,
                    4L,
                    "Fermenting",
                    "PrimaryFermentation",
                    null,
                    baseNow,
                    null,
                    null,
                    StartStepId: null,
                    CompleteStepId: boilStepId,
                    FillEquipmentId: null,
                    FillPlanEquipmentId: null,
                    FillRole: null,
                    Notes: null
                )
            );

            Assert.True(ok.IsSuccess, $"Unexpected error: {ok.Error}");
            Assert.Equal(1, spy.CallCount);
            Assert.Equal(1, session.CommitCount);
            Assert.Equal(0, session.RollbackCount);
            Assert.Null(session.Store.TentativeSnapshot);

            var durable = session.ReadDurableSnapshot();
            var dSession = durable.Sessions.Single(s => s.Id == sessionId);
            Assert.Equal("Fermenting", dSession.Status);
            Assert.Equal(5L, dSession.ConcurrencyVersion);
            Assert.NotNull(dSession.CurrentCalculationId);
            var dStep = durable.Steps.Single(s => s.Id == boilStepId);
            Assert.Equal("Completed", dStep.Status);
            Assert.Equal(boilStart, dStep.ActualStartAt);
            Assert.Equal(baseNow, dStep.ActualEndAt);
            Assert.Single(durable.Operations);
            Assert.Single(durable.Audits);
            Assert.Single(durable.Events);
            var dCalc = Assert.Single(durable.Calculations);
            Assert.Equal(dSession.CurrentCalculationId.Value, dCalc.Id);
            Assert.Equal("ActualResult", dCalc.Scope);
            Assert.Equal(5L, dCalc.SessionVersion);
            StepRecalculationTestStore.AssertDurableCalculationInputs(
                durable,
                dCalc.Id,
                frozenExpectations
            );

            // Negative control: dropping a required CorrectionId link with all other inputs intact must fail.
            var droppedLinkInputs = durable
                .CalculationMeasurementInputs.Select(
                    (input, index) => index == 0 ? input with { CorrectionId = null } : input
                )
                .ToArray();
            var droppedLinkSnapshot = durable with
            {
                CalculationMeasurementInputs = droppedLinkInputs,
            };
            Assert.ThrowsAny<Xunit.Sdk.XunitException>(() =>
                StepRecalculationTestStore.AssertDurableCalculationInputs(
                    droppedLinkSnapshot,
                    dCalc.Id,
                    frozenExpectations
                )
            );

            var otherSessionId = Guid.Parse("88888888-8888-8888-8888-888888888899");
            var wrongSessionSnapshot = durable with
            {
                MeasurementCorrections = durable
                    .MeasurementCorrections.Select(
                        (correction, index) =>
                            index == 0
                                ? correction with
                                {
                                    BrewSessionId = otherSessionId,
                                }
                                : correction
                    )
                    .ToArray(),
            };
            Assert.Throws<Xunit.Sdk.EqualException>(() =>
                StepRecalculationTestStore.AssertDurableCalculationInputs(
                    wrongSessionSnapshot,
                    dCalc.Id,
                    frozenExpectations
                )
            );
            Assert.Empty(durable.EquipmentUses);
        }
    }

    [Fact]
    public async Task Dirty_DbContext_tracker_with_AutoDetectChanges_disabled_rejects_all_entry_points_without_saving_or_clearing_tracker()
    {
        var session = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 4L,
            boilStepId: boilStepId
        );
        using var db = CreateDummyDbContext(baseNow);
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        var foreignSession = new BrewSessionRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = Guid.NewGuid(),
            PlanRevisionId = Guid.NewGuid(),
            Name = "Foreign",
            Status = "Brewing",
            CreatedAt = baseNow,
            UpdatedAt = baseNow,
            ConcurrencyVersion = 1L,
        };
        db.Attach(foreignSession);
        foreignSession.Name = "Dirty foreign change";

        var repo = CreateRealRepo(session, dbOverride: db);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.TransitionStageAsync(
                ownerId,
                new PreparedTransitionBrewSessionStage(
                    "dirty-pb-transition",
                    validHash,
                    sessionId,
                    4L,
                    "Fermenting",
                    null,
                    null,
                    baseNow,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null
                )
            )
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.RecordEquipmentTransferAsync(
                ownerId,
                new PreparedRecordBrewEquipmentTransfer(
                    "dirty-pb-transfer",
                    validHash,
                    sessionId,
                    4L,
                    "Transfer",
                    null,
                    null,
                    null,
                    null,
                    null,
                    baseNow,
                    null
                )
            )
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.RecordPackagingAsync(
                ownerId,
                new PreparedRecordBrewPackaging(
                    "dirty-pb-packaging",
                    validHash,
                    sessionId,
                    4L,
                    [new BrewPackagingEntryInput("Bottle", 20, 500m)],
                    DateOnly.FromDateTime(baseNow.UtcDateTime),
                    baseNow,
                    TransitionToPackaging: true,
                    ReleaseEquipmentUseIds: [],
                    Notes: null
                )
            )
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.CompleteSessionAsync(
                ownerId,
                new PreparedCompleteBrewSession(
                    "dirty-pb-complete",
                    validHash,
                    sessionId,
                    4L,
                    baseNow,
                    [],
                    null
                )
            )
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.CancelSessionAsync(
                ownerId,
                new PreparedCancelBrewSession(
                    "dirty-pb-cancel",
                    validHash,
                    sessionId,
                    4L,
                    ConfirmCancellation: true,
                    CancelledAt: baseNow,
                    Reason: "Test",
                    Notes: null
                )
            )
        );

        Assert.Equal(0, session.BeginCount);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Single(db.ChangeTracker.Entries());
        Assert.True(db.ChangeTracker.HasChanges());
        Assert.Equal("Dirty foreign change", foreignSession.Name);
    }

    [Fact]
    public async Task SaveWithExceptionMappingAsync_on_real_EfUnitOfWork_maps_conflicts_without_double_rollback_and_propagates_other_failures()
    {
        static PreparedTransitionBrewSessionStage MakeTransitionCmd(string key) =>
            new(
                key,
                validHash,
                sessionId,
                4L,
                "Fermenting",
                "PrimaryFermentation",
                null,
                baseNow,
                null,
                null,
                StartStepId: null,
                CompleteStepId: boilStepId,
                FillEquipmentId: null,
                FillPlanEquipmentId: null,
                FillRole: null,
                Notes: null
            );

        static PostBrewAutoRecalcTestSession CreateBoilSession()
        {
            var s = CreateStandardSession(
                status: "Brewing",
                concurrencyVersion: 4L,
                boilStepId: boilStepId
            );
            s.Steps.Add(
                CreateStep(
                    boilStepId,
                    planBoilStepId,
                    "Boil",
                    position: 0,
                    status: "Active",
                    concurrencyVersion: 2L,
                    actualStartAt: baseNow.AddHours(-1)
                )
            );
            return s;
        }

        // 1. DbUpdateConcurrencyException -> Conflict("ExpectedSessionConcurrencyVersion"), single rollback, 0 auto-recalc
        var sConc = CreateBoilSession();
        sConc.OnFlush = () => throw new DbUpdateConcurrencyException("concurrency");
        var tracker1 = new TrackingAutoRecalculator();
        var concRes = await CreateRealRepo(sConc, tracker1)
            .TransitionStageAsync(ownerId, MakeTransitionCmd("pb-flush-conc"));
        Assert.False(concRes.IsSuccess);
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "ExpectedSessionConcurrencyVersion"),
            concRes.Error
        );
        Assert.Equal(0, sConc.CommitCount);
        Assert.Equal(1, sConc.RollbackCount);
        Assert.Equal(0, tracker1.CallCount);

        // 2. Unique violation on uq_domain_operation_idempotency -> Conflict("IdempotencyKey"), single rollback, 0 auto-recalc
        var sDup = CreateBoilSession();
        sDup.OnFlush = () =>
            throw new DbUpdateException(
                "dup",
                new PostgresException(
                    "duplicate key",
                    "ERROR",
                    "ERROR",
                    PostgresErrorCodes.UniqueViolation,
                    constraintName: "uq_domain_operation_idempotency"
                )
            );
        var tracker2 = new TrackingAutoRecalculator();
        var dupRes = await CreateRealRepo(sDup, tracker2)
            .TransitionStageAsync(ownerId, MakeTransitionCmd("pb-flush-dup"));
        Assert.False(dupRes.IsSuccess);
        Assert.Equal(new CommandError(CommandFailureKind.Conflict, "IdempotencyKey"), dupRes.Error);
        Assert.Equal(0, sDup.CommitCount);
        Assert.Equal(1, sDup.RollbackCount);
        Assert.Equal(0, tracker2.CallCount);

        // 3. OperationCanceledException propagates untouched
        var sCancel = CreateBoilSession();
        sCancel.OnFlush = () => throw new OperationCanceledException("canceled");
        var tracker3 = new TrackingAutoRecalculator();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            CreateRealRepo(sCancel, tracker3)
                .TransitionStageAsync(ownerId, MakeTransitionCmd("pb-flush-cancel"))
        );
        Assert.Equal(1, sCancel.RollbackCount);
        Assert.Equal(0, tracker3.CallCount);

        // 4. Unrelated exception propagates untouched
        var sOther = CreateBoilSession();
        sOther.OnFlush = () => throw new InvalidOperationException("unexpected failure");
        var tracker4 = new TrackingAutoRecalculator();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateRealRepo(sOther, tracker4)
                .TransitionStageAsync(ownerId, MakeTransitionCmd("pb-flush-other"))
        );
        Assert.Equal(1, sOther.RollbackCount);
        Assert.Equal(0, tracker4.CallCount);

        // 5. CommitOutcomeUnknownException propagates untouched
        var sUnknown = CreateBoilSession();
        sUnknown.OnCommit = () => throw new IOException("connection dropped during commit");
        await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            CreateRealRepo(sUnknown)
                .TransitionStageAsync(ownerId, MakeTransitionCmd("pb-commit-unknown"))
        );
    }

    [Fact]
    public async Task RecordEquipmentTransfer_RecordPackaging_CompleteSession_and_CancelSession_do_not_invoke_auto_recalculator()
    {
        var tracker = new TrackingAutoRecalculator();
        var initialCalcId = Guid.NewGuid();
        var session = CreateStandardSession(
            status: "Fermenting",
            concurrencyVersion: 1L,
            boilStepId: boilStepId
        );
        session.Sessions[0].CurrentCalculationId = initialCalcId;
        session.Equipment.Add(
            new EquipmentRow
            {
                Id = equipmentId1,
                UserId = ownerId,
                Kind = "Fermenter",
                Name = "Primary #1",
                OperationalStatus = "Serviceable",
                CapacityMl = 25000m,
                CreatedAt = baseNow.AddDays(-1),
                UpdatedAt = baseNow.AddDays(-1),
                ConcurrencyVersion = 1L,
            }
        );
        session.Equipment.Add(
            new EquipmentRow
            {
                Id = equipmentId2,
                UserId = ownerId,
                Kind = "Fermenter",
                Name = "Secondary #2",
                OperationalStatus = "Serviceable",
                CapacityMl = 25000m,
                CreatedAt = baseNow.AddDays(-1),
                UpdatedAt = baseNow.AddDays(-1),
                ConcurrencyVersion = 1L,
            }
        );

        var repo = CreateRealRepo(session, tracker);

        // 1. RecordEquipmentTransferAsync
        var transfer = await repo.RecordEquipmentTransferAsync(
            ownerId,
            new PreparedRecordBrewEquipmentTransfer(
                "pb-other-xfer",
                validHash,
                sessionId,
                1L,
                "Fill",
                null,
                equipmentId1,
                null,
                "Fermenter",
                20000m,
                baseNow,
                null
            )
        );
        Assert.True(transfer.IsSuccess, $"Unexpected error: {transfer.Error}");
        Assert.Equal(0, tracker.CallCount);
        Assert.Equal(initialCalcId, session.Sessions[0].CurrentCalculationId);

        // 2. RecordPackagingAsync
        var packaging = await repo.RecordPackagingAsync(
            ownerId,
            new PreparedRecordBrewPackaging(
                "pb-other-pkg",
                validHash,
                sessionId,
                2L,
                [new BrewPackagingEntryInput("Bottle", 20, 500m)],
                DateOnly.FromDateTime(baseNow.UtcDateTime),
                baseNow,
                TransitionToPackaging: true,
                ReleaseEquipmentUseIds: [],
                Notes: null
            )
        );
        Assert.True(packaging.IsSuccess, $"Unexpected error: {packaging.Error}");
        Assert.Equal(0, tracker.CallCount);
        Assert.Equal(initialCalcId, session.Sessions[0].CurrentCalculationId);

        // 3. CompleteSessionAsync
        var complete = await repo.CompleteSessionAsync(
            ownerId,
            new PreparedCompleteBrewSession(
                "pb-other-comp",
                validHash,
                sessionId,
                3L,
                baseNow,
                [],
                null
            )
        );
        Assert.True(complete.IsSuccess, $"Unexpected error: {complete.Error}");
        Assert.Equal(0, tracker.CallCount);
        Assert.Equal(initialCalcId, session.Sessions[0].CurrentCalculationId);

        // 4. CancelSessionAsync on another active session
        var cancelSession = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 1L,
            boilStepId: boilStepId
        );
        var cancelCalcId = Guid.NewGuid();
        cancelSession.Sessions[0].CurrentCalculationId = cancelCalcId;
        var cancelConfirmCtx = new MutableCancelConfirmContext();
        var cancelRepo = CreateRealRepo(
            cancelSession,
            tracker,
            confirmationContext: cancelConfirmCtx
        );
        var cancelPreview = await cancelRepo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "pb-other-cancel-prev",
                validHash,
                sessionId,
                1L,
                ConfirmCancellation: false,
                CancelledAt: baseNow,
                Reason: "Test cancel",
                Notes: null
            )
        );
        Assert.True(cancelPreview.IsSuccess, $"Unexpected preview error: {cancelPreview.Error}");
        var cancelMeta = cancelPreview.Value!.CancellationPreview!;
        cancelConfirmCtx.Current =
            new BrewBotApp.Application.BrewSessions.BrewSessionCancellationConfirmation(
                ownerId,
                "BrewSessionCancel",
                "pb-other-cancel",
                sessionId,
                cancelMeta.PreviewHash,
                cancelMeta.IssuedAtUtc,
                cancelMeta.ExpiresAtUtc,
                baseNow,
                SourceMessageId: null,
                CallbackDigest: Enumerable.Repeat((byte)0x42, 32).ToArray()
            );
        var cancel = await cancelRepo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "pb-other-cancel",
                validHash,
                sessionId,
                1L,
                ConfirmCancellation: true,
                CancelledAt: baseNow,
                Reason: "Test cancel",
                Notes: null,
                ConfirmedPreviewHash: cancelMeta.PreviewHash
            )
        );
        Assert.True(cancel.IsSuccess, $"Unexpected error: {cancel.Error}");
        Assert.Equal(0, tracker.CallCount);
        Assert.Equal(cancelCalcId, cancelSession.Sessions[0].CurrentCalculationId);
    }

    private sealed class MutableCancelConfirmContext
        : BrewBotApp.Application.BrewSessions.IBrewSessionCancellationConfirmationContext
    {
        public BrewBotApp.Application.BrewSessions.BrewSessionCancellationConfirmation? Current { get; set; }
    }

    [Fact]
    public async Task TransitionStageAsync_complete_step_fills_missing_estimated_start_and_preserves_existing_estimate()
    {
        var tEst = baseNow.AddHours(-3);
        var tStart = baseNow.AddHours(-2);
        var tOccur = baseNow.AddMinutes(-30);

        // 1. Pending step with no ActualStartAt and no EstimatedStartAt -> fills EstimatedStartAt with effectiveOccurredAt.
        var pendingSession = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 1L,
            boilStepId: null
        );
        var pendingStep = CreateStep(
            boilStepId,
            planBoilStepId,
            "Boil",
            position: 0,
            status: "Pending",
            concurrencyVersion: 1L
        );
        pendingStep.EstimatedStartAt = null;
        pendingStep.EstimatedEndAt = null;
        pendingStep.ActualStartAt = null;
        pendingSession.Steps.Add(pendingStep);

        using (var db = CreateDummyDbContext(baseNow))
        {
            var repo = CreateRealRepo(pendingSession, new TrackingAutoRecalculator(), db);
            var res = await repo.TransitionStageAsync(
                ownerId,
                new PreparedTransitionBrewSessionStage(
                    "pb-step-est-pending",
                    validHash,
                    sessionId,
                    1L,
                    "Fermenting",
                    "PrimaryFermentation",
                    null,
                    tOccur,
                    null,
                    null,
                    StartStepId: null,
                    CompleteStepId: pendingStep.Id,
                    FillEquipmentId: null,
                    FillPlanEquipmentId: null,
                    FillRole: null,
                    Notes: null
                )
            );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            Assert.Equal(tOccur, pendingStep.ActualStartAt);
            Assert.Equal(tOccur, pendingStep.ActualEndAt);
            Assert.Equal(tOccur, pendingStep.EstimatedStartAt);
            Assert.Equal(2L, pendingStep.ConcurrencyVersion);
        }

        // 2. Active step where ActualStartAt != OccurredAt and EstimatedStartAt is null -> fills with existing ActualStartAt.
        var activeSession = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 1L,
            boilStepId: null
        );
        var activeStep = CreateStep(
            boilStepId,
            planBoilStepId,
            "Boil",
            position: 0,
            status: "Active",
            concurrencyVersion: 2L,
            actualStartAt: tStart
        );
        activeStep.EstimatedStartAt = null;
        activeStep.EstimatedEndAt = null;
        activeSession.Steps.Add(activeStep);

        using (var db = CreateDummyDbContext(baseNow))
        {
            var repo = CreateRealRepo(activeSession, new TrackingAutoRecalculator(), db);
            var res = await repo.TransitionStageAsync(
                ownerId,
                new PreparedTransitionBrewSessionStage(
                    "pb-step-est-active",
                    validHash,
                    sessionId,
                    1L,
                    "Fermenting",
                    "PrimaryFermentation",
                    null,
                    tOccur,
                    null,
                    null,
                    StartStepId: null,
                    CompleteStepId: activeStep.Id,
                    FillEquipmentId: null,
                    FillPlanEquipmentId: null,
                    FillRole: null,
                    Notes: null
                )
            );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            Assert.Equal(tStart, activeStep.ActualStartAt);
            Assert.Equal(tOccur, activeStep.ActualEndAt);
            Assert.Equal(tStart, activeStep.EstimatedStartAt);
            Assert.Equal(3L, activeStep.ConcurrencyVersion);
        }

        // 3. Active step with existing EstimatedStartAt -> preserves existing estimate.
        var existingSession = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 1L,
            boilStepId: null
        );
        var existingStep = CreateStep(
            boilStepId,
            planBoilStepId,
            "Boil",
            position: 0,
            status: "Active",
            concurrencyVersion: 2L,
            actualStartAt: tStart
        );
        existingStep.EstimatedStartAt = tEst;
        existingStep.EstimatedEndAt = tEst.AddHours(1);
        existingSession.Steps.Add(existingStep);

        using (var db = CreateDummyDbContext(baseNow))
        {
            var repo = CreateRealRepo(existingSession, new TrackingAutoRecalculator(), db);
            var res = await repo.TransitionStageAsync(
                ownerId,
                new PreparedTransitionBrewSessionStage(
                    "pb-step-est-keep",
                    validHash,
                    sessionId,
                    1L,
                    "Fermenting",
                    "PrimaryFermentation",
                    null,
                    tOccur,
                    null,
                    null,
                    StartStepId: null,
                    CompleteStepId: existingStep.Id,
                    FillEquipmentId: null,
                    FillPlanEquipmentId: null,
                    FillRole: null,
                    Notes: null
                )
            );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            Assert.Equal(tStart, existingStep.ActualStartAt);
            Assert.Equal(tOccur, existingStep.ActualEndAt);
            Assert.Equal(tEst, existingStep.EstimatedStartAt);
            Assert.Equal(tEst.AddHours(1), existingStep.EstimatedEndAt);
            Assert.Equal(3L, existingStep.ConcurrencyVersion);
        }
    }

    [Fact]
    public async Task TransitionStageAsync_rejects_changing_dependent_at_max_version_without_mutating_rows()
    {
        var tStart = baseNow.AddHours(-2);
        var tOccur = baseNow.AddMinutes(-20);
        var oldUpdated = baseNow.AddHours(-1);
        var oldDepStart = baseNow.AddHours(-3);
        var oldDepEnd = oldDepStart.AddSeconds(900);

        var session = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 3L,
            boilStepId: null
        );
        var step0 = CreateStep(
            boilStepId,
            planBoilStepId,
            "Boil",
            position: 0,
            status: "Active",
            concurrencyVersion: 2L,
            actualStartAt: tStart
        );
        step0.EstimatedStartAt = null;
        step0.EstimatedEndAt = null;
        step0.UpdatedAt = oldUpdated;
        var step1 = CreateStep(
            nonBoilStepId,
            planNonBoilStepId,
            "Whirlpool",
            position: 1,
            status: "Pending",
            concurrencyVersion: long.MaxValue
        );
        step1.EstimatedStartAt = oldDepStart;
        step1.EstimatedEndAt = oldDepEnd;
        step1.UpdatedAt = oldUpdated;
        session.Steps.AddRange([step0, step1]);

        var origSessionStatus = session.Sessions[0].Status;
        var origSessionUpdated = session.Sessions[0].UpdatedAt;
        var origSessionVersion = session.Sessions[0].ConcurrencyVersion;
        var recalc = new TrackingAutoRecalculator();

        using var db = CreateDummyDbContext(baseNow);
        db.Attach(session.Sessions[0]);
        db.AttachRange(step0, step1);
        var repo = CreateRealRepo(session, recalc, db);

        var res = await repo.TransitionStageAsync(
            ownerId,
            new PreparedTransitionBrewSessionStage(
                "pb-step-dep-max",
                validHash,
                sessionId,
                3L,
                "Fermenting",
                "PrimaryFermentation",
                null,
                tOccur,
                null,
                null,
                StartStepId: null,
                CompleteStepId: step0.Id,
                FillEquipmentId: null,
                FillPlanEquipmentId: null,
                FillRole: null,
                Notes: null
            )
        );

        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, res.Error!.Kind);
        Assert.Equal("ExpectedSessionConcurrencyVersion", res.Error.Field);
        Assert.False(db.ChangeTracker.HasChanges());

        Assert.Equal(origSessionStatus, session.Sessions[0].Status);
        Assert.Equal(origSessionUpdated, session.Sessions[0].UpdatedAt);
        Assert.Equal(origSessionVersion, session.Sessions[0].ConcurrencyVersion);

        Assert.Equal("Active", step0.Status);
        Assert.Equal(tStart, step0.ActualStartAt);
        Assert.Null(step0.ActualEndAt);
        Assert.Null(step0.EstimatedStartAt);
        Assert.Null(step0.EstimatedEndAt);
        Assert.Null(step0.ConfirmedAt);
        Assert.Equal(oldUpdated, step0.UpdatedAt);
        Assert.Equal(2L, step0.ConcurrencyVersion);

        Assert.Equal("Pending", step1.Status);
        Assert.Null(step1.ActualStartAt);
        Assert.Null(step1.ActualEndAt);
        Assert.Equal(oldDepStart, step1.EstimatedStartAt);
        Assert.Equal(oldDepEnd, step1.EstimatedEndAt);
        Assert.Null(step1.ConfirmedAt);
        Assert.Equal(oldUpdated, step1.UpdatedAt);
        Assert.Equal(long.MaxValue, step1.ConcurrencyVersion);

        Assert.Empty(session.Operations);
        Assert.Empty(session.Audits);
        Assert.Empty(session.Events);
        Assert.Empty(session.Calculations);
        Assert.Empty(session.EquipmentUses);
        Assert.Equal(0, recalc.CallCount);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
    }

    [Fact]
    public async Task TransitionStageAsync_rejects_newly_inverted_estimated_interval_but_allows_equality()
    {
        var tStart = baseNow.AddHours(-2);
        var tOccur = baseNow.AddMinutes(-20);
        var invalidSession = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 4L,
            boilStepId: null
        );
        var invalidStep = CreateStep(
            boilStepId,
            planBoilStepId,
            "Boil",
            position: 0,
            status: "Active",
            concurrencyVersion: 2L,
            actualStartAt: tStart
        );
        invalidStep.EstimatedStartAt = null;
        invalidStep.EstimatedEndAt = tStart.AddMinutes(-10);
        invalidStep.UpdatedAt = baseNow.AddHours(-1);
        invalidSession.Steps.Add(invalidStep);

        using (var db = CreateDummyDbContext(baseNow))
        {
            db.Attach(invalidSession.Sessions[0]);
            db.Attach(invalidStep);
            var repo = CreateRealRepo(invalidSession, new TrackingAutoRecalculator(), db);
            var rejected = await repo.TransitionStageAsync(
                ownerId,
                new PreparedTransitionBrewSessionStage(
                    "pb-step-new-inverted-estimate",
                    validHash,
                    sessionId,
                    4L,
                    "Fermenting",
                    "PrimaryFermentation",
                    null,
                    tOccur,
                    null,
                    null,
                    StartStepId: null,
                    CompleteStepId: invalidStep.Id,
                    FillEquipmentId: null,
                    FillPlanEquipmentId: null,
                    FillRole: null,
                    Notes: null
                )
            );

            Assert.Equal(CommandFailureKind.InvalidData, rejected.Error?.Kind);
            Assert.Equal("EstimatedEndAt", rejected.Error?.Field);
            Assert.False(db.ChangeTracker.HasChanges());
            Assert.Equal(0, invalidSession.FlushCount);
            Assert.Equal(0, invalidSession.CommitCount);
            Assert.Equal(1, invalidSession.RollbackCount);
            Assert.Equal(4L, invalidSession.Sessions[0].ConcurrencyVersion);
            Assert.Equal("Active", invalidStep.Status);
            Assert.Equal(tStart, invalidStep.ActualStartAt);
            Assert.Null(invalidStep.ActualEndAt);
            Assert.Null(invalidStep.EstimatedStartAt);
            Assert.Equal(tStart.AddMinutes(-10), invalidStep.EstimatedEndAt);
            Assert.Equal(2L, invalidStep.ConcurrencyVersion);
            Assert.Empty(invalidSession.Operations);
            Assert.Empty(invalidSession.Audits);
            Assert.Empty(invalidSession.Events);
        }

        var equalSession = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 4L,
            boilStepId: null
        );
        var equalStep = CreateStep(
            boilStepId,
            planBoilStepId,
            "Boil",
            position: 0,
            status: "Active",
            concurrencyVersion: 2L,
            actualStartAt: tStart
        );
        equalStep.EstimatedStartAt = null;
        equalStep.EstimatedEndAt = tStart;
        equalSession.Steps.Add(equalStep);
        using var equalDb = CreateDummyDbContext(baseNow);
        equalDb.Attach(equalSession.Sessions[0]);
        equalDb.Attach(equalStep);
        var equalRepo = CreateRealRepo(equalSession, new TrackingAutoRecalculator(), equalDb);
        var accepted = await equalRepo.TransitionStageAsync(
            ownerId,
            new PreparedTransitionBrewSessionStage(
                "pb-step-equal-estimate",
                validHash,
                sessionId,
                4L,
                "Fermenting",
                "PrimaryFermentation",
                null,
                tOccur,
                null,
                null,
                StartStepId: null,
                CompleteStepId: equalStep.Id,
                FillEquipmentId: null,
                FillPlanEquipmentId: null,
                FillRole: null,
                Notes: null
            )
        );
        Assert.True(accepted.IsSuccess, $"Equality should remain valid: {accepted.Error}");
        Assert.Equal(tStart, equalStep.EstimatedStartAt);
        Assert.Equal(tStart, equalStep.EstimatedEndAt);
    }

    [Fact]
    public async Task TransitionStageAsync_allows_unchanged_max_dependent_and_replays_combined_complete_and_start_cascade()
    {
        var tStart = baseNow.AddHours(-2);
        var tOccur = baseNow.AddMinutes(-20);
        var oldUpdated = baseNow.AddHours(-1);

        // 1. Unchanged dependent at long.MaxValue succeeds without touching it.
        var unchangedSession = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 3L,
            boilStepId: null
        );
        var activeStep = CreateStep(
            boilStepId,
            planBoilStepId,
            "Boil",
            position: 0,
            status: "Active",
            concurrencyVersion: 2L,
            actualStartAt: tStart
        );
        activeStep.EstimatedStartAt = null;
        activeStep.EstimatedEndAt = null;
        var unchangedMaxDep = CreateStep(
            nonBoilStepId,
            planNonBoilStepId,
            "Whirlpool",
            position: 1,
            status: "Pending",
            concurrencyVersion: long.MaxValue
        );
        unchangedMaxDep.EstimatedStartAt = tOccur;
        unchangedMaxDep.EstimatedEndAt = tOccur.AddSeconds(900);
        unchangedMaxDep.UpdatedAt = oldUpdated;
        unchangedSession.Steps.AddRange([activeStep, unchangedMaxDep]);

        using (var db = CreateDummyDbContext(baseNow))
        {
            db.Attach(unchangedSession.Sessions[0]);
            db.AttachRange(activeStep, unchangedMaxDep);
            var repo = CreateRealRepo(unchangedSession, new TrackingAutoRecalculator(), db);
            var res = await repo.TransitionStageAsync(
                ownerId,
                new PreparedTransitionBrewSessionStage(
                    "pb-step-dep-unchanged-max",
                    validHash,
                    sessionId,
                    3L,
                    "Fermenting",
                    "PrimaryFermentation",
                    null,
                    tOccur,
                    null,
                    null,
                    StartStepId: null,
                    CompleteStepId: activeStep.Id,
                    FillEquipmentId: null,
                    FillPlanEquipmentId: null,
                    FillRole: null,
                    Notes: null
                )
            );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            Assert.Equal(3L, activeStep.ConcurrencyVersion);
            Assert.Equal(tStart, activeStep.EstimatedStartAt);
            Assert.Equal(long.MaxValue, unchangedMaxDep.ConcurrencyVersion);
            Assert.Equal(oldUpdated, unchangedMaxDep.UpdatedAt);
        }

        // 2. Combined complete + start + cascading dependent succeeds and replays cleanly.
        var planChillStepId = Guid.Parse("20000000-0000-0000-0000-000000000003");
        var chillStepId = Guid.Parse("10000000-0000-0000-0000-000000000003");
        var combinedSession = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 1L,
            boilStepId: null
        );
        combinedSession.PlanSteps.Add(
            new BrewPlanStepRow
            {
                Id = planChillStepId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                Kind = "Timed",
                Name = "Chill",
                Position = 2,
                DurationSeconds = 1200,
            }
        );
        var step0 = CreateStep(
            boilStepId,
            planBoilStepId,
            "Boil",
            position: 0,
            status: "Pending",
            concurrencyVersion: 1L
        );
        step0.EstimatedStartAt = null;
        step0.EstimatedEndAt = tOccur.AddSeconds(900);
        var step1 = CreateStep(
            nonBoilStepId,
            planNonBoilStepId,
            "Whirlpool",
            position: 1,
            status: "Pending",
            concurrencyVersion: 1L
        );
        step1.EstimatedStartAt = null;
        step1.EstimatedEndAt = null;
        var step2 = CreateStep(
            chillStepId,
            planChillStepId,
            "Chill",
            position: 2,
            status: "Pending",
            concurrencyVersion: 1L
        );
        step2.EstimatedStartAt = null;
        step2.EstimatedEndAt = null;
        combinedSession.Steps.AddRange([step0, step1, step2]);

        var combinedCmd = new PreparedTransitionBrewSessionStage(
            "pb-step-combined-cascade",
            validHash,
            sessionId,
            1L,
            "Fermenting",
            "PrimaryFermentation",
            null,
            tOccur,
            null,
            null,
            StartStepId: step1.Id,
            CompleteStepId: step0.Id,
            FillEquipmentId: null,
            FillPlanEquipmentId: null,
            FillRole: null,
            Notes: null
        );

        using (var db = CreateDummyDbContext(baseNow))
        {
            db.Attach(combinedSession.Sessions[0]);
            db.AttachRange(step0, step1, step2);
            var repo = CreateRealRepo(combinedSession, new TrackingAutoRecalculator(), db);
            var flushesBeforeFirst = combinedSession.FlushCount;
            var commitsBeforeFirst = combinedSession.CommitCount;
            var rollbacksBeforeFirst = combinedSession.RollbackCount;

            var first = await repo.TransitionStageAsync(ownerId, combinedCmd);
            Assert.True(first.IsSuccess, $"Unexpected error: {first.Error}");
            Assert.False(first.Value!.WasReplayed);
            Assert.Equal(step0.Id, first.Value.CompletedStep!.StepId);
            Assert.Equal("Completed", first.Value.CompletedStep.Status);
            Assert.Equal(tOccur, first.Value.CompletedStep.EstimatedStartAt);
            Assert.Equal(tOccur.AddSeconds(900), first.Value.CompletedStep.EstimatedEndAt);
            Assert.Equal(step1.Id, first.Value.StartedStep!.StepId);
            Assert.Equal("Active", first.Value.StartedStep.Status);
            Assert.Equal(tOccur, first.Value.StartedStep.EstimatedStartAt);
            Assert.Equal(tOccur.AddSeconds(900), first.Value.StartedStep.EstimatedEndAt);
            Assert.True(combinedSession.FlushCount > flushesBeforeFirst);
            Assert.Equal(commitsBeforeFirst + 1, combinedSession.CommitCount);
            Assert.Equal(rollbacksBeforeFirst, combinedSession.RollbackCount);

            Assert.Equal("Completed", step0.Status);
            Assert.Equal(tOccur, step0.ActualStartAt);
            Assert.Equal(tOccur, step0.ActualEndAt);
            Assert.Equal(tOccur, step0.EstimatedStartAt);
            Assert.Equal(tOccur.AddSeconds(900), step0.EstimatedEndAt);
            Assert.Equal(2L, step0.ConcurrencyVersion);

            Assert.Equal("Active", step1.Status);
            Assert.Equal(tOccur, step1.ActualStartAt);
            Assert.Equal(tOccur, step1.EstimatedStartAt);
            Assert.Equal(tOccur.AddSeconds(900), step1.EstimatedEndAt);
            Assert.Equal(2L, step1.ConcurrencyVersion);

            Assert.Equal("Pending", step2.Status);
            Assert.Equal(tOccur.AddSeconds(900), step2.EstimatedStartAt);
            Assert.Equal(tOccur.AddSeconds(2100), step2.EstimatedEndAt);
            Assert.Equal(2L, step2.ConcurrencyVersion);

            var opCount = combinedSession.Operations.Count;
            var auditCount = combinedSession.Audits.Count;
            var eventCount = combinedSession.Events.Count;
            var sessionVersion = combinedSession.Sessions[0].ConcurrencyVersion;
            var stepVersions = combinedSession.Steps.ToDictionary(
                s => s.Id,
                s => s.ConcurrencyVersion
            );
            var flushCount = combinedSession.FlushCount;
            var commitCount = combinedSession.CommitCount;
            var rollbackCount = combinedSession.RollbackCount;

            using var replayDb = CreateDummyDbContext(baseNow);
            var replayRepo = CreateRealRepo(
                combinedSession,
                new TrackingAutoRecalculator(),
                replayDb
            );
            var replay = await replayRepo.TransitionStageAsync(ownerId, combinedCmd);
            Assert.True(replay.IsSuccess, $"Unexpected error: {replay.Error}");
            Assert.True(replay.Value!.WasReplayed);
            Assert.Equal(first.Value.OperationId, replay.Value.OperationId);
            Assert.Equal(
                first.Value.SessionConcurrencyVersion,
                replay.Value.SessionConcurrencyVersion
            );
            Assert.Equal(step0.Id, replay.Value.CompletedStep!.StepId);
            Assert.Equal("Completed", replay.Value.CompletedStep.Status);
            Assert.Equal(tOccur, replay.Value.CompletedStep.EstimatedStartAt);
            Assert.Equal(tOccur.AddSeconds(900), replay.Value.CompletedStep.EstimatedEndAt);
            Assert.Equal(step1.Id, replay.Value.StartedStep!.StepId);
            Assert.Equal("Active", replay.Value.StartedStep.Status);
            Assert.Equal(tOccur, replay.Value.StartedStep.EstimatedStartAt);
            Assert.Equal(tOccur.AddSeconds(900), replay.Value.StartedStep.EstimatedEndAt);
            Assert.Equal(opCount, combinedSession.Operations.Count);
            Assert.Equal(auditCount, combinedSession.Audits.Count);
            Assert.Equal(eventCount, combinedSession.Events.Count);
            Assert.Equal(sessionVersion, combinedSession.Sessions[0].ConcurrencyVersion);
            Assert.Equal(
                stepVersions,
                combinedSession.Steps.ToDictionary(s => s.Id, s => s.ConcurrencyVersion)
            );
            Assert.Equal(flushCount, combinedSession.FlushCount);
            Assert.Equal(commitCount, combinedSession.CommitCount);
            Assert.Equal(rollbackCount + 1, combinedSession.RollbackCount);
        }
    }

    private static PostBrewAutoRecalcTestSession CreateStandardSession(
        string status,
        long concurrencyVersion,
        Guid? boilStepId,
        DateTimeOffset? hopOccurredAt = null
    )
    {
        var session = new PostBrewAutoRecalcTestSession();
        session.Plans.Add(
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                SourceRecipeVersionId = Guid.NewGuid(),
                SourceRecipeName = "PostBrew Recalc Recipe",
                SchedulePrecision = "Date",
                CurrentRevisionId = planRevisionId,
                FrozenRevisionId = planRevisionId,
                Name = "PostBrew Recalc Plan",
                Status = "Started",
                CreatedAt = baseNow.AddDays(-5),
                UpdatedAt = baseNow.AddDays(-5),
                ConcurrencyVersion = 2L,
            }
        );
        session.PlanRevisions.Add(
            new BrewPlanRevisionRow
            {
                Id = planRevisionId,
                UserId = ownerId,
                BrewPlanId = planId,
                SourceRecipeVersionId = Guid.NewGuid(),
                RevisionNumber = 1,
                NameSnapshot = "PostBrew Recalc Plan",
                TargetVolumeMl = 20_000m,
                CreatedAt = baseNow.AddDays(-5),
            }
        );
        session.PlanSteps.AddRange([
            new BrewPlanStepRow
            {
                Id = planBoilStepId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                Kind = "Timed",
                Name = "Boil",
                Position = 0,
                DurationSeconds = 3600,
            },
            new BrewPlanStepRow
            {
                Id = planNonBoilStepId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                Kind = "Timed",
                Name = "Whirlpool",
                Position = 1,
                DurationSeconds = 900,
            },
        ]);
        session.Sessions.Add(
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                Name = "PostBrew Recalc Session",
                Status = status,
                StartedAt = baseNow.AddHours(-4),
                BoilStepId = boilStepId,
                CreatedAt = baseNow.AddHours(-4),
                UpdatedAt = baseNow.AddHours(-1),
                ConcurrencyVersion = concurrencyVersion,
            }
        );

        SeedSelectedDensity(session, "OG", "PostBoil", "BeforeAlcohol", 1.050m);
        SeedSelectedDensity(session, "FG", "Fermentation", "AlcoholPresent", 1.010m);
        SeedSelectedDensity(session, "PreBoilGravity", "PreBoil", "BeforeAlcohol", 1.050m);
        SeedSelectedPostBoilVolume(session, 20m);

        var usageId = Guid.NewGuid();
        var usageRevId = Guid.NewGuid();
        session.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = usageId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                CurrentRevisionId = usageRevId,
                CreatedAt = baseNow.AddHours(-3),
                UpdatedAt = baseNow.AddHours(-3),
                ConcurrencyVersion = 1L,
            }
        );
        session.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = usageRevId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                UsageId = usageId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                IsVoid = false,
                IngredientKind = "Hop",
                OriginalName = "Cascade",
                Amount = 30m,
                Unit = "g",
                Form = "WholeLeaf",
                AlphaAcidPercent = 12m,
                OccurredAt = hopOccurredAt ?? baseNow.AddHours(-1),
                CreatedAt = baseNow.AddHours(-3),
            }
        );

        return session;
    }

    private static BrewSessionStepRow CreateStep(
        Guid stepId,
        Guid planStepId,
        string name,
        int position,
        string status,
        long concurrencyVersion,
        DateTimeOffset? actualStartAt = null
    ) =>
        new()
        {
            Id = stepId,
            UserId = ownerId,
            BrewSessionId = sessionId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanStepId = planStepId,
            Kind = "Timed",
            NameSnapshot = name,
            Position = position,
            Status = status,
            EstimatedStartAt = baseNow.AddHours(-2),
            EstimatedEndAt = baseNow.AddHours(-1),
            ActualStartAt = actualStartAt,
            CreatedAt = baseNow.AddHours(-3),
            UpdatedAt = baseNow.AddHours(-1),
            ConcurrencyVersion = concurrencyVersion,
        };

    private static BrewCalculationRow MakeForecastCalc(Guid id, long sessionVersion) =>
        new()
        {
            Id = id,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            BrewSessionId = sessionId,
            Scope = "ActualForecast",
            PlanVersion = 2L,
            SessionVersion = sessionVersion,
            EngineVersion = "1.0.0",
            EfficiencySource = "Unknown",
            MissingInputCodes = [],
            CreatedAt = baseNow.AddMinutes(-30),
        };

    private static void SeedSelectedDensity(
        PostBrewAutoRecalcTestSession session,
        string role,
        string stage,
        string context,
        decimal sg
    )
    {
        var mId = Guid.NewGuid();
        var rId = Guid.NewGuid();
        session.Measurements.Add(
            new BrewMeasurementRow
            {
                Id = mId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Kind = "Density",
                CurrentRevisionId = rId,
                CreatedAt = baseNow.AddHours(-2),
                UpdatedAt = baseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
        session.MeasurementRevisions.Add(
            new MeasurementRevisionRow
            {
                Id = rId,
                UserId = ownerId,
                MeasurementId = mId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                RawValue = sg,
                RawUnit = "SG",
                Stage = stage,
                Method = "Hydrometer",
                TemperatureC = 20m,
                CalibrationTemperatureC = 20m,
                ObservedOn = DateOnly.FromDateTime(baseNow.UtcDateTime),
                ObservedTimeZone = "UTC",
                TimePrecision = "Date",
                FermentationContext = context,
                IsVoid = false,
                CreatedAt = baseNow.AddHours(-2),
            }
        );
        session.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = role,
                MeasurementId = mId,
                OperationId = Guid.NewGuid(),
                CreatedAt = baseNow.AddHours(-2),
                UpdatedAt = baseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
    }

    private static void SeedSelectedPostBoilVolume(
        PostBrewAutoRecalcTestSession session,
        decimal liters
    )
    {
        var mId = Guid.NewGuid();
        var rId = Guid.NewGuid();
        session.Measurements.Add(
            new BrewMeasurementRow
            {
                Id = mId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Kind = "Volume",
                CurrentRevisionId = rId,
                CreatedAt = baseNow.AddHours(-2),
                UpdatedAt = baseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
        session.MeasurementRevisions.Add(
            new MeasurementRevisionRow
            {
                Id = rId,
                UserId = ownerId,
                MeasurementId = mId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                RawValue = liters,
                RawUnit = "L",
                Stage = "PostBoil",
                Method = "Volumetric",
                ObservedOn = DateOnly.FromDateTime(baseNow.UtcDateTime),
                ObservedTimeZone = "UTC",
                TimePrecision = "Date",
                FermentationContext = "Unknown",
                IsVoid = false,
                CreatedAt = baseNow.AddHours(-2),
            }
        );
        session.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "PostBoilVolume",
                MeasurementId = mId,
                OperationId = Guid.NewGuid(),
                CreatedAt = baseNow.AddHours(-2),
                UpdatedAt = baseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
    }

    private static BrewSessionPostBrewWriteRepository CreateRealRepo(
        PostBrewAutoRecalcTestSession session,
        IBrewActualResultAutoRecalculator? recalcOverride = null,
        BrewBotDbContext? dbOverride = null,
        BrewBotApp.Application.BrewSessions.IBrewSessionCancellationConfirmationContext? confirmationContext =
            null
    )
    {
        var clock = new FixedTimeProvider(baseNow);
        var uow = new EfUnitOfWork(session, clock);
        var db = dbOverride ?? BrewSessionBoilStepTestData.CreateDummyDbContext(baseNow);
        session.TrackedContext = db;
        var writer = new BrewActualResultWriter(
            uow,
            new BrewActualResultCalculator(
                new BrewMeasurementCorrectionService(
                    new MeasurementCorrectionCalculator(),
                    new UnitConversionCalculator()
                ),
                new MeasurementCorrectionCalculator(),
                new BrewRecipeAndBatchCalculator()
            )
        );
        var recalc = recalcOverride ?? new BrewActualResultAutoRecalculator(uow, db, writer);
        return new BrewSessionPostBrewWriteRepository(uow, db, recalc, clock, confirmationContext);
    }

    private static BrewBotDbContext CreateDummyDbContext(DateTimeOffset now) =>
        BrewSessionBoilStepTestData.CreateDummyDbContext(now);

    private sealed class PostBrewAutoRecalcTestSession : IUnitOfWorkSession
    {
        private readonly Dictionary<Guid, string> capturedAuditJson = [];

        public List<DomainOperationRow> Operations { get; } = [];
        public List<DomainAuditRow> Audits { get; } = [];
        public List<BrewSessionRow> Sessions { get; } = [];
        public List<BrewSessionStepRow> Steps { get; } = [];
        public List<BrewPlanRow> Plans { get; } = [];
        public List<BrewPlanRevisionRow> PlanRevisions { get; } = [];
        public List<BrewPlanStepRow> PlanSteps { get; } = [];
        public List<EquipmentRow> Equipment { get; } = [];
        public List<BrewPlanEquipmentRow> PlanEquipment { get; } = [];
        public List<BrewEquipmentUseRow> EquipmentUses { get; } = [];
        public List<PackagingEntryRow> PackagingEntries { get; } = [];
        public List<InventoryReservationRow> Reservations { get; } = [];
        public List<ReservationEventRow> ReservationEvents { get; } = [];
        public List<UserSettingsRow> UserSettings { get; } = [];
        public List<BrewMeasurementSelectionRow> Selections { get; } = [];
        public List<BrewMeasurementRow> Measurements { get; } = [];
        public List<MeasurementRevisionRow> MeasurementRevisions { get; } = [];
        public List<MeasurementCorrectionRow> MeasurementCorrections { get; } = [];
        public List<BrewIngredientUsageRow> Usages { get; } = [];
        public List<BrewUsageRevisionRow> UsageRevisions { get; } = [];
        public List<BrewEventRow> Events { get; } = [];
        public List<BrewCalculationRow> Calculations { get; } = [];
        public List<CalculationMeasurementInputRow> CalculationMeasurementInputs { get; } = [];
        public List<CalculationUsageInputRow> CalculationUsageInputs { get; } = [];
        public List<ConversationMessageRow> Messages { get; } = [];

        public bool HasQueryFault => false;
        public BrewBotDbContext? TrackedContext { get; set; }
        public bool HasPendingChanges => this.TrackedContext?.ChangeTracker.HasChanges() == true;
        public int BeginCount { get; private set; }
        public int FlushCount { get; private set; }
        public int CommitCount { get; private set; }
        public int RollbackCount { get; private set; }
        public StepRecalculationTestStore Store { get; } = new();

        public StepRecalcSnapshot CaptureSnapshot() =>
            StepRecalculationTestStore.Capture(
                this.Sessions,
                this.Steps,
                this.Operations,
                this.Audits,
                this.Events,
                this.Calculations,
                this.CalculationMeasurementInputs,
                this.CalculationUsageInputs,
                this.EquipmentUses,
                this.MeasurementCorrections
            );

        public StepRecalcSnapshot ReadDurableSnapshot() =>
            this.Store.ReadDurable(this.CaptureSnapshot);

        public Action? OnFlush { get; set; }
        public Action? OnCommit { get; set; }

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (typeof(T) == typeof(DomainOperationRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<DomainOperationRow>(this.Operations);
            }

            if (typeof(T) == typeof(DomainAuditRow))
            {
                foreach (var audit in this.Audits)
                {
                    if (this.capturedAuditJson.TryGetValue(audit.Id, out var json))
                    {
                        audit.Details = JsonDocument.Parse(json);
                    }
                }

                return (IQueryable<T>)new TestAsyncEnumerable<DomainAuditRow>(this.Audits);
            }

            if (typeof(T) == typeof(BrewSessionRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewSessionRow>(this.Sessions);
            }

            if (typeof(T) == typeof(BrewSessionStepRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewSessionStepRow>(this.Steps);
            }

            if (typeof(T) == typeof(BrewPlanRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewPlanRow>(this.Plans);
            }

            if (typeof(T) == typeof(BrewPlanRevisionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewPlanRevisionRow>(this.PlanRevisions);
            }

            if (typeof(T) == typeof(BrewPlanStepRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewPlanStepRow>(this.PlanSteps);
            }

            if (typeof(T) == typeof(EquipmentRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<EquipmentRow>(this.Equipment);
            }

            if (typeof(T) == typeof(BrewPlanEquipmentRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewPlanEquipmentRow>(this.PlanEquipment);
            }

            if (typeof(T) == typeof(BrewEquipmentUseRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewEquipmentUseRow>(this.EquipmentUses);
            }

            if (typeof(T) == typeof(PackagingEntryRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<PackagingEntryRow>(this.PackagingEntries);
            }

            if (typeof(T) == typeof(InventoryReservationRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<InventoryReservationRow>(this.Reservations);
            }

            if (typeof(T) == typeof(ReservationEventRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<ReservationEventRow>(this.ReservationEvents);
            }

            if (typeof(T) == typeof(UserSettingsRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<UserSettingsRow>(this.UserSettings);
            }

            if (typeof(T) == typeof(BrewMeasurementSelectionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewMeasurementSelectionRow>(this.Selections);
            }

            if (typeof(T) == typeof(BrewMeasurementRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewMeasurementRow>(this.Measurements);
            }

            if (typeof(T) == typeof(MeasurementRevisionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<MeasurementRevisionRow>(this.MeasurementRevisions);
            }

            if (typeof(T) == typeof(MeasurementCorrectionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<MeasurementCorrectionRow>(this.MeasurementCorrections);
            }

            if (typeof(T) == typeof(BrewIngredientUsageRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewIngredientUsageRow>(this.Usages);
            }

            if (typeof(T) == typeof(BrewUsageRevisionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewUsageRevisionRow>(this.UsageRevisions);
            }

            if (typeof(T) == typeof(BrewEventRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewEventRow>(this.Events);
            }

            if (typeof(T) == typeof(BrewCalculationRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewCalculationRow>(this.Calculations);
            }

            if (typeof(T) == typeof(CalculationMeasurementInputRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<CalculationMeasurementInputRow>(
                        this.CalculationMeasurementInputs
                    );
            }

            if (typeof(T) == typeof(CalculationUsageInputRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<CalculationUsageInputRow>(this.CalculationUsageInputs);
            }

            if (typeof(T) == typeof(ConversationMessageRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<ConversationMessageRow>(this.Messages);
            }

            throw new NotSupportedException($"Unexpected table {typeof(T).Name}");
        }

        public void Add<T>(T entity)
            where T : class
        {
            switch (entity)
            {
                case DomainOperationRow op:
                    this.Operations.Add(op);
                    break;
                case DomainAuditRow audit:
                    this.Audits.Add(audit);
                    break;
                case BrewEquipmentUseRow use:
                    this.EquipmentUses.Add(use);
                    break;
                case PackagingEntryRow pkg:
                    this.PackagingEntries.Add(pkg);
                    break;
                case ReservationEventRow re:
                    this.ReservationEvents.Add(re);
                    break;
                case BrewEventRow ev:
                    this.Events.Add(ev);
                    break;
                case MeasurementCorrectionRow corr:
                    this.MeasurementCorrections.Add(corr);
                    break;
                case BrewCalculationRow calc:
                    this.Calculations.Add(calc);
                    break;
                case CalculationMeasurementInputRow mi:
                    this.CalculationMeasurementInputs.Add(mi);
                    break;
                case CalculationUsageInputRow ui:
                    this.CalculationUsageInputs.Add(ui);
                    break;
                default:
                    throw new NotSupportedException($"Unexpected Add {typeof(T).Name}");
            }
        }

        public void AddRange<T>(IReadOnlyCollection<T> entities)
            where T : class
        {
            foreach (var entity in entities)
            {
                this.Add(entity);
            }
        }

        public void Remove<T>(T entity)
            where T : class => throw new NotSupportedException();

        public void RemoveRange<T>(IReadOnlyCollection<T> entities)
            where T : class => throw new NotSupportedException();

        public Task BeginAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.BeginCount++;
            this.Store.Begin(this.CaptureSnapshot);
            return Task.CompletedTask;
        }

        public Task FlushAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.FlushCount++;
            this.OnFlush?.Invoke();
            foreach (var audit in this.Audits)
            {
                if (!this.capturedAuditJson.ContainsKey(audit.Id) && audit.Details is not null)
                {
                    this.capturedAuditJson[audit.Id] = JsonSerializer.Serialize(
                        audit.Details.RootElement
                    );
                }
            }

            this.Store.Flush(this.CaptureSnapshot);
            return Task.CompletedTask;
        }

        public Task CommitAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.OnCommit?.Invoke();
            this.CommitCount++;
            this.Store.Commit();
            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken cancellationToken)
        {
            this.RollbackCount++;
            this.Store.Rollback();
            return Task.CompletedTask;
        }

        public Task DisposeTransactionAsync(CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class TrackingAutoRecalculator : IBrewActualResultAutoRecalculator
    {
        public int CallCount { get; private set; }

        public Task<
            CommandResult<BrewActualResultAutoRecalculationResult>
        > ApplyAfterDomainFlushAsync(
            BrewSessionRow session,
            BrewActualResultWriteContext context,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            return Task.FromResult(
                CommandResult<BrewActualResultAutoRecalculationResult>.Success(
                    new BrewActualResultAutoRecalculationResult(null)
                )
            );
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class NoOpDbInterceptor : DbCommandInterceptor
    {
        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result
        ) => InterceptionResult<int>.SuppressWithResult(0);

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));

        public override InterceptionResult<object> ScalarExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result
        ) => InterceptionResult<object>.SuppressWithResult(0);

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromResult(InterceptionResult<object>.SuppressWithResult(0));

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result
        ) => InterceptionResult<DbDataReader>.SuppressWithResult(new EmptyReader());

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        ) =>
            ValueTask.FromResult(
                InterceptionResult<DbDataReader>.SuppressWithResult(new EmptyReader())
            );
    }

    private sealed class EmptyReader : DbDataReader
    {
        public override int FieldCount => 0;
        public override int RecordsAffected => 0;
        public override bool HasRows => false;
        public override bool IsClosed => false;
        public override int Depth => 0;
        public override object this[int ordinal] => throw new NotSupportedException();
        public override object this[string name] => throw new NotSupportedException();

        public override bool GetBoolean(int ordinal) => throw new NotSupportedException();

        public override byte GetByte(int ordinal) => throw new NotSupportedException();

        public override long GetBytes(
            int ordinal,
            long dataOffset,
            byte[]? buffer,
            int bufferOffset,
            int length
        ) => 0;

        public override char GetChar(int ordinal) => throw new NotSupportedException();

        public override long GetChars(
            int ordinal,
            long dataOffset,
            char[]? buffer,
            int bufferOffset,
            int length
        ) => 0;

        public override string GetDataTypeName(int ordinal) => string.Empty;

        public override DateTime GetDateTime(int ordinal) => throw new NotSupportedException();

        public override decimal GetDecimal(int ordinal) => throw new NotSupportedException();

        public override double GetDouble(int ordinal) => throw new NotSupportedException();

        public override System.Collections.IEnumerator GetEnumerator() =>
            Array.Empty<object>().GetEnumerator();

        [return: DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicFields
                | DynamicallyAccessedMemberTypes.PublicProperties
        )]
        public override Type GetFieldType(int ordinal) => typeof(object);

        public override float GetFloat(int ordinal) => throw new NotSupportedException();

        public override Guid GetGuid(int ordinal) => throw new NotSupportedException();

        public override short GetInt16(int ordinal) => throw new NotSupportedException();

        public override int GetInt32(int ordinal) => throw new NotSupportedException();

        public override long GetInt64(int ordinal) => throw new NotSupportedException();

        public override string GetName(int ordinal) => string.Empty;

        public override int GetOrdinal(string name) => -1;

        public override string GetString(int ordinal) => string.Empty;

        public override object GetValue(int ordinal) => DBNull.Value;

        public override int GetValues(object[] values) => 0;

        public override bool IsDBNull(int ordinal) => true;

        public override bool NextResult() => false;

        public override bool Read() => false;
    }
}
