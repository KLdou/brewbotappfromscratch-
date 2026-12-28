using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionBoilStepAutoRecalculationTests
{
    private static readonly Guid ownerId = BrewSessionBoilStepTestData.OwnerId;
    private static readonly Guid sessionId = BrewSessionBoilStepTestData.SessionId;
    private static readonly Guid planId = BrewSessionBoilStepTestData.PlanId;
    private static readonly Guid planRevisionId = BrewSessionBoilStepTestData.PlanRevisionId;
    private static readonly DateTimeOffset baseNow = BrewSessionBoilStepTestData.BaseNow;

    [Fact]
    public async Task ChangeBoilStepAsync_set_replace_and_clear_atomically_recalculate_ActualResult_preserve_history_and_support_replay()
    {
        var session = CreateStandardSession();
        var confirmation = new BrewSessionBoilStepTestData.TestBoilStepConfirmationContext();
        var repo = CreateRepo(session, confirmation);

        var stepAStart = baseNow.AddHours(-3);
        var stepAEnd = baseNow.AddHours(-2);
        var stepBStart = baseNow.AddHours(-2);
        var stepBEnd = baseNow.AddHours(-2).AddMinutes(30);

        session.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                BrewSessionBoilStepTestData.StepAId,
                kind: "Timed",
                nameSnapshot: "Boil A",
                status: "Completed",
                concurrencyVersion: 2L,
                actualStartAt: stepAStart,
                actualEndAt: stepAEnd
            )
        );
        session.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                BrewSessionBoilStepTestData.StepBId,
                kind: "Timed",
                nameSnapshot: "Boil B",
                status: "Completed",
                concurrencyVersion: 3L,
                actualStartAt: stepBStart,
                actualEndAt: stepBEnd
            )
        );

        // 1. First Set (Completed 60m step A) -> new ActualResult with 41.52 IBU & step A snapshot, single version advance
        var setACmd = BrewSessionBoilStepTestData.PrepareChange(
            "boil-auto-set-a",
            sessionId,
            4L,
            "Set",
            BrewSessionBoilStepTestData.StepAId,
            2L
        );
        var setA = await repo.ChangeBoilStepAsync(ownerId, setACmd);

        Assert.True(setA.IsSuccess && setA.Value!.Committed);
        Assert.Equal(5L, setA.Value.SessionConcurrencyVersion);
        Assert.Equal(5L, session.Sessions[0].ConcurrencyVersion);
        var calc1Id = session.Sessions[0].CurrentCalculationId!.Value;
        var calc1 = Assert.Single(session.Calculations);
        Assert.Equal(calc1Id, calc1.Id);
        Assert.Equal("ActualResult", calc1.Scope);
        Assert.Equal(5L, calc1.SessionVersion);
        Assert.Equal(41.52m, calc1.Ibu);
        Assert.Equal(5.32m, calc1.AbvPercent);
        Assert.Equal(BrewSessionBoilStepTestData.StepAId, calc1.BoilStepId);
        Assert.Equal(2L, calc1.BoilStepVersion);
        Assert.Equal("Completed", calc1.BoilStepStatus);
        Assert.Equal(stepAStart, calc1.BoilStartedAt);
        Assert.Equal(stepAEnd, calc1.BoilEndedAt);

        // 2. Replace A -> B (confirmed) -> new ActualResult with step B snapshot, history preserved
        var prevB = await repo.ChangeBoilStepAsync(
            ownerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "boil-auto-rep-b",
                sessionId,
                5L,
                "Set",
                BrewSessionBoilStepTestData.StepBId,
                3L
            )
        );
        Assert.True(prevB.IsSuccess && !prevB.Value!.Committed);
        confirmation.Current = BrewSessionBoilStepTestData.CreateConfirmation(
            ownerId,
            "boil-auto-rep-b",
            sessionId,
            BrewSessionBoilStepTestData.StepBId,
            prevB.Value.Preview!.PreviewHash,
            prevB.Value.Preview.IssuedAtUtc,
            prevB.Value.Preview.ExpiresAtUtc,
            baseNow,
            callbackDigest: Enumerable.Repeat((byte)0x51, 32).ToArray()
        );
        var replaceB = await repo.ChangeBoilStepAsync(
            ownerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "boil-auto-rep-b",
                sessionId,
                5L,
                "Set",
                BrewSessionBoilStepTestData.StepBId,
                3L,
                prevB.Value.Preview.PreviewHash
            )
        );

        Assert.True(replaceB.IsSuccess && replaceB.Value!.Committed);
        Assert.Equal(6L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(2, session.Calculations.Count);
        var calc2Id = session.Sessions[0].CurrentCalculationId!.Value;
        Assert.NotEqual(calc1Id, calc2Id);
        var calc2 = session.Calculations.Single(c => c.Id == calc2Id);
        Assert.Equal(BrewSessionBoilStepTestData.StepBId, calc2.BoilStepId);
        Assert.Equal(3L, calc2.BoilStepVersion);
        Assert.Equal("Completed", calc2.BoilStepStatus);
        Assert.Equal(stepBStart, calc2.BoilStartedAt);
        Assert.Equal(stepBEnd, calc2.BoilEndedAt);

        // 3. Clear (confirmed) -> new ActualResult with BoilStepId = null, Ibu = null, BOIL_STEP_MISSING, ABV preserved
        confirmation.Current = null;
        var prevClear = await repo.ChangeBoilStepAsync(
            ownerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "boil-auto-clr",
                sessionId,
                6L,
                "Clear",
                BrewSessionBoilStepTestData.StepBId,
                3L
            )
        );
        Assert.True(prevClear.IsSuccess && !prevClear.Value!.Committed);
        confirmation.Current = BrewSessionBoilStepTestData.CreateConfirmation(
            ownerId,
            "boil-auto-clr",
            sessionId,
            BrewSessionBoilStepTestData.StepBId,
            prevClear.Value.Preview!.PreviewHash,
            prevClear.Value.Preview.IssuedAtUtc,
            prevClear.Value.Preview.ExpiresAtUtc,
            baseNow,
            callbackDigest: Enumerable.Repeat((byte)0x52, 32).ToArray()
        );
        var cleared = await repo.ChangeBoilStepAsync(
            ownerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "boil-auto-clr",
                sessionId,
                6L,
                "Clear",
                BrewSessionBoilStepTestData.StepBId,
                3L,
                prevClear.Value.Preview.PreviewHash
            )
        );

        Assert.True(cleared.IsSuccess && cleared.Value!.Committed);
        Assert.Equal(7L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(3, session.Calculations.Count);
        var calc3Id = session.Sessions[0].CurrentCalculationId!.Value;
        var calc3 = session.Calculations.Single(c => c.Id == calc3Id);
        Assert.Null(calc3.BoilStepId);
        Assert.Null(calc3.Ibu);
        Assert.Contains("BOIL_STEP_MISSING", calc3.MissingInputCodes);
        Assert.Equal(5.32m, calc3.AbvPercent);

        // 4. Replay of first Set A works after subsequent changes without creating calculations
        confirmation.Current = null;
        var commitsBeforeReplay = session.CommitCount;
        var replaySetA = await repo.ChangeBoilStepAsync(ownerId, setACmd);
        Assert.True(replaySetA.IsSuccess && replaySetA.Value!.WasReplayed);
        Assert.Equal(setA.Value.OperationId, replaySetA.Value.OperationId);
        Assert.Equal(3, session.Calculations.Count);
        Assert.Equal(commitsBeforeReplay, session.CommitCount);
    }

    [Fact]
    public async Task StageAsync_failure_inside_ChangeBoilStepAsync_rolls_back_entire_transaction()
    {
        var session = CreateStandardSession();
        session.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                BrewSessionBoilStepTestData.StepAId,
                kind: "Timed",
                status: "Completed",
                concurrencyVersion: 2L,
                actualStartAt: baseNow.AddHours(-3),
                actualEndAt: baseNow.AddHours(-2)
            )
        );
        var store = new BoilDurableStore(session);
        store.SeedDurableBaseline();
        var baseline = store.ReadDurableSnapshot();

        var failure = new CommandError(CommandFailureKind.InvalidData, "BrewPlanId");
        var clock = new BrewSessionBoilStepTestData.FixedTimeProvider(baseNow);
        var uow = new EfUnitOfWork(session, clock);
        using var db = BrewSessionBoilStepTestData.CreateDummyDbContext(baseNow);
        var spy = new BoilSpyWriter(
            inner: null,
            failure,
            () => session.FlushCount,
            () => store.TentativeSnapshot
        );
        var recalc = new BrewActualResultAutoRecalculator(uow, db, spy);
        var repo = new BrewSessionBoilStepWriteRepository(
            uow,
            db,
            new UnavailableBrewSessionBoilStepConfirmationContext(),
            recalc,
            clock
        );

        var res = await repo.ChangeBoilStepAsync(
            ownerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "boil-auto-fail",
                sessionId,
                4L,
                "Set",
                BrewSessionBoilStepTestData.StepAId,
                2L
            )
        );

        Assert.False(res.IsSuccess);
        Assert.Equal(failure, res.Error);
        Assert.Equal(1, spy.CallCount);
        Assert.Equal(1, spy.FlushCountAtEntry.Single());
        Assert.Equal(1, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Null(store.TentativeSnapshot);

        var tentative = spy.TentativeAtEntry.Single();
        Assert.NotNull(tentative);
        var tentativeSession = Assert.Single(tentative.Sessions);
        Assert.Equal(5L, tentativeSession.ConcurrencyVersion);
        Assert.Equal(BrewSessionBoilStepTestData.StepAId, tentativeSession.BoilStepId);
        Assert.Null(tentativeSession.CurrentCalculationId);
        var tentativeOp = Assert.Single(tentative.Operations);
        Assert.Equal("boil-auto-fail", tentativeOp.IdempotencyKey);
        Assert.Equal("BrewSessionBoilStepChange", tentativeOp.Kind);
        Assert.Equal("Committed", tentativeOp.Status);
        Assert.Equal(sessionId, tentativeOp.TargetSessionId);
        var tentativeAudit = Assert.Single(tentative.Audits);
        Assert.Equal(tentativeOp.Id, tentativeAudit.OperationId);
        Assert.Equal("BrewSession", tentativeAudit.EntityKind);
        Assert.Equal(sessionId, tentativeAudit.EntityId);
        Assert.Equal("BrewSessionBoilStepChange", tentativeAudit.Action);
        var tentativeEvent = Assert.Single(tentative.Events);
        Assert.Equal(tentativeOp.Id, tentativeEvent.OperationId);
        Assert.Equal("BoilStepSelectionChanged", tentativeEvent.Kind);
        Assert.Equal(BrewSessionBoilStepTestData.StepAId, tentativeEvent.StepId);

        var audit = Assert.Single(session.Audits);
        Assert.Throws<ObjectDisposedException>(() => audit.Details!.RootElement.GetRawText());

        var durable = store.ReadDurableSnapshot();
        Assert.Empty(durable.Audits);
        AssertSnapshotsEqual(baseline, durable);

        // Same scope rejects valid subsequent independent command before mutation (exact guard, live fixture)
        var opsAfterFailure = session.Operations.Count;
        var auditsAfterFailure = session.Audits.Count;
        var eventsAfterFailure = session.Events.Count;
        var reuseFailure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.ChangeBoilStepAsync(
                ownerId,
                BrewSessionBoilStepTestData.PrepareChange(
                    "boil-auto-same-scope-next",
                    sessionId,
                    4L,
                    "Set",
                    BrewSessionBoilStepTestData.StepAId,
                    2L
                )
            )
        );
        Assert.Equal("The Unit of Work has failed and cannot be reused.", reuseFailure.Message);
        Assert.Equal(1, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Equal(1, spy.CallCount);
        Assert.Null(store.TentativeSnapshot);
        Assert.Equal(opsAfterFailure, session.Operations.Count);
        Assert.Equal(auditsAfterFailure, session.Audits.Count);
        Assert.Equal(eventsAfterFailure, session.Events.Count);
        AssertSnapshotsEqual(baseline, store.ReadDurableSnapshot());
        await uow.DisposeAsync();
        await db.DisposeAsync();

        // Fresh scope from equivalent durable baseline (not mutated tracked state) commits cleanly
        var freshSession = CreateStandardSession();
        freshSession.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                BrewSessionBoilStepTestData.StepAId,
                kind: "Timed",
                status: "Completed",
                concurrencyVersion: 2L,
                actualStartAt: baseNow.AddHours(-3),
                actualEndAt: baseNow.AddHours(-2)
            )
        );
        var freshStore = new BoilDurableStore(freshSession);
        freshStore.SeedDurableBaseline();
        AssertSnapshotsEqual(baseline, freshStore.ReadDurableSnapshot());

        var freshRepo = CreateRepo(
            freshSession,
            new UnavailableBrewSessionBoilStepConfirmationContext()
        );
        var freshRes = await freshRepo.ChangeBoilStepAsync(
            ownerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "boil-auto-fresh-scope-next",
                sessionId,
                4L,
                "Set",
                BrewSessionBoilStepTestData.StepAId,
                2L
            )
        );
        Assert.True(freshRes.IsSuccess && freshRes.Value!.Committed);
        Assert.Equal(1, freshSession.CommitCount);
        Assert.Equal(0, freshSession.RollbackCount);
        var freshDurable = freshStore.ReadDurableSnapshot();
        var freshDurableSession = Assert.Single(freshDurable.Sessions);
        Assert.Equal(5L, freshDurableSession.ConcurrencyVersion);
        Assert.Equal(BrewSessionBoilStepTestData.StepAId, freshDurableSession.BoilStepId);
        Assert.NotNull(freshDurableSession.CurrentCalculationId);
        Assert.Contains(
            freshDurable.Operations,
            o => o.IdempotencyKey == "boil-auto-fresh-scope-next" && o.Status == "Committed"
        );
        Assert.Single(freshDurable.Calculations);
    }

    [Fact]
    public async Task Final_pointer_flush_failure_on_confirmed_replace_rolls_back_to_previous_boil_selection()
    {
        var session = CreateStandardSession();
        var store = new BoilDurableStore(session);
        var confirmation = new BrewSessionBoilStepTestData.TestBoilStepConfirmationContext();
        var stepAStart = baseNow.AddHours(-3);
        var stepAEnd = baseNow.AddHours(-2);
        var stepBStart = baseNow.AddHours(-3);
        var stepBEnd = baseNow.AddHours(-2).AddMinutes(-30);

        session.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                BrewSessionBoilStepTestData.StepAId,
                kind: "Timed",
                nameSnapshot: "Boil A",
                status: "Completed",
                concurrencyVersion: 2L,
                actualStartAt: stepAStart,
                actualEndAt: stepAEnd
            )
        );
        session.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                BrewSessionBoilStepTestData.StepBId,
                kind: "Timed",
                nameSnapshot: "Boil B",
                status: "Completed",
                concurrencyVersion: 3L,
                actualStartAt: stepBStart,
                actualEndAt: stepBEnd
            )
        );

        var expectedMeasurementInputs = session
            .Selections.Join(
                session.Measurements,
                sel => sel.MeasurementId,
                m => m.Id,
                (sel, m) => (Role: sel.Role, RevisionId: m.CurrentRevisionId!.Value)
            )
            .OrderBy(x => x.Role, StringComparer.Ordinal)
            .ToArray();
        var expectedUsageRevisionId = Assert.Single(session.UsageRevisions).Id;

        store.SeedDurableBaseline();

        var clock = new BrewSessionBoilStepTestData.FixedTimeProvider(baseNow);
        var uow = new EfUnitOfWork(session, clock);
        using var db = BrewSessionBoilStepTestData.CreateDummyDbContext(baseNow);
        var recalc = BrewSessionBoilStepTestData.CreateRealAutoRecalculator(uow, db);
        var repo = new BrewSessionBoilStepWriteRepository(uow, db, confirmation, recalc, clock);

        // 1. First Set A commits cleanly and establishes durable baseline A.
        var setA = await repo.ChangeBoilStepAsync(
            ownerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "boil-ptr-set-a",
                sessionId,
                4L,
                "Set",
                BrewSessionBoilStepTestData.StepAId,
                2L
            )
        );

        Assert.True(setA.IsSuccess && setA.Value!.Committed);
        Assert.Equal(1, session.CommitCount);
        Assert.Equal(0, session.RollbackCount);
        Assert.Null(store.TentativeSnapshot);

        var baselineA = store.ReadDurableSnapshot();
        var sessionA = Assert.Single(baselineA.Sessions);
        Assert.Equal(5L, sessionA.ConcurrencyVersion);
        Assert.Equal(BrewSessionBoilStepTestData.StepAId, sessionA.BoilStepId);
        Assert.NotNull(sessionA.CurrentCalculationId);
        var calcAId = sessionA.CurrentCalculationId.Value;

        var calcA = Assert.Single(baselineA.Calculations);
        Assert.Equal(calcAId, calcA.Id);
        Assert.Equal("ActualResult", calcA.Scope);
        Assert.Equal(5L, calcA.SessionVersion);
        Assert.Equal(41.52m, calcA.Ibu);
        Assert.Equal(5.32m, calcA.AbvPercent);
        Assert.Equal(BrewSessionBoilStepTestData.StepAId, calcA.BoilStepId);
        Assert.Equal(2L, calcA.BoilStepVersion);
        Assert.Equal("Completed", calcA.BoilStepStatus);
        Assert.Equal(stepAStart, calcA.BoilStartedAt);
        Assert.Equal(stepAEnd, calcA.BoilEndedAt);

        var calcAMeasurementInputs = baselineA
            .CalculationMeasurementInputs.Where(mi => mi.CalculationId == calcAId)
            .Select(mi => (Role: mi.Role!, RevisionId: mi.MeasurementRevisionId))
            .OrderBy(x => x.Role, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(expectedMeasurementInputs, calcAMeasurementInputs);
        var calcAUsageInput = Assert.Single(
            baselineA.CalculationUsageInputs,
            ui => ui.CalculationId == calcAId
        );
        Assert.Equal(expectedUsageRevisionId, calcAUsageInput.UsageRevisionId);

        // 2. Preview Replace A -> B (rolls back without flushing or altering durable baseline A).
        var prevB = await repo.ChangeBoilStepAsync(
            ownerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "boil-ptr-rep-b",
                sessionId,
                5L,
                "Set",
                BrewSessionBoilStepTestData.StepBId,
                3L
            )
        );
        Assert.True(prevB.IsSuccess && !prevB.Value!.Committed && prevB.Value.Preview is not null);
        Assert.Null(store.TentativeSnapshot);
        AssertSnapshotsEqual(baselineA, store.ReadDurableSnapshot());

        var flushesAfterPreview = session.FlushCount;
        var commitsAfterPreview = session.CommitCount;
        var rollbacksAfterPreview = session.RollbackCount;
        var auditsAfterPreview = session.Audits.Count;

        // 3. Confirmed Replace A -> B fails on the final pointer flush (flush +3 after preview).
        confirmation.Current = BrewSessionBoilStepTestData.CreateConfirmation(
            ownerId,
            "boil-ptr-rep-b",
            sessionId,
            BrewSessionBoilStepTestData.StepBId,
            prevB.Value.Preview.PreviewHash,
            prevB.Value.Preview.IssuedAtUtc,
            prevB.Value.Preview.ExpiresAtUtc,
            baseNow,
            callbackDigest: Enumerable.Repeat((byte)0x53, 32).ToArray()
        );

        var pointerFlushFailure = new InvalidOperationException(
            "Simulated boil calculation pointer flush failure."
        );
        BoilDurableSnapshot? tentativeBeforePointerFailure = null;
        session.OnFlush = flushNum =>
        {
            if (flushNum == flushesAfterPreview + 3)
            {
                tentativeBeforePointerFailure = store.TentativeSnapshot;
                throw pointerFlushFailure;
            }
        };

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.ChangeBoilStepAsync(
                ownerId,
                BrewSessionBoilStepTestData.PrepareChange(
                    "boil-ptr-rep-b",
                    sessionId,
                    5L,
                    "Set",
                    BrewSessionBoilStepTestData.StepBId,
                    3L,
                    prevB.Value.Preview.PreviewHash
                )
            )
        );

        Assert.Same(pointerFlushFailure, thrown);
        Assert.Equal(flushesAfterPreview + 3, session.FlushCount);
        Assert.Equal(commitsAfterPreview, session.CommitCount);
        Assert.Equal(rollbacksAfterPreview + 1, session.RollbackCount);
        Assert.Null(store.TentativeSnapshot);

        Assert.NotNull(tentativeBeforePointerFailure);
        var tentativeSession = Assert.Single(tentativeBeforePointerFailure.Sessions);
        Assert.Equal(6L, tentativeSession.ConcurrencyVersion);
        Assert.Equal(BrewSessionBoilStepTestData.StepBId, tentativeSession.BoilStepId);
        Assert.Equal(calcAId, tentativeSession.CurrentCalculationId);

        Assert.Equal(2, tentativeBeforePointerFailure.Calculations.Length);
        var tentativeCalcB = Assert.Single(
            tentativeBeforePointerFailure.Calculations,
            c => c.Id != calcAId
        );
        Assert.Equal("ActualResult", tentativeCalcB.Scope);
        Assert.Equal(6L, tentativeCalcB.SessionVersion);
        Assert.Equal(BrewSessionBoilStepTestData.StepBId, tentativeCalcB.BoilStepId);
        Assert.Equal(3L, tentativeCalcB.BoilStepVersion);
        Assert.Equal("Completed", tentativeCalcB.BoilStepStatus);
        Assert.Equal(stepBStart, tentativeCalcB.BoilStartedAt);
        Assert.Equal(stepBEnd, tentativeCalcB.BoilEndedAt);

        var tentativeCalcBMeasurementInputs = tentativeBeforePointerFailure
            .CalculationMeasurementInputs.Where(mi => mi.CalculationId == tentativeCalcB.Id)
            .Select(mi => (Role: mi.Role!, RevisionId: mi.MeasurementRevisionId))
            .OrderBy(x => x.Role, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(expectedMeasurementInputs, tentativeCalcBMeasurementInputs);
        var tentativeCalcBUsageInput = Assert.Single(
            tentativeBeforePointerFailure.CalculationUsageInputs,
            ui => ui.CalculationId == tentativeCalcB.Id
        );
        Assert.Equal(expectedUsageRevisionId, tentativeCalcBUsageInput.UsageRevisionId);

        var tentativeOpB = Assert.Single(
            tentativeBeforePointerFailure.Operations,
            o => string.Equals(o.IdempotencyKey, "boil-ptr-rep-b", StringComparison.Ordinal)
        );
        Assert.Single(tentativeBeforePointerFailure.Audits, a => a.OperationId == tentativeOpB.Id);
        Assert.Single(tentativeBeforePointerFailure.Events, e => e.OperationId == tentativeOpB.Id);

        Assert.Equal(auditsAfterPreview + 1, session.Audits.Count);
        var auditB = Assert.Single(session.Audits, a => a.OperationId == tentativeOpB.Id);
        Assert.Throws<ObjectDisposedException>(() => auditB.Details!.RootElement.GetRawText());

        var durableAfterRollback = store.ReadDurableSnapshot();
        AssertSnapshotsEqual(baselineA, durableAfterRollback);
    }

    private static BrewActualResultCommandTestSession CreateStandardSession()
    {
        var session = new BrewActualResultCommandTestSession();
        session.Plans.Add(
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                SourceRecipeVersionId = Guid.NewGuid(),
                SourceRecipeName = "Boil Recalc Recipe",
                SchedulePrecision = "Date",
                CurrentRevisionId = planRevisionId,
                FrozenRevisionId = planRevisionId,
                Name = "Boil Recalc Plan",
                Status = "Confirmed",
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
                NameSnapshot = "Boil Recalc Plan",
                TargetVolumeMl = 20_000m,
                CreatedAt = baseNow.AddDays(-5),
            }
        );
        session.Sessions.Add(
            BrewSessionBoilStepTestData.CreateSession(
                status: "Fermenting",
                concurrencyVersion: 4L,
                boilStepId: null,
                currentCalculationId: null
            )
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
                OccurredAt = baseNow.AddHours(-3),
                CreatedAt = baseNow.AddHours(-3),
            }
        );

        return session;
    }

    private static void SeedSelectedDensity(
        BrewActualResultCommandTestSession session,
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
        BrewActualResultCommandTestSession session,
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

    private static BrewSessionBoilStepWriteRepository CreateRepo(
        BrewActualResultCommandTestSession session,
        IBrewSessionBoilStepConfirmationContext confirmation,
        IBrewActualResultAutoRecalculator? recalcOverride = null
    )
    {
        var clock = new BrewSessionBoilStepTestData.FixedTimeProvider(baseNow);
        var uow = new EfUnitOfWork(session, clock);
        var db = BrewSessionBoilStepTestData.CreateDummyDbContext(baseNow);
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
        return new BrewSessionBoilStepWriteRepository(uow, db, confirmation, recalc, clock);
    }

    private static BoilDurableSnapshot CaptureRawSnapshot(
        BrewActualResultCommandTestSession session
    ) =>
        new(
            session
                .Sessions.Select(s => new SessionSnap(
                    s.Id,
                    s.Status,
                    s.ConcurrencyVersion,
                    s.BoilStepId,
                    s.CurrentCalculationId,
                    s.UpdatedAt
                ))
                .ToArray(),
            session
                .Operations.Select(o => new OpSnap(
                    o.Id,
                    o.IdempotencyKey,
                    o.Kind,
                    o.Status,
                    o.TargetSessionId
                ))
                .ToArray(),
            session
                .Audits.Select(a => new AuditSnap(
                    a.Id,
                    a.OperationId,
                    a.EntityKind,
                    a.EntityId,
                    a.Action
                ))
                .ToArray(),
            session
                .Events.Select(e => new EventSnap(
                    e.Id,
                    e.OperationId,
                    e.Kind,
                    e.StepId,
                    e.Description
                ))
                .ToArray(),
            session
                .MeasurementCorrections.Select(c => new MeasurementCorrSnap(
                    c.Id,
                    c.MeasurementRevisionId,
                    c.State,
                    c.CorrectedValue,
                    c.CorrectedUnit
                ))
                .ToArray(),
            session
                .Calculations.Select(c => new CalcSnap(
                    c.Id,
                    c.Scope,
                    c.SessionVersion,
                    c.BoilStepId,
                    c.BoilStepVersion,
                    c.BoilStepStatus,
                    c.BoilStartedAt,
                    c.BoilEndedAt,
                    c.Ibu,
                    c.AbvPercent,
                    [.. c.MissingInputCodes]
                ))
                .ToArray(),
            session
                .CalculationMeasurementInputs.Select(mi => new CalcMeasurementInputSnap(
                    mi.CalculationId,
                    mi.MeasurementRevisionId,
                    mi.CorrectionId,
                    mi.Role
                ))
                .ToArray(),
            session
                .CalculationUsageInputs.Select(ui => new CalcUsageInputSnap(
                    ui.CalculationId,
                    ui.UsageRevisionId
                ))
                .ToArray()
        );

    private static void AssertSnapshotsEqual(
        BoilDurableSnapshot expected,
        BoilDurableSnapshot actual
    )
    {
        Assert.Equal(expected.Sessions, actual.Sessions);
        Assert.Equal(expected.Operations, actual.Operations);
        Assert.Equal(expected.Audits, actual.Audits);
        Assert.Equal(expected.Events, actual.Events);
        Assert.Equal(expected.MeasurementCorrections, actual.MeasurementCorrections);
        Assert.Equal(expected.Calculations.Length, actual.Calculations.Length);
        for (var i = 0; i < expected.Calculations.Length; i++)
        {
            var e = expected.Calculations[i];
            var a = actual.Calculations[i];
            Assert.Equal(e.Id, a.Id);
            Assert.Equal(e.Scope, a.Scope);
            Assert.Equal(e.SessionVersion, a.SessionVersion);
            Assert.Equal(e.BoilStepId, a.BoilStepId);
            Assert.Equal(e.BoilStepVersion, a.BoilStepVersion);
            Assert.Equal(e.BoilStepStatus, a.BoilStepStatus);
            Assert.Equal(e.BoilStartedAt, a.BoilStartedAt);
            Assert.Equal(e.BoilEndedAt, a.BoilEndedAt);
            Assert.Equal(e.Ibu, a.Ibu);
            Assert.Equal(e.AbvPercent, a.AbvPercent);
            Assert.Equal(e.MissingInputCodes, a.MissingInputCodes);
        }

        Assert.Equal(expected.CalculationMeasurementInputs, actual.CalculationMeasurementInputs);
        Assert.Equal(expected.CalculationUsageInputs, actual.CalculationUsageInputs);
    }

    private sealed record SessionSnap(
        Guid Id,
        string Status,
        long ConcurrencyVersion,
        Guid? BoilStepId,
        Guid? CurrentCalculationId,
        DateTimeOffset UpdatedAt
    );

    private sealed record OpSnap(
        Guid Id,
        string IdempotencyKey,
        string Kind,
        string Status,
        Guid? TargetSessionId
    );

    private sealed record AuditSnap(
        Guid Id,
        Guid OperationId,
        string EntityKind,
        Guid EntityId,
        string Action
    );

    private sealed record EventSnap(
        Guid Id,
        Guid OperationId,
        string Kind,
        Guid? StepId,
        string Description
    );

    private sealed record MeasurementCorrSnap(
        Guid Id,
        Guid MeasurementRevisionId,
        string State,
        decimal? CorrectedValue,
        string? CorrectedUnit
    );

    private sealed record CalcSnap(
        Guid Id,
        string Scope,
        long? SessionVersion,
        Guid? BoilStepId,
        long? BoilStepVersion,
        string? BoilStepStatus,
        DateTimeOffset? BoilStartedAt,
        DateTimeOffset? BoilEndedAt,
        decimal? Ibu,
        decimal? AbvPercent,
        string[] MissingInputCodes
    );

    private sealed record CalcMeasurementInputSnap(
        Guid CalculationId,
        Guid MeasurementRevisionId,
        Guid? CorrectionId,
        string? Role
    );

    private sealed record CalcUsageInputSnap(Guid CalculationId, Guid UsageRevisionId);

    // Snapshot arrays hold fresh scalar record copies (not immutable collections)
    // with no references to mutable tracked rows or disposable JsonDocuments.
    private sealed record BoilDurableSnapshot(
        SessionSnap[] Sessions,
        OpSnap[] Operations,
        AuditSnap[] Audits,
        EventSnap[] Events,
        MeasurementCorrSnap[] MeasurementCorrections,
        CalcSnap[] Calculations,
        CalcMeasurementInputSnap[] CalculationMeasurementInputs,
        CalcUsageInputSnap[] CalculationUsageInputs
    );

    private sealed class BoilDurableStore
    {
        private readonly BrewActualResultCommandTestSession session;
        private BoilDurableSnapshot? durableSnapshot;

        public BoilDurableStore(BrewActualResultCommandTestSession session)
        {
            this.session = session;
            this.session.OnBegin = () =>
            {
                this.durableSnapshot ??= CaptureRawSnapshot(this.session);
                this.TentativeSnapshot = null;
            };
            this.session.OnFlushSucceeded = _ =>
            {
                this.TentativeSnapshot = CaptureRawSnapshot(this.session);
            };
            this.session.OnCommit = () =>
            {
                if (this.TentativeSnapshot is not null)
                {
                    this.durableSnapshot = this.TentativeSnapshot;
                }

                this.TentativeSnapshot = null;
            };
            this.session.OnRollback = () =>
            {
                this.TentativeSnapshot = null;
            };
        }

        public BoilDurableSnapshot? TentativeSnapshot { get; private set; }

        public void SeedDurableBaseline()
        {
            this.durableSnapshot = CaptureRawSnapshot(this.session);
            this.TentativeSnapshot = null;
        }

        public BoilDurableSnapshot ReadDurableSnapshot() =>
            this.durableSnapshot
            ?? throw new InvalidOperationException("Durable baseline was not seeded.");
    }

    private sealed class BoilSpyWriter(
        IBrewActualResultWriter? inner,
        CommandError? failWith,
        Func<int> flushCountReader,
        Func<BoilDurableSnapshot?> tentativeReader
    ) : IBrewActualResultWriter
    {
        public int CallCount { get; private set; }
        public List<int> FlushCountAtEntry { get; } = [];
        public List<BoilDurableSnapshot?> TentativeAtEntry { get; } = [];

        public Task<CommandResult<BrewActualResultWriteReceipt>> StageAsync(
            BrewActualResultWriteContext context,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.FlushCountAtEntry.Add(flushCountReader());
            this.TentativeAtEntry.Add(tentativeReader());
            if (failWith is not null)
            {
                return Task.FromResult(
                    CommandResult<BrewActualResultWriteReceipt>.Failure(failWith)
                );
            }

            return inner!.StageAsync(context, cancellationToken);
        }
    }
}
