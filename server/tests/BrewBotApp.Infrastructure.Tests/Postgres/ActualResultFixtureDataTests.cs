using BrewBotApp.TestSupport.Fixtures.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ActualResultFixtureDataTests
{
    [Fact]
    public void Historical_result_without_an_og_input_does_not_borrow_the_current_og()
    {
        var snapshot = ActualResultFixtureData
            .CreateCalculations()
            .Single(row => row.Id == ActualResultFixtureIds.CalcHistoricalChanged);
        var inputs = ActualResultFixtureData
            .CreateCalculationMeasurementInputs()
            .Where(input => input.CalculationId == snapshot.Id)
            .ToList();
        Assert.Contains(inputs, input => input.Role == "FG");
        Assert.DoesNotContain(inputs, input => input.Role == "OG");
        Assert.Null(snapshot.AbvPercent);
        Assert.Contains("OG_MISSING", snapshot.MissingInputCodes);
        Assert.Contains("POST_BOIL_VOLUME_MISSING", snapshot.MissingInputCodes);
    }

    [Fact]
    public void No_calculation_references_a_future_session_version()
    {
        var sessions = ActualResultFixtureData.CreateBrewSessions().ToDictionary(row => row.Id);
        foreach (var calculation in ActualResultFixtureData.CreateCalculations())
        {
            if (calculation.BrewSessionId is Guid sessionId)
            {
                Assert.NotNull(calculation.SessionVersion);
                Assert.InRange(
                    calculation.SessionVersion.Value,
                    1L,
                    sessions[sessionId].ConcurrencyVersion
                );
            }
        }
    }

    [Fact]
    public void Third_synthetic_owner_is_distinct_from_existing_owners_and_provides_full_fk_graph()
    {
        var users = ActualResultFixtureData.CreateUsers();
        var ownerC = Assert.Single(users);
        Assert.Equal(ActualResultFixtureIds.OwnerC, ownerC.Id);
        Assert.NotEqual(ReadFixtureIds.OwnerA, ownerC.Id);
        Assert.NotEqual(ReadFixtureIds.OwnerB, ownerC.Id);
        Assert.False(ownerC.IsAdmin);

        var operations = ActualResultFixtureData.CreateOperations();
        Assert.NotEmpty(operations);
        Assert.All(operations, op => Assert.Equal(ownerC.Id, op.UserId));
        var opIds = operations.Select(op => op.Id).ToHashSet();

        var recipes = ActualResultFixtureData.CreateRecipes();
        var recipeVersions = ActualResultFixtureData.CreateRecipeVersions();
        var plans = ActualResultFixtureData.CreateBrewPlans();
        var planRevisions = ActualResultFixtureData.CreateBrewPlanRevisions();
        var planSteps = ActualResultFixtureData.CreateBrewPlanSteps();
        var sessions = ActualResultFixtureData.CreateBrewSessions();
        var sessionSteps = ActualResultFixtureData.CreateBrewSessionSteps();
        var usages = ActualResultFixtureData.CreateUsages();
        var usageRevisions = ActualResultFixtureData.CreateUsageRevisions();
        var measurements = ActualResultFixtureData.CreateMeasurements();
        var measurementRevisions = ActualResultFixtureData.CreateMeasurementRevisions();
        var corrections = ActualResultFixtureData.CreateMeasurementCorrections();
        var selections = ActualResultFixtureData.CreateMeasurementSelections();
        var calculations = ActualResultFixtureData.CreateCalculations();
        var calcMeasurementInputs = ActualResultFixtureData.CreateCalculationMeasurementInputs();
        var calcUsageInputs = ActualResultFixtureData.CreateCalculationUsageInputs();

        Assert.Single(recipes);
        Assert.Single(recipeVersions);
        Assert.Equal(4, plans.Count);
        Assert.Equal(4, planRevisions.Count);
        Assert.NotEmpty(planSteps);
        Assert.Equal(4, sessions.Count);
        Assert.True(sessionSteps.Count >= 2);
        Assert.Single(usages);
        Assert.Single(usageRevisions);
        Assert.Equal(6, measurements.Count);
        Assert.Equal(7, measurementRevisions.Count);
        Assert.Equal(6, corrections.Count);
        Assert.Equal(4, selections.Count);
        Assert.Equal(7, calculations.Count);
        Assert.Equal(7, calcMeasurementInputs.Count);
        Assert.Single(calcUsageInputs);

        var revById = planRevisions.ToDictionary(r => r.Id);
        foreach (var plan in plans)
        {
            Assert.Equal(ownerC.Id, plan.UserId);
            Assert.NotNull(plan.FrozenRevisionId);
            Assert.NotNull(plan.FrozenAt);
            Assert.Equal(plan.CurrentRevisionId, plan.FrozenRevisionId);
            Assert.True(revById.ContainsKey(plan.CurrentRevisionId));
        }

        var planById = plans.ToDictionary(p => p.Id);
        var stepById = sessionSteps.ToDictionary(s => s.Id);
        var calcById = calculations.ToDictionary(c => c.Id);
        foreach (var session in sessions)
        {
            Assert.Equal(ownerC.Id, session.UserId);
            var plan = planById[session.BrewPlanId];
            Assert.Equal(plan.FrozenRevisionId, session.PlanRevisionId);
            if (session.BoilStepId.HasValue)
            {
                var step = stepById[session.BoilStepId.Value];
                Assert.Equal(session.Id, step.BrewSessionId);
                Assert.Equal(ownerC.Id, step.UserId);
            }
            if (session.CurrentCalculationId.HasValue)
            {
                var calc = calcById[session.CurrentCalculationId.Value];
                Assert.Equal(session.Id, calc.BrewSessionId);
                Assert.Equal(ownerC.Id, calc.UserId);
            }
        }

        var measById = measurements.ToDictionary(m => m.Id);
        var measRevById = measurementRevisions.ToDictionary(r => r.Id);
        var corrById = corrections.ToDictionary(c => c.Id);
        foreach (var rev in measurementRevisions)
        {
            Assert.Contains(rev.OperationId, opIds);
            Assert.Equal(measById[rev.MeasurementId].BrewSessionId, rev.BrewSessionId);
        }

        foreach (var input in calcMeasurementInputs)
        {
            var calc = calcById[input.CalculationId];
            Assert.Equal(calc.BrewSessionId, input.BrewSessionId);
            var rev = measRevById[input.MeasurementRevisionId];
            Assert.Equal(input.BrewSessionId, rev.BrewSessionId);
            if (input.CorrectionId.HasValue)
            {
                var corr = corrById[input.CorrectionId.Value];
                Assert.Equal(input.MeasurementRevisionId, corr.MeasurementRevisionId);
            }
        }

        var usageRevById = usageRevisions.ToDictionary(r => r.Id);
        foreach (var input in calcUsageInputs)
        {
            var calc = calcById[input.CalculationId];
            Assert.Equal(calc.BrewSessionId, input.BrewSessionId);
            var rev = usageRevById[input.UsageRevisionId];
            Assert.Equal(input.BrewSessionId, rev.BrewSessionId);
        }
    }

    [Fact]
    public void Main_session_covers_tied_created_at_pointer_forecast_plan_legacy_historical_and_full_8c_example()
    {
        var sessions = ActualResultFixtureData.CreateBrewSessions();
        var sessionSteps = ActualResultFixtureData.CreateBrewSessionSteps();
        var selections = ActualResultFixtureData.CreateMeasurementSelections();
        var measurements = ActualResultFixtureData.CreateMeasurements();
        var revisions = ActualResultFixtureData.CreateMeasurementRevisions();
        var usageRevisions = ActualResultFixtureData.CreateUsageRevisions();
        var calculations = ActualResultFixtureData.CreateCalculations();
        var measurementInputs = ActualResultFixtureData.CreateCalculationMeasurementInputs();
        var usageInputs = ActualResultFixtureData.CreateCalculationUsageInputs();

        var mainSession = sessions.Single(s => s.Id == ActualResultFixtureIds.MainSession);
        Assert.Equal(
            ActualResultFixtureIds.CalcCurrentActualResult,
            mainSession.CurrentCalculationId
        );
        Assert.NotNull(mainSession.BoilStepId);

        var mainActualResults = calculations
            .Where(c => c.BrewSessionId == mainSession.Id && c.Scope == "ActualResult")
            .ToArray();
        Assert.Equal(3, mainActualResults.Length);

        var legacy = calculations.Single(c => c.Id == ActualResultFixtureIds.CalcLegacyUnlabelled);
        var historical = calculations.Single(c =>
            c.Id == ActualResultFixtureIds.CalcHistoricalChanged
        );
        var current = calculations.Single(c =>
            c.Id == ActualResultFixtureIds.CalcCurrentActualResult
        );
        var forecast = calculations.Single(c =>
            c.Id == ActualResultFixtureIds.CalcLaterActualForecast
        );
        var planScope = calculations.Single(c => c.Id == ActualResultFixtureIds.CalcPlanScope);

        // Tied CreatedAt with distinct Ids for deterministic pagination
        Assert.Equal(legacy.CreatedAt, historical.CreatedAt);
        Assert.NotEqual(legacy.Id, historical.Id);

        // Later ActualForecast is outside ActualResult history and does not hijack CurrentCalculationId
        Assert.Equal("ActualForecast", forecast.Scope);
        Assert.Equal(mainSession.Id, forecast.BrewSessionId);
        Assert.True(forecast.CreatedAt > current.CreatedAt);
        Assert.Null(forecast.BoilStepId);

        // Plan scope has no session
        Assert.Equal("Plan", planScope.Scope);
        Assert.Null(planScope.BrewSessionId);
        Assert.Null(planScope.SessionVersion);
        Assert.Null(planScope.BoilStepId);

        // Legacy result has null boil snapshot, unavailable metric with reason code, and null-role input
        // pointing to pre-existing RevOg1 whose measurement currently has explicit OG selection
        Assert.Null(legacy.BoilStepId);
        Assert.Null(legacy.Ibu);
        Assert.NotEmpty(legacy.MissingInputCodes);
        var legacyInput = Assert.Single(measurementInputs, i => i.CalculationId == legacy.Id);
        Assert.Null(legacyInput.Role);
        Assert.Null(legacyInput.CorrectionId);
        Assert.Equal(ActualResultFixtureIds.RevOg1, legacyInput.MeasurementRevisionId);
        var legacyRev = revisions.Single(r => r.Id == legacyInput.MeasurementRevisionId);
        Assert.True(legacyRev.CreatedAt < legacy.CreatedAt);
        var currentOgSelection = selections.Single(s => s.Role == "OG");
        Assert.Equal(legacyRev.MeasurementId, currentOgSelection.MeasurementId);
        Assert.NotEqual(currentOgSelection.Role, legacyInput.Role);

        // Historical result differs from current step version/end time and current selection/revision
        // StepHistoricalBoil v2 edit timestamp is separated from edited ActualEndAt (11:20) and falls in (11:30, 11:45)
        Assert.NotNull(historical.BoilStepId);
        Assert.NotEqual(mainSession.BoilStepId, historical.BoilStepId);
        var historicalStep = sessionSteps.Single(s => s.Id == historical.BoilStepId);
        Assert.Equal(1L, historical.BoilStepVersion);
        Assert.Equal(2L, historicalStep.ConcurrencyVersion);
        Assert.NotEqual(historicalStep.ConcurrencyVersion, historical.BoilStepVersion);
        Assert.Equal(
            new DateTimeOffset(2026, 12, 15, 11, 0, 0, TimeSpan.Zero),
            historical.BoilEndedAt
        );
        Assert.Equal(
            new DateTimeOffset(2026, 12, 15, 11, 20, 0, TimeSpan.Zero),
            historicalStep.ActualEndAt
        );
        Assert.NotEqual(historicalStep.ActualEndAt, historicalStep.UpdatedAt);
        Assert.True(historicalStep.UpdatedAt > historical.CreatedAt);
        Assert.True(historicalStep.UpdatedAt < current.CreatedAt);

        var currentPreBoilSelection = selections.Single(s => s.Role == "PreBoilGravity");
        var historicalPreBoilInput = measurementInputs.Single(i =>
            i.CalculationId == historical.Id && i.Role == "PreBoilGravity"
        );
        var historicalPreBoilRev = revisions.Single(r =>
            r.Id == historicalPreBoilInput.MeasurementRevisionId
        );
        Assert.NotEqual(currentPreBoilSelection.MeasurementId, historicalPreBoilRev.MeasurementId);

        // Full 8C example: 5.32% ABV, 41.52 IBU, 20000 ml, separate OG & PreBoilGravity IDs, 30g 12% AA hop at 10:10 in 10:00-11:10 boil
        Assert.Equal(5.32m, current.AbvPercent);
        Assert.Equal(41.52m, current.Ibu);
        Assert.Equal(20000m, current.PostBoilMl);
        Assert.Equal("asbc_balling_abv", current.AbvMethod);
        Assert.Equal("tinseth_ibu", current.IbuMethod);
        Assert.Equal(
            new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero),
            current.BoilStartedAt
        );
        Assert.Equal(
            new DateTimeOffset(2026, 12, 15, 11, 10, 0, TimeSpan.Zero),
            current.BoilEndedAt
        );

        var currentStep = sessionSteps.Single(s => s.Id == current.BoilStepId);
        Assert.NotEqual(currentStep.EstimatedEndAt, current.BoilEndedAt);

        var currentInputs = measurementInputs.Where(i => i.CalculationId == current.Id).ToArray();
        Assert.Equal(4, currentInputs.Length);
        var ogInput = currentInputs.Single(i => i.Role == "OG");
        var fgInput = currentInputs.Single(i => i.Role == "FG");
        var preBoilInput = currentInputs.Single(i => i.Role == "PreBoilGravity");
        var postBoilVolInput = currentInputs.Single(i => i.Role == "PostBoilVolume");

        var ogRev = revisions.Single(r => r.Id == ogInput.MeasurementRevisionId);
        var fgRev = revisions.Single(r => r.Id == fgInput.MeasurementRevisionId);
        var preBoilRev = revisions.Single(r => r.Id == preBoilInput.MeasurementRevisionId);
        var postBoilVolRev = revisions.Single(r => r.Id == postBoilVolInput.MeasurementRevisionId);

        Assert.NotEqual(ogRev.MeasurementId, preBoilRev.MeasurementId);
        Assert.Equal(1.050m, ogRev.RawValue);
        Assert.Equal("SG", ogRev.RawUnit);
        Assert.Equal(1.010m, fgRev.RawValue);
        Assert.Equal("SG", fgRev.RawUnit);
        Assert.Equal(1.050m, preBoilRev.RawValue);
        Assert.Equal("SG", preBoilRev.RawUnit);
        Assert.Equal(20m, postBoilVolRev.RawValue);
        Assert.Equal("L", postBoilVolRev.RawUnit);

        var hopUsageInput = Assert.Single(usageInputs, u => u.CalculationId == current.Id);
        var hopRev = usageRevisions.Single(r => r.Id == hopUsageInput.UsageRevisionId);
        Assert.Equal(30m, hopRev.Amount);
        Assert.Equal("g", hopRev.Unit);
        Assert.Equal("WholeLeaf", hopRev.Form);
        Assert.Equal(12m, hopRev.AlphaAcidPercent);
        Assert.Equal(12m, hopUsageInput.EffectiveAlphaAcidPercent);
        Assert.Equal("Snapshot", hopUsageInput.EffectiveAlphaAcidPercentSource);
        Assert.Equal(new DateTimeOffset(2026, 12, 15, 10, 10, 0, TimeSpan.Zero), hopRev.OccurredAt);

        // Empty-history, cancelled, and archived sessions exist
        var emptySession = sessions.Single(s => s.Id == ActualResultFixtureIds.EmptyHistorySession);
        Assert.DoesNotContain(calculations, c => c.BrewSessionId == emptySession.Id);

        var cancelledSession = sessions.Single(s =>
            s.Id == ActualResultFixtureIds.CancelledSession
        );
        Assert.Equal("Cancelled", cancelledSession.Status);
        Assert.NotNull(cancelledSession.CancelledAt);
        Assert.Contains(
            calculations,
            c =>
                c.Id == ActualResultFixtureIds.CalcCancelledSession
                && c.BrewSessionId == cancelledSession.Id
        );

        var archivedSession = sessions.Single(s => s.Id == ActualResultFixtureIds.ArchivedSession);
        Assert.Equal("Completed", archivedSession.Status);
        Assert.NotNull(archivedSession.ArchivedAt);
        Assert.Contains(
            calculations,
            c =>
                c.Id == ActualResultFixtureIds.CalcArchivedSession
                && c.BrewSessionId == archivedSession.Id
        );

        Assert.Equal(6, measurements.Select(m => m.Id).Distinct().Count());
    }
}
