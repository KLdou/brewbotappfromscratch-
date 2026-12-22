using BrewBotApp.Application.BrewMeasurements.Models.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class BrewActualResultDetailsReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private static readonly DateTimeOffset tBoilStart = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset tHistoricalBoilEnd = new(
        2026,
        12,
        15,
        11,
        0,
        0,
        TimeSpan.Zero
    );

    private readonly PersistentGetFixture fixture = fixture;

    [Fact, Trait("GetScenario", "actualresults.details")]
    public async Task OwnerC_MainSession_current_and_historical_changed_preserve_exact_snapshots_raw_vs_corrected_and_boil_bounds()
    {
        Assert.True(
            ActualResultFixtureIdentity.IsVerifiedActualResultsProfile(this.fixture.Identity)
        );

        var queries = this.fixture.BrewActualResultQueriesFor(
            ActualResultFixtureIds.OwnerC,
            out var recorder,
            out var context
        );

        var currentViaCurrent = await queries.GetCurrentAsync(
            new BrewActualResultCurrentQuery(ActualResultFixtureIds.MainSession)
        );
        recorder.Reset();
        var currentViaDetails = await queries.GetDetailsAsync(
            new BrewActualResultDetailsQuery(
                ActualResultFixtureIds.MainSession,
                ActualResultFixtureIds.CalcCurrentActualResult
            )
        );

        Assert.True(currentViaCurrent.IsSuccess);
        Assert.True(currentViaDetails.IsSuccess);
        Assert.Equal(
            currentViaCurrent.Value!.Result!.CalculationId,
            currentViaDetails.Value!.CalculationId
        );
        Assert.Equal(currentViaCurrent.Value.Result.AbvPercent, currentViaDetails.Value.AbvPercent);
        Assert.Equal(currentViaCurrent.Value.Result.Ibu, currentViaDetails.Value.Ibu);
        Assert.Equal(
            currentViaCurrent.Value.Result.BoilEndedAt,
            currentViaDetails.Value.BoilEndedAt
        );
        Assert.Equal(
            currentViaCurrent.Value.Result.MeasurementInputs.Count,
            currentViaDetails.Value.MeasurementInputs.Count
        );
        Assert.Equal(
            currentViaCurrent.Value.Result.UsageInputs.Count,
            currentViaDetails.Value.UsageInputs.Count
        );
        Assert.InRange(recorder.SelectCount, 1, 3);

        // Historical changed snapshot: 10:00–11:00 UTC (NOT edited 11:20 or planned 11:30), RevFg1/CorrFg1 (1.014 SG), RevOldPreBoil1/CorrOldPreBoil1 (1.044 SG)
        recorder.Reset();
        var historical = await queries.GetDetailsAsync(
            new BrewActualResultDetailsQuery(
                ActualResultFixtureIds.MainSession,
                ActualResultFixtureIds.CalcHistoricalChanged
            )
        );
        Assert.True(historical.IsSuccess);
        var hist = historical.Value!;
        Assert.Equal(ActualResultFixtureIds.CalcHistoricalChanged, hist.CalculationId);
        Assert.False(hist.IsCurrent);
        Assert.Equal(2, hist.SessionVersion);
        Assert.Equal(ActualResultFixtureIds.StepHistoricalBoil, hist.BoilStepId);
        Assert.Equal(1, hist.BoilStepVersion);
        Assert.Equal("Completed", hist.BoilStepStatus);
        Assert.Equal(tBoilStart, hist.BoilStartedAt);
        Assert.Equal(tHistoricalBoilEnd, hist.BoilEndedAt);
        Assert.Equal(["OG_MISSING", "POST_BOIL_VOLUME_MISSING"], hist.MissingInputCodes);
        Assert.Empty(hist.UsageInputs);

        Assert.Equal(2, hist.MeasurementInputs.Count);
        Assert.Equal(
            [
                ActualResultFixtureIds.CalcInputHistoricalFg,
                ActualResultFixtureIds.CalcInputHistoricalPreBoil,
            ],
            hist.MeasurementInputs.Select(m => m.InputId)
        );

        var histFg = hist.MeasurementInputs[0];
        Assert.Equal("FG", histFg.Role);
        Assert.Equal(ActualResultFixtureIds.RevFg1, histFg.MeasurementRevisionId);
        Assert.Equal(1, histFg.RevisionNumber);
        Assert.Equal(1.014m, histFg.RawValue);
        Assert.Equal("SG", histFg.RawUnit);
        Assert.NotNull(histFg.Correction);
        Assert.Equal(ActualResultFixtureIds.CorrFg1, histFg.Correction!.CorrectionId);
        Assert.Equal("hydrometer_temp_lyons", histFg.Correction.FormulaKey);
        Assert.Equal("1.0.0", histFg.Correction.FormulaVersion);
        Assert.Equal(1.014m, histFg.Correction.CorrectedValue);
        Assert.Equal("SG", histFg.Correction.CorrectedUnit);

        var histPreBoil = hist.MeasurementInputs[1];
        Assert.Equal("PreBoilGravity", histPreBoil.Role);
        Assert.Equal(ActualResultFixtureIds.MeasOldPreBoilGravity, histPreBoil.MeasurementId);
        Assert.Equal(ActualResultFixtureIds.RevOldPreBoil1, histPreBoil.MeasurementRevisionId);
        Assert.Equal(1.044m, histPreBoil.RawValue);
        Assert.Equal("SG", histPreBoil.RawUnit);
        Assert.NotNull(histPreBoil.Correction);
        Assert.Equal(ActualResultFixtureIds.CorrOldPreBoil1, histPreBoil.Correction!.CorrectionId);
        Assert.Equal("hydrometer_temp_lyons", histPreBoil.Correction.FormulaKey);
        Assert.Equal("1.0.0", histPreBoil.Correction.FormulaVersion);
        Assert.Equal(1.044m, histPreBoil.Correction.CorrectedValue);
        Assert.Equal("SG", histPreBoil.Correction.CorrectedUnit);

        Assert.InRange(recorder.SelectCount, 1, 3);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact, Trait("GetScenario", "actualresults.details")]
    public async Task OwnerC_MainSession_legacy_unlabelled_preserves_null_role_correction_and_boil_with_missing_codes()
    {
        Assert.True(
            ActualResultFixtureIdentity.IsVerifiedActualResultsProfile(this.fixture.Identity)
        );

        var queries = this.fixture.BrewActualResultQueriesFor(
            ActualResultFixtureIds.OwnerC,
            out var recorder,
            out var context
        );

        var res = await queries.GetDetailsAsync(
            new BrewActualResultDetailsQuery(
                ActualResultFixtureIds.MainSession,
                ActualResultFixtureIds.CalcLegacyUnlabelled
            )
        );

        Assert.True(res.IsSuccess);
        var legacy = res.Value!;
        Assert.Equal(ActualResultFixtureIds.CalcLegacyUnlabelled, legacy.CalculationId);
        Assert.False(legacy.IsCurrent);
        Assert.Null(legacy.BoilStepId);
        Assert.Null(legacy.BoilStepVersion);
        Assert.Null(legacy.BoilStepStatus);
        Assert.Null(legacy.BoilStartedAt);
        Assert.Null(legacy.BoilEndedAt);
        Assert.Equal(["BOIL_STEP_MISSING", "FG_MISSING"], legacy.MissingInputCodes);
        Assert.Empty(legacy.UsageInputs);

        var input = Assert.Single(legacy.MeasurementInputs);
        Assert.Equal(ActualResultFixtureIds.CalcInputLegacyNullRole, input.InputId);
        Assert.Null(input.Role);
        Assert.Equal(ActualResultFixtureIds.RevOg1, input.MeasurementRevisionId);
        Assert.Null(input.Correction);

        Assert.InRange(recorder.SelectCount, 1, 3);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact, Trait("GetScenario", "actualresults.details")]
    public async Task OwnerC_Cancelled_Archived_wrong_session_scope_and_foreign_owner_return_exact_results_or_not_found()
    {
        Assert.True(
            ActualResultFixtureIdentity.IsVerifiedActualResultsProfile(this.fixture.Identity)
        );

        var queries = this.fixture.BrewActualResultQueriesFor(
            ActualResultFixtureIds.OwnerC,
            out var recorder,
            out var context
        );

        var cancelled = await queries.GetDetailsAsync(
            new BrewActualResultDetailsQuery(
                ActualResultFixtureIds.CancelledSession,
                ActualResultFixtureIds.CalcCancelledSession
            )
        );
        Assert.True(cancelled.IsSuccess);
        Assert.True(cancelled.Value!.IsCurrent);

        var archivedHidden = await queries.GetDetailsAsync(
            new BrewActualResultDetailsQuery(
                ActualResultFixtureIds.ArchivedSession,
                ActualResultFixtureIds.CalcArchivedSession
            )
        );
        Assert.Equal(new QueryError(QueryFailureKind.NotFound), archivedHidden.Error);

        var archivedVisible = await queries.GetDetailsAsync(
            new BrewActualResultDetailsQuery(
                ActualResultFixtureIds.ArchivedSession,
                ActualResultFixtureIds.CalcArchivedSession,
                IncludeArchived: true
            )
        );
        Assert.True(archivedVisible.IsSuccess);
        Assert.True(archivedVisible.Value!.IsCurrent);

        // Plan scope, ActualForecast scope, and another session's calculation all return NotFound in 1 SELECT
        foreach (
            var badCalcId in new[]
            {
                ActualResultFixtureIds.CalcPlanScope,
                ActualResultFixtureIds.CalcLaterActualForecast,
                ActualResultFixtureIds.CalcCancelledSession,
            }
        )
        {
            recorder.Reset();
            var notFound = await queries.GetDetailsAsync(
                new BrewActualResultDetailsQuery(ActualResultFixtureIds.MainSession, badCalcId)
            );
            Assert.Equal(new QueryError(QueryFailureKind.NotFound), notFound.Error);
            Assert.Equal(1, recorder.SelectCount);
        }

        recorder.Reset();
        var invalidId = await queries.GetDetailsAsync(
            new BrewActualResultDetailsQuery(ActualResultFixtureIds.MainSession, Guid.Empty)
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "CalculationId"),
            invalidId.Error
        );
        Assert.Equal(0, recorder.SelectCount);

        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        var foreignQueries = this.fixture.BrewActualResultQueriesFor(
            ReadFixtureIds.OwnerA,
            out var foreignRecorder,
            out _
        );
        var foreignRes = await foreignQueries.GetDetailsAsync(
            new BrewActualResultDetailsQuery(
                ActualResultFixtureIds.MainSession,
                ActualResultFixtureIds.CalcCurrentActualResult
            )
        );
        Assert.Equal(new QueryError(QueryFailureKind.NotFound), foreignRes.Error);
        Assert.Equal(1, foreignRecorder.SelectCount);
    }
}
