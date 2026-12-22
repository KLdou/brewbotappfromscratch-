using BrewBotApp.Application.BrewMeasurements.Models.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class BrewActualResultCurrentReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private static readonly DateTimeOffset tBoilStart = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset tHopAdd = new(2026, 12, 15, 10, 10, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset tActualBoilEnd = new(
        2026,
        12,
        15,
        11,
        10,
        0,
        TimeSpan.Zero
    );
    private static readonly DateTimeOffset tCurrentCalc = new(
        2026,
        12,
        15,
        11,
        45,
        0,
        TimeSpan.Zero
    );
    private static readonly Guid missingSessionId = Guid.Parse(
        "00000044-0000-0000-0000-000000000099"
    );

    private readonly PersistentGetFixture fixture = fixture;

    [Fact, Trait("GetScenario", "actualresults.current")]
    public async Task OwnerC_MainSession_returns_CalcCurrentActualResult_despite_later_forecast_with_exact_metrics_boil_and_inputs()
    {
        Assert.True(
            ActualResultFixtureIdentity.IsVerifiedActualResultsProfile(this.fixture.Identity)
        );

        var queries = this.fixture.BrewActualResultQueriesFor(
            ActualResultFixtureIds.OwnerC,
            out var recorder,
            out var context
        );

        var result = await queries.GetCurrentAsync(
            new BrewActualResultCurrentQuery(ActualResultFixtureIds.MainSession)
        );

        Assert.True(result.IsSuccess);
        Assert.Equal(ActualResultFixtureIds.MainSession, result.Value!.BrewSessionId);
        Assert.NotNull(result.Value.Result);
        var details = result.Value.Result!;

        Assert.Equal(ActualResultFixtureIds.CalcCurrentActualResult, details.CalculationId);
        Assert.Equal(ActualResultFixtureIds.MainSession, details.BrewSessionId);
        Assert.Equal(ActualResultFixtureIds.MainPlan, details.BrewPlanId);
        Assert.Equal(ActualResultFixtureIds.MainPlanRevision, details.PlanRevisionId);
        Assert.Equal(1, details.PlanVersion);
        Assert.Equal(3, details.SessionVersion);
        Assert.Null(details.CalculationPolicyId);
        Assert.True(details.IsCurrent);
        Assert.Equal(tCurrentCalc, details.CreatedAt);
        Assert.Equal("1.0.0", details.EngineVersion);

        Assert.Equal(5.32m, details.AbvPercent);
        Assert.Equal("asbc_balling_abv", details.AbvMethod);
        Assert.Equal("1.0.0", details.AbvFormulaVersion);
        Assert.Equal(41.52m, details.Ibu);
        Assert.Equal("tinseth_ibu", details.IbuMethod);
        Assert.Equal("1.0.0", details.IbuFormulaVersion);
        Assert.Null(details.ColorEbc);
        Assert.Equal(12.39m, details.OgBrix);
        Assert.Equal(2.56m, details.FgBrix);
        Assert.Null(details.PreBoilMl);
        Assert.Equal(20000m, details.PostBoilMl);
        Assert.Null(details.IntoFermenterMl);
        Assert.Null(details.PackagedMl);
        Assert.Null(details.PredictedIntoFermenterMl);
        Assert.Null(details.EffectiveEfficiencyPercent);
        Assert.Null(details.EffectiveEfficiencyBasis);
        Assert.Equal("Unknown", details.EfficiencySource);
        Assert.Empty(details.MissingInputCodes);

        // Exact actual boil bounds 10:00–11:10 UTC (not from hop add 10:10, not edited 11:20, not planned 11:30)
        Assert.Equal(ActualResultFixtureIds.StepCurrentBoil, details.BoilStepId);
        Assert.Equal(1, details.BoilStepVersion);
        Assert.Equal("Completed", details.BoilStepStatus);
        Assert.Equal(tBoilStart, details.BoilStartedAt);
        Assert.Equal(tActualBoilEnd, details.BoilEndedAt);

        // 4 measurement inputs ordered stably by Id, distinct OG vs PreBoilGravity
        Assert.Equal(4, details.MeasurementInputs.Count);
        Assert.Equal(
            [
                ActualResultFixtureIds.CalcInputCurrentOg,
                ActualResultFixtureIds.CalcInputCurrentFg,
                ActualResultFixtureIds.CalcInputCurrentPreBoil,
                ActualResultFixtureIds.CalcInputCurrentPostBoilVol,
            ],
            details.MeasurementInputs.Select(m => m.InputId)
        );

        var og = details.MeasurementInputs[0];
        Assert.Equal("OG", og.Role);
        Assert.Equal(ActualResultFixtureIds.MeasOg, og.MeasurementId);
        Assert.Equal(ActualResultFixtureIds.RevOg1, og.MeasurementRevisionId);
        Assert.Equal(1.050m, og.RawValue);
        Assert.Equal("SG", og.RawUnit);
        Assert.NotNull(og.Correction);
        Assert.Equal(ActualResultFixtureIds.CorrOg1, og.Correction!.CorrectionId);
        Assert.Equal("hydrometer_temp_lyons", og.Correction.FormulaKey);
        Assert.Equal("1.0.0", og.Correction.FormulaVersion);
        Assert.Equal(1.050m, og.Correction.CorrectedValue);
        Assert.Equal("SG", og.Correction.CorrectedUnit);

        var fg = details.MeasurementInputs[1];
        Assert.Equal("FG", fg.Role);
        Assert.Equal(ActualResultFixtureIds.RevFg2, fg.MeasurementRevisionId);
        Assert.Equal(1.010m, fg.RawValue);
        Assert.Equal(ActualResultFixtureIds.CorrFg2, fg.Correction!.CorrectionId);
        Assert.Equal(1.010m, fg.Correction.CorrectedValue);

        var preBoil = details.MeasurementInputs[2];
        Assert.Equal("PreBoilGravity", preBoil.Role);
        Assert.NotEqual(og.MeasurementId, preBoil.MeasurementId);
        Assert.Equal(ActualResultFixtureIds.MeasPreBoilGravity, preBoil.MeasurementId);
        Assert.Equal(ActualResultFixtureIds.RevPreBoil1, preBoil.MeasurementRevisionId);
        Assert.Equal(1.050m, preBoil.RawValue);
        Assert.Equal(ActualResultFixtureIds.CorrPreBoil1, preBoil.Correction!.CorrectionId);

        var postBoilVol = details.MeasurementInputs[3];
        Assert.Equal("PostBoilVolume", postBoilVol.Role);
        Assert.Equal(ActualResultFixtureIds.RevPostBoilVol1, postBoilVol.MeasurementRevisionId);
        Assert.Equal(20m, postBoilVol.RawValue);
        Assert.Equal("L", postBoilVol.RawUnit);
        Assert.Equal(ActualResultFixtureIds.CorrPostBoilVol1, postBoilVol.Correction!.CorrectionId);
        Assert.Equal("unit_conversion_volume", postBoilVol.Correction.FormulaKey);
        Assert.Equal("1.0.0", postBoilVol.Correction.FormulaVersion);
        Assert.Equal(20000m, postBoilVol.Correction.CorrectedValue);
        Assert.Equal("ml", postBoilVol.Correction.CorrectedUnit);

        // Hop usage input
        var hop = Assert.Single(details.UsageInputs);
        Assert.Equal(ActualResultFixtureIds.CalcUsageInputCurrentHop, hop.InputId);
        Assert.Equal(ActualResultFixtureIds.HopUsage, hop.UsageId);
        Assert.Equal(ActualResultFixtureIds.HopUsageRev1, hop.UsageRevisionId);
        Assert.Equal(1, hop.RevisionNumber);
        Assert.Equal("Whole Leaf Bittering Hop", hop.OriginalName);
        Assert.Equal(ReadFixtureIds.MagnumHop, hop.CanonicalAtUseId);
        Assert.Equal(ReadFixtureIds.MagnumHop, hop.CanonicalAtCalculationId);
        Assert.Equal(30m, hop.Amount);
        Assert.Equal("g", hop.Unit);
        Assert.Equal("Hop", hop.IngredientKind);
        Assert.Equal("WholeLeaf", hop.Form);
        Assert.Equal(12m, hop.AlphaAcidPercent);
        Assert.Equal(tHopAdd, hop.OccurredAt);
        Assert.Equal(12m, hop.EffectiveAlphaAcidPercent);
        Assert.Equal("Snapshot", hop.EffectiveAlphaAcidPercentSource);

        Assert.InRange(recorder.SelectCount, 1, 4);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact, Trait("GetScenario", "actualresults.current")]
    public async Task OwnerC_EmptyHistory_Cancelled_and_Archived_sessions_follow_visibility_and_null_pointer_rules()
    {
        Assert.True(
            ActualResultFixtureIdentity.IsVerifiedActualResultsProfile(this.fixture.Identity)
        );

        var queries = this.fixture.BrewActualResultQueriesFor(
            ActualResultFixtureIds.OwnerC,
            out var recorder,
            out var context
        );

        var emptyRes = await queries.GetCurrentAsync(
            new BrewActualResultCurrentQuery(ActualResultFixtureIds.EmptyHistorySession)
        );
        Assert.True(emptyRes.IsSuccess);
        Assert.Equal(ActualResultFixtureIds.EmptyHistorySession, emptyRes.Value!.BrewSessionId);
        Assert.Null(emptyRes.Value.Result);
        Assert.Equal(1, recorder.SelectCount);

        recorder.Reset();
        var cancelledRes = await queries.GetCurrentAsync(
            new BrewActualResultCurrentQuery(ActualResultFixtureIds.CancelledSession)
        );
        Assert.True(cancelledRes.IsSuccess);
        Assert.NotNull(cancelledRes.Value!.Result);
        Assert.Equal(
            ActualResultFixtureIds.CalcCancelledSession,
            cancelledRes.Value.Result!.CalculationId
        );
        Assert.True(cancelledRes.Value.Result.IsCurrent);
        Assert.Equal(["SESSION_CANCELLED_INCOMPLETE"], cancelledRes.Value.Result.MissingInputCodes);
        Assert.Empty(cancelledRes.Value.Result.MeasurementInputs);
        Assert.Empty(cancelledRes.Value.Result.UsageInputs);

        recorder.Reset();
        var archivedHidden = await queries.GetCurrentAsync(
            new BrewActualResultCurrentQuery(ActualResultFixtureIds.ArchivedSession)
        );
        Assert.Equal(new QueryError(QueryFailureKind.NotFound), archivedHidden.Error);
        Assert.Equal(1, recorder.SelectCount);

        recorder.Reset();
        var archivedVisible = await queries.GetCurrentAsync(
            new BrewActualResultCurrentQuery(
                ActualResultFixtureIds.ArchivedSession,
                IncludeArchived: true
            )
        );
        Assert.True(archivedVisible.IsSuccess);
        Assert.Equal(
            ActualResultFixtureIds.CalcArchivedSession,
            archivedVisible.Value!.Result!.CalculationId
        );
        Assert.Equal(["ARCHIVED_PARTIAL"], archivedVisible.Value.Result.MissingInputCodes);

        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact, Trait("GetScenario", "actualresults.current")]
    public async Task Foreign_owner_missing_session_and_invalid_inputs_execute_no_leaks_or_sql()
    {
        Assert.True(
            ActualResultFixtureIdentity.IsVerifiedActualResultsProfile(this.fixture.Identity)
        );

        var foreignQueries = this.fixture.BrewActualResultQueriesFor(
            ReadFixtureIds.OwnerA,
            out var foreignRecorder,
            out var foreignContext
        );
        var foreignRes = await foreignQueries.GetCurrentAsync(
            new BrewActualResultCurrentQuery(ActualResultFixtureIds.MainSession)
        );
        Assert.Equal(new QueryError(QueryFailureKind.NotFound), foreignRes.Error);
        Assert.Equal(1, foreignRecorder.SelectCount);
        foreignRecorder.AssertZeroMutations();
        Assert.Empty(foreignContext.ChangeTracker.Entries());

        var ownerQueries = this.fixture.BrewActualResultQueriesFor(
            ActualResultFixtureIds.OwnerC,
            out var recorder,
            out _
        );
        var missingRes = await ownerQueries.GetCurrentAsync(
            new BrewActualResultCurrentQuery(missingSessionId)
        );
        Assert.Equal(new QueryError(QueryFailureKind.NotFound), missingRes.Error);
        Assert.Equal(1, recorder.SelectCount);

        recorder.Reset();
        var invalidRes = await ownerQueries.GetCurrentAsync(
            new BrewActualResultCurrentQuery(Guid.Empty)
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "BrewSessionId"),
            invalidRes.Error
        );
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            ownerQueries.GetCurrentAsync(
                new BrewActualResultCurrentQuery(ActualResultFixtureIds.MainSession),
                cts.Token
            )
        );
        Assert.Equal(0, recorder.SelectCount);

        var unauthQueries = this.fixture.BrewActualResultQueriesFor(
            Guid.Empty,
            out var unauthRecorder,
            out _
        );
        var unauthRes = await unauthQueries.GetCurrentAsync(
            new BrewActualResultCurrentQuery(ActualResultFixtureIds.MainSession)
        );
        Assert.Equal(new QueryError(QueryFailureKind.AuthenticationRequired), unauthRes.Error);
        Assert.Equal(0, unauthRecorder.SelectCount);
    }
}
