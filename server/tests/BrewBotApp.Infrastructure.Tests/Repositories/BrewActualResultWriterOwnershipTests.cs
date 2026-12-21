using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Repositories;
using static BrewBotApp.Infrastructure.Tests.Repositories.BrewActualResultWriterTestData;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewActualResultWriterOwnershipTests
{
    [Fact]
    public async Task Missing_or_foreign_session_returns_NotFound_while_missing_plan_chain_returns_InvalidData()
    {
        // Foreign owner session -> NotFound
        var uowForeign = new RepositoryTestUnitOfWork();
        uowForeign.RegisterTable([MakePlan(userId: OtherOwnerId)]);
        uowForeign.RegisterTable([MakePlanRevision(userId: OtherOwnerId)]);
        uowForeign.RegisterTable([MakeSession(userId: OtherOwnerId)]);

        var foreignRes = await new BrewActualResultWriter(
            uowForeign,
            CreateRealCalculator()
        ).StageAsync(DefaultContext());
        Assert.False(foreignRes.IsSuccess);
        Assert.Equal(CommandFailureKind.NotFound, foreignRes.Error!.Kind);
        Assert.Empty(uowForeign.AddedEntities);

        // Missing plan for owned session -> InvalidData (never NotFound)
        var uowNoPlan = new RepositoryTestUnitOfWork();
        uowNoPlan.RegisterTable([MakeSession(boilStepId: null)]);
        var noPlanRes = await new BrewActualResultWriter(
            uowNoPlan,
            CreateRealCalculator()
        ).StageAsync(DefaultContext());
        Assert.False(noPlanRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, noPlanRes.Error!.Kind);
        Assert.Empty(uowNoPlan.AddedEntities);

        // FrozenRevisionId mismatch -> InvalidData
        var uowBadFrozen = new RepositoryTestUnitOfWork();
        uowBadFrozen.RegisterTable([MakePlan(frozenRevisionId: OtherPlanRevisionId)]);
        uowBadFrozen.RegisterTable([MakePlanRevision()]);
        uowBadFrozen.RegisterTable([MakeSession(boilStepId: null)]);
        var badFrozenRes = await new BrewActualResultWriter(
            uowBadFrozen,
            CreateRealCalculator()
        ).StageAsync(DefaultContext());
        Assert.False(badFrozenRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, badFrozenRes.Error!.Kind);
        Assert.Empty(uowBadFrozen.AddedEntities);
    }

    [Fact]
    public async Task Measurement_orphan_foreign_parent_or_void_current_revision_returns_InvalidData()
    {
        // Orphan selection (measurement missing)
        var uowOrphan = CreateBaseUnitOfWork(session: MakeSession(boilStepId: null));
        var og = MakeHydrometerMeasurement("OG", 1.050m, "PostBoil");
        uowOrphan.RegisterTable([og.Selection]);
        var orphanRes = await new BrewActualResultWriter(
            uowOrphan,
            CreateRealCalculator()
        ).StageAsync(DefaultContext());
        Assert.False(orphanRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, orphanRes.Error!.Kind);
        Assert.Empty(uowOrphan.AddedEntities);

        // Revision with same Id and number, but foreign MeasurementId -> InvalidData
        var uowForeignParent = CreateBaseUnitOfWork(session: MakeSession(boilStepId: null));
        uowForeignParent.RegisterTable([og.Selection]);
        uowForeignParent.RegisterTable([og.Measurement]);
        var foreignRev = MakeHydrometerMeasurement(
            "OG",
            1.050m,
            "PostBoil",
            measurementId: DeterministicGuid("other-meas-id"),
            revisionId: og.Revision.Id
        ).Revision;
        uowForeignParent.RegisterTable([foreignRev]);
        var foreignParentRes = await new BrewActualResultWriter(
            uowForeignParent,
            CreateRealCalculator()
        ).StageAsync(DefaultContext());
        Assert.False(foreignParentRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, foreignParentRes.Error!.Kind);
        Assert.Empty(uowForeignParent.AddedEntities);

        // Selected measurement with IsVoid=true on current revision -> InvalidData
        var uowVoid = CreateBaseUnitOfWork(session: MakeSession(boilStepId: null));
        var voidOg = MakeHydrometerMeasurement("OG", 1.050m, "PostBoil", isVoid: true);
        uowVoid.RegisterTable([voidOg.Selection]);
        uowVoid.RegisterTable([voidOg.Measurement]);
        uowVoid.RegisterTable([voidOg.Revision]);
        var voidRes = await new BrewActualResultWriter(uowVoid, CreateRealCalculator()).StageAsync(
            DefaultContext()
        );
        Assert.False(voidRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, voidRes.Error!.Kind);
        Assert.Empty(uowVoid.AddedEntities);
    }

    [Fact]
    public async Task CurrentCalculation_scope_and_link_integrity_rules_are_enforced()
    {
        var prevCalcId = DeterministicGuid("prev-calc");

        // ActualForecast on session is allowed without preference
        var uowForecast = CreateBaseUnitOfWork(
            session: MakeSession(boilStepId: null, currentCalculationId: prevCalcId)
        );
        uowForecast.RegisterTable([
            new BrewCalculationRow
            {
                Id = prevCalcId,
                UserId = OwnerId,
                BrewPlanId = PlanId,
                PlanRevisionId = PlanRevisionId,
                BrewSessionId = SessionId,
                Scope = "ActualForecast",
                PlanVersion = PlanConcurrencyVersion,
                SessionVersion = 2,
                EngineVersion = "1.0.0",
                EfficiencySource = "Unknown",
                MissingInputCodes = [],
                CreatedAt = BoilStartUtc,
            },
        ]);
        var forecastRes = await new BrewActualResultWriter(
            uowForecast,
            CreateRealCalculator()
        ).StageAsync(DefaultContext());
        Assert.True(forecastRes.IsSuccess);

        // Plan scope on session -> InvalidData
        var uowPlanScope = CreateBaseUnitOfWork(
            session: MakeSession(boilStepId: null, currentCalculationId: prevCalcId)
        );
        uowPlanScope.RegisterTable([
            new BrewCalculationRow
            {
                Id = prevCalcId,
                UserId = OwnerId,
                BrewPlanId = PlanId,
                PlanRevisionId = PlanRevisionId,
                BrewSessionId = SessionId,
                Scope = "Plan",
                PlanVersion = PlanConcurrencyVersion,
                SessionVersion = 2,
                EngineVersion = "1.0.0",
                EfficiencySource = "Unknown",
                MissingInputCodes = [],
                CreatedAt = BoilStartUtc,
            },
        ]);
        var planScopeRes = await new BrewActualResultWriter(
            uowPlanScope,
            CreateRealCalculator()
        ).StageAsync(DefaultContext());
        Assert.False(planScopeRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, planScopeRes.Error!.Kind);
        Assert.Empty(uowPlanScope.AddedEntities);

        // ActualResult input pointing to a correction belonging to a DIFFERENT revision -> InvalidData (even if numbers match)
        var og = MakeHydrometerMeasurement("OG", 1.050m, "PostBoil");
        var foreignCorrId = DeterministicGuid("corr-other-rev");
        var uowBadPrevCorr = CreateBaseUnitOfWork(
            session: MakeSession(boilStepId: null, currentCalculationId: prevCalcId)
        );
        uowBadPrevCorr.RegisterTable([og.Selection]);
        uowBadPrevCorr.RegisterTable([og.Measurement]);
        uowBadPrevCorr.RegisterTable([og.Revision]);
        uowBadPrevCorr.RegisterTable([
            new BrewCalculationRow
            {
                Id = prevCalcId,
                UserId = OwnerId,
                BrewPlanId = PlanId,
                PlanRevisionId = PlanRevisionId,
                BrewSessionId = SessionId,
                Scope = "ActualResult",
                PlanVersion = PlanConcurrencyVersion,
                SessionVersion = 2,
                EngineVersion = "1.0.0",
                EfficiencySource = "Unknown",
                MissingInputCodes = [],
                CreatedAt = BoilStartUtc,
            },
        ]);
        uowBadPrevCorr.RegisterTable([
            new CalculationMeasurementInputRow
            {
                Id = DeterministicGuid("prev-mi"),
                UserId = OwnerId,
                CalculationId = prevCalcId,
                BrewSessionId = SessionId,
                Role = "OG",
                MeasurementRevisionId = og.Revision.Id,
                CorrectionId = foreignCorrId,
                CreatedAt = BoilStartUtc,
            },
        ]);
        uowBadPrevCorr.RegisterTable([
            new MeasurementCorrectionRow
            {
                Id = foreignCorrId,
                UserId = OwnerId,
                BrewSessionId = SessionId,
                MeasurementRevisionId = DeterministicGuid("different-rev"),
                FormulaKey = "hydrometer_temp_lyons",
                FormulaVersion = "1.0.0",
                State = "Calculated",
                CorrectedValue = 1.05000m,
                CorrectedUnit = "SG",
                CreatedAt = BoilStartUtc,
            },
        ]);
        var badPrevCorrRes = await new BrewActualResultWriter(
            uowBadPrevCorr,
            CreateRealCalculator()
        ).StageAsync(DefaultContext());
        Assert.False(badPrevCorrRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, badPrevCorrRes.Error!.Kind);
        Assert.Empty(uowBadPrevCorr.AddedEntities);
    }

    [Fact]
    public async Task Usage_null_current_revision_foreign_parent_or_conflicting_event_steps_return_InvalidData()
    {
        // Usage with CurrentRevisionId = null -> InvalidData
        var uowNullRev = CreateBaseUnitOfWork();
        var (u1, _) = MakeUsage("Magnum", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30));
        u1.CurrentRevisionId = null;
        uowNullRev.RegisterTable([u1]);
        var nullRevRes = await new BrewActualResultWriter(
            uowNullRev,
            CreateRealCalculator()
        ).StageAsync(DefaultContext());
        Assert.False(nullRevRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, nullRevRes.Error!.Kind);
        Assert.Empty(uowNullRev.AddedEntities);

        // Conflicting distinct non-null StepIds on events for same (UsageId, OperationId) -> InvalidData
        var uowConflictEvt = CreateBaseUnitOfWork();
        var (u2, r2) = MakeUsage("Magnum", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30));
        uowConflictEvt.RegisterTable([u2]);
        uowConflictEvt.RegisterTable([r2]);
        uowConflictEvt.RegisterTable([
            MakeUsageEvent(u2.Id, r2.OperationId, BoilStepId, eventId: DeterministicGuid("e1")),
            MakeUsageEvent(u2.Id, r2.OperationId, OtherStepId, eventId: DeterministicGuid("e2")),
        ]);
        var conflictEvtRes = await new BrewActualResultWriter(
            uowConflictEvt,
            CreateRealCalculator()
        ).StageAsync(DefaultContext());
        Assert.False(conflictEvtRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, conflictEvtRes.Error!.Kind);
        Assert.Empty(uowConflictEvt.AddedEntities);

        // Usage event pointing to foreign/missing StepId -> InvalidData
        var uowForeignStep = CreateBaseUnitOfWork();
        uowForeignStep.RegisterTable([u2]);
        uowForeignStep.RegisterTable([r2]);
        uowForeignStep.RegisterTable([
            MakeUsageEvent(
                u2.Id,
                r2.OperationId,
                DeterministicGuid("unknown-step"),
                eventId: DeterministicGuid("e-foreign")
            ),
        ]);
        var foreignStepRes = await new BrewActualResultWriter(
            uowForeignStep,
            CreateRealCalculator()
        ).StageAsync(DefaultContext());
        Assert.False(foreignStepRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, foreignStepRes.Error!.Kind);
        Assert.Empty(uowForeignStep.AddedEntities);

        // Usage revision with SAME Id but foreign UsageId -> InvalidData
        var uowForeignUsageParent = CreateBaseUnitOfWork();
        var (u3, r3) = MakeUsage("Magnum", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30));
        r3.UsageId = DeterministicGuid("different-usage-id");
        uowForeignUsageParent.RegisterTable([u3]);
        uowForeignUsageParent.RegisterTable([r3]);
        var foreignUsageParentRes = await new BrewActualResultWriter(
            uowForeignUsageParent,
            CreateRealCalculator()
        ).StageAsync(DefaultContext());
        Assert.False(foreignUsageParentRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, foreignUsageParentRes.Error!.Kind);
        Assert.Empty(uowForeignUsageParent.AddedEntities);

        // Usage with foreign BrewPlanId -> InvalidData
        var uowForeignUsagePlan = CreateBaseUnitOfWork();
        var (u4, r4) = MakeUsage("Magnum", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30));
        u4.BrewPlanId = OtherPlanId;
        uowForeignUsagePlan.RegisterTable([u4]);
        uowForeignUsagePlan.RegisterTable([r4]);
        var foreignUsagePlanRes = await new BrewActualResultWriter(
            uowForeignUsagePlan,
            CreateRealCalculator()
        ).StageAsync(DefaultContext());
        Assert.False(foreignUsagePlanRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, foreignUsagePlanRes.Error!.Kind);
        Assert.Empty(uowForeignUsagePlan.AddedEntities);
    }

    [Fact]
    public async Task Boil_step_with_foreign_plan_or_plan_revision_or_owner_returns_InvalidData()
    {
        var badSteps = new[]
        {
            MakeStep(BoilStepId, planId: OtherPlanId),
            MakeStep(BoilStepId, planRevisionId: OtherPlanRevisionId),
            MakeStep(BoilStepId, userId: OtherOwnerId),
            MakeStep(BoilStepId, sessionId: OtherSessionId),
            MakeStep(BoilStepId, concurrencyVersion: 0),
        };

        foreach (var badStep in badSteps)
        {
            var uow = CreateBaseUnitOfWork(
                session: MakeSession(boilStepId: BoilStepId),
                steps: [badStep]
            );
            var res = await new BrewActualResultWriter(uow, CreateRealCalculator()).StageAsync(
                DefaultContext()
            );
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
            Assert.Empty(uow.AddedEntities);
        }
    }

    [Fact]
    public async Task Selection_with_non_positive_concurrency_version_returns_InvalidData()
    {
        var uow = CreateBaseUnitOfWork(session: MakeSession(boilStepId: null));
        var og = MakeHydrometerMeasurement("OG", 1.050m, "PostBoil");
        og.Selection.ConcurrencyVersion = 0;
        uow.RegisterTable([og.Selection]);
        uow.RegisterTable([og.Measurement]);
        uow.RegisterTable([og.Revision]);

        var res = await new BrewActualResultWriter(uow, CreateRealCalculator()).StageAsync(
            DefaultContext()
        );
        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
        Assert.Empty(uow.AddedEntities);
    }

    [Fact]
    public async Task Previous_actual_result_broken_links_are_rejected_even_when_selection_changed_cleared_or_role_is_null()
    {
        var prevCalcId = DeterministicGuid("c1-prev-calc");
        var oldOg = MakeHydrometerMeasurement(
            "OG",
            1.050m,
            "PostBoil",
            measurementId: DeterministicGuid("c1-old-og-m"),
            revisionId: DeterministicGuid("c1-old-og-r")
        );
        var newOg = MakeHydrometerMeasurement(
            "OG",
            1.052m,
            "PostBoil",
            measurementId: DeterministicGuid("c1-new-og-m"),
            revisionId: DeterministicGuid("c1-new-og-r")
        );
        var brokenCorrId = DeterministicGuid("c1-broken-corr");

        BrewCalculationRow PrevCalc() =>
            new()
            {
                Id = prevCalcId,
                UserId = OwnerId,
                BrewPlanId = PlanId,
                PlanRevisionId = PlanRevisionId,
                BrewSessionId = SessionId,
                Scope = "ActualResult",
                PlanVersion = PlanConcurrencyVersion,
                SessionVersion = 5,
                EngineVersion = "1.0.0",
                EfficiencySource = "Unknown",
                MissingInputCodes = [],
                CreatedAt = BoilStartUtc,
            };

        // 1. OG changed to newOg, but previous ActualResult's oldOg input points to a missing/foreign CorrectionId -> InvalidData
        var uowChangedOg = CreateBaseUnitOfWork(
            session: MakeSession(boilStepId: null, currentCalculationId: prevCalcId)
        );
        uowChangedOg.RegisterTable([newOg.Selection]);
        uowChangedOg.RegisterTable([oldOg.Measurement, newOg.Measurement]);
        uowChangedOg.RegisterTable([oldOg.Revision, newOg.Revision]);
        uowChangedOg.RegisterTable([PrevCalc()]);
        uowChangedOg.RegisterTable([
            new CalculationMeasurementInputRow
            {
                Id = DeterministicGuid("c1-mi-1"),
                UserId = OwnerId,
                CalculationId = prevCalcId,
                BrewSessionId = SessionId,
                Role = "OG",
                MeasurementRevisionId = oldOg.Revision.Id,
                CorrectionId = brokenCorrId,
                CreatedAt = BoilStartUtc,
            },
        ]);
        var resChangedOg = await new BrewActualResultWriter(
            uowChangedOg,
            CreateRealCalculator()
        ).StageAsync(DefaultContext());
        Assert.False(resChangedOg.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, resChangedOg.Error!.Kind);
        Assert.Empty(uowChangedOg.AddedEntities);

        // 2. OG selection cleared completely, previous ActualResult's oldOg input points to missing correction -> InvalidData
        var uowClearedOg = CreateBaseUnitOfWork(
            session: MakeSession(boilStepId: null, currentCalculationId: prevCalcId)
        );
        uowClearedOg.RegisterTable([oldOg.Measurement]);
        uowClearedOg.RegisterTable([oldOg.Revision]);
        uowClearedOg.RegisterTable([PrevCalc()]);
        uowClearedOg.RegisterTable([
            new CalculationMeasurementInputRow
            {
                Id = DeterministicGuid("c1-mi-2"),
                UserId = OwnerId,
                CalculationId = prevCalcId,
                BrewSessionId = SessionId,
                Role = "OG",
                MeasurementRevisionId = oldOg.Revision.Id,
                CorrectionId = brokenCorrId,
                CreatedAt = BoilStartUtc,
            },
        ]);
        var resClearedOg = await new BrewActualResultWriter(
            uowClearedOg,
            CreateRealCalculator()
        ).StageAsync(DefaultContext());
        Assert.False(resClearedOg.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, resClearedOg.Error!.Kind);
        Assert.Empty(uowClearedOg.AddedEntities);

        // 3. Legacy Role=null with broken CorrectionId pointing to another revision -> InvalidData
        var uowNullRoleBadCorr = CreateBaseUnitOfWork(
            session: MakeSession(boilStepId: null, currentCalculationId: prevCalcId)
        );
        uowNullRoleBadCorr.RegisterTable([oldOg.Measurement]);
        uowNullRoleBadCorr.RegisterTable([oldOg.Revision]);
        uowNullRoleBadCorr.RegisterTable([PrevCalc()]);
        uowNullRoleBadCorr.RegisterTable([
            new CalculationMeasurementInputRow
            {
                Id = DeterministicGuid("c1-mi-3"),
                UserId = OwnerId,
                CalculationId = prevCalcId,
                BrewSessionId = SessionId,
                Role = null,
                MeasurementRevisionId = oldOg.Revision.Id,
                CorrectionId = brokenCorrId,
                CreatedAt = BoilStartUtc,
            },
        ]);
        uowNullRoleBadCorr.RegisterTable([
            new MeasurementCorrectionRow
            {
                Id = brokenCorrId,
                UserId = OwnerId,
                BrewSessionId = SessionId,
                MeasurementRevisionId = newOg.Revision.Id,
                FormulaKey = "hydrometer_temp_lyons",
                FormulaVersion = "1.0.0",
                State = "Calculated",
                CorrectedValue = 1.05000m,
                CorrectedUnit = "SG",
                CreatedAt = BoilStartUtc,
            },
        ]);
        var resNullRoleBadCorr = await new BrewActualResultWriter(
            uowNullRoleBadCorr,
            CreateRealCalculator()
        ).StageAsync(DefaultContext());
        Assert.False(resNullRoleBadCorr.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, resNullRoleBadCorr.Error!.Kind);
        Assert.Empty(uowNullRoleBadCorr.AddedEntities);

        // 4. Positive: legacy Role=null + CorrectionId=null AND valid historical oldOg when newOg is now selected -> succeeds!
        var validOldCorrId = DeterministicGuid("c1-valid-old-corr");
        var uowValidHist = CreateBaseUnitOfWork(
            session: MakeSession(boilStepId: null, currentCalculationId: prevCalcId)
        );
        var legacy = MakeVolumeMeasurement("PostBoilVolume", 20m, "L", "PostBoil");
        uowValidHist.RegisterTable([newOg.Selection]);
        uowValidHist.RegisterTable([oldOg.Measurement, newOg.Measurement, legacy.Measurement]);
        uowValidHist.RegisterTable([oldOg.Revision, newOg.Revision, legacy.Revision]);
        uowValidHist.RegisterTable([PrevCalc()]);
        uowValidHist.RegisterTable([
            new CalculationMeasurementInputRow
            {
                Id = DeterministicGuid("c1-mi-4a"),
                UserId = OwnerId,
                CalculationId = prevCalcId,
                BrewSessionId = SessionId,
                Role = "OG",
                MeasurementRevisionId = oldOg.Revision.Id,
                CorrectionId = validOldCorrId,
                CreatedAt = BoilStartUtc,
            },
            new CalculationMeasurementInputRow
            {
                Id = DeterministicGuid("c1-mi-4b"),
                UserId = OwnerId,
                CalculationId = prevCalcId,
                BrewSessionId = SessionId,
                Role = null,
                MeasurementRevisionId = legacy.Revision.Id,
                CorrectionId = null,
                CreatedAt = BoilStartUtc,
            },
        ]);
        uowValidHist.RegisterTable([
            new MeasurementCorrectionRow
            {
                Id = validOldCorrId,
                UserId = OwnerId,
                BrewSessionId = SessionId,
                MeasurementRevisionId = oldOg.Revision.Id,
                FormulaKey = "hydrometer_temp_lyons",
                FormulaVersion = "1.0.0",
                State = "Calculated",
                CorrectedValue = 1.05000m,
                CorrectedUnit = "SG",
                CreatedAt = BoilStartUtc,
            },
        ]);
        var resValidHist = await new BrewActualResultWriter(
            uowValidHist,
            CreateRealCalculator()
        ).StageAsync(DefaultContext());
        Assert.True(resValidHist.IsSuccess);
        Assert.Single(uowValidHist.AddedEntities.OfType<BrewCalculationRow>());
    }
}
