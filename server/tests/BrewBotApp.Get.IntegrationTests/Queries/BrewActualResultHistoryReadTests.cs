using BrewBotApp.Application.BrewMeasurements.Models.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class BrewActualResultHistoryReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private readonly PersistentGetFixture fixture = fixture;

    [Fact, Trait("GetScenario", "actualresults.history")]
    public async Task OwnerC_MainSession_history_excludes_plan_and_forecast_orders_ties_and_pages_cleanly()
    {
        Assert.True(
            ActualResultFixtureIdentity.IsVerifiedActualResultsProfile(this.fixture.Identity)
        );

        var queries = this.fixture.BrewActualResultQueriesFor(
            ActualResultFixtureIds.OwnerC,
            out var recorder,
            out var context
        );

        var fullPage = await queries.ListHistoryAsync(
            new BrewActualResultHistoryQuery(ActualResultFixtureIds.MainSession)
        );

        Assert.True(fullPage.IsSuccess);
        Assert.Equal(3, fullPage.Value!.TotalRows);
        Assert.False(fullPage.Value.HasMore);
        Assert.Equal(
            [
                ActualResultFixtureIds.CalcCurrentActualResult,
                ActualResultFixtureIds.CalcHistoricalChanged,
                ActualResultFixtureIds.CalcLegacyUnlabelled,
            ],
            fullPage.Value.Items.Select(x => x.CalculationId)
        );
        Assert.True(fullPage.Value.Items[0].IsCurrent);
        Assert.False(fullPage.Value.Items[1].IsCurrent);
        Assert.False(fullPage.Value.Items[2].IsCurrent);
        Assert.Equal(5.32m, fullPage.Value.Items[0].AbvPercent);
        Assert.Equal(41.52m, fullPage.Value.Items[0].Ibu);
        Assert.Equal(20000m, fullPage.Value.Items[0].PostBoilMl);
        Assert.Equal(
            ["OG_MISSING", "POST_BOIL_VOLUME_MISSING"],
            fullPage.Value.Items[1].MissingInputCodes
        );
        Assert.Equal(
            ["BOIL_STEP_MISSING", "FG_MISSING"],
            fullPage.Value.Items[2].MissingInputCodes
        );
        Assert.InRange(recorder.SelectCount, 1, 3);

        // Split the tied CreatedAt (11:30 UTC) across two single-item pages
        recorder.AssertZeroMutations();
        recorder.Reset();
        var tiePage1 = await queries.ListHistoryAsync(
            new BrewActualResultHistoryQuery(
                ActualResultFixtureIds.MainSession,
                Offset: 1,
                Limit: 1
            )
        );
        Assert.True(tiePage1.IsSuccess);
        Assert.Equal(3, tiePage1.Value!.TotalRows);
        Assert.True(tiePage1.Value.HasMore);
        Assert.Equal(
            ActualResultFixtureIds.CalcHistoricalChanged,
            Assert.Single(tiePage1.Value.Items).CalculationId
        );

        var tiePage2 = await queries.ListHistoryAsync(
            new BrewActualResultHistoryQuery(
                ActualResultFixtureIds.MainSession,
                Offset: 2,
                Limit: 1
            )
        );
        Assert.True(tiePage2.IsSuccess);
        Assert.Equal(3, tiePage2.Value!.TotalRows);
        Assert.False(tiePage2.Value.HasMore);
        Assert.Equal(
            ActualResultFixtureIds.CalcLegacyUnlabelled,
            Assert.Single(tiePage2.Value.Items).CalculationId
        );

        // Beyond-end offset returns empty page with exact TotalRows
        recorder.AssertZeroMutations();
        recorder.Reset();
        var beyondEnd = await queries.ListHistoryAsync(
            new BrewActualResultHistoryQuery(
                ActualResultFixtureIds.MainSession,
                Offset: 10,
                Limit: 50
            )
        );
        Assert.True(beyondEnd.IsSuccess);
        Assert.Equal(3, beyondEnd.Value!.TotalRows);
        Assert.Empty(beyondEnd.Value.Items);
        Assert.False(beyondEnd.Value.HasMore);
        Assert.Equal(2, recorder.SelectCount);

        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact, Trait("GetScenario", "actualresults.history")]
    public async Task OwnerC_EmptyHistory_Cancelled_Archived_and_foreign_owner_history_visibility()
    {
        Assert.True(
            ActualResultFixtureIdentity.IsVerifiedActualResultsProfile(this.fixture.Identity)
        );

        var queries = this.fixture.BrewActualResultQueriesFor(
            ActualResultFixtureIds.OwnerC,
            out var recorder,
            out var context
        );

        var empty = await queries.ListHistoryAsync(
            new BrewActualResultHistoryQuery(ActualResultFixtureIds.EmptyHistorySession)
        );
        Assert.True(empty.IsSuccess);
        Assert.Equal(0, empty.Value!.TotalRows);
        Assert.Empty(empty.Value.Items);
        Assert.False(empty.Value.HasMore);
        Assert.Equal(2, recorder.SelectCount);

        var cancelled = await queries.ListHistoryAsync(
            new BrewActualResultHistoryQuery(ActualResultFixtureIds.CancelledSession)
        );
        Assert.True(cancelled.IsSuccess);
        Assert.Equal(1, cancelled.Value!.TotalRows);
        Assert.Equal(
            ActualResultFixtureIds.CalcCancelledSession,
            Assert.Single(cancelled.Value.Items).CalculationId
        );

        var archivedHidden = await queries.ListHistoryAsync(
            new BrewActualResultHistoryQuery(ActualResultFixtureIds.ArchivedSession)
        );
        Assert.Equal(new QueryError(QueryFailureKind.NotFound), archivedHidden.Error);

        var archivedVisible = await queries.ListHistoryAsync(
            new BrewActualResultHistoryQuery(
                ActualResultFixtureIds.ArchivedSession,
                IncludeArchived: true
            )
        );
        Assert.True(archivedVisible.IsSuccess);
        Assert.Equal(1, archivedVisible.Value!.TotalRows);
        Assert.Equal(
            ActualResultFixtureIds.CalcArchivedSession,
            Assert.Single(archivedVisible.Value.Items).CalculationId
        );

        recorder.Reset();
        var badLimit = await queries.ListHistoryAsync(
            new BrewActualResultHistoryQuery(ActualResultFixtureIds.MainSession, Limit: 201)
        );
        Assert.Equal(new QueryError(QueryFailureKind.InvalidRequest, "Limit"), badLimit.Error);
        Assert.Equal(0, recorder.SelectCount);

        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        var foreignQueries = this.fixture.BrewActualResultQueriesFor(
            ReadFixtureIds.OwnerA,
            out var foreignRecorder,
            out _
        );
        var foreignRes = await foreignQueries.ListHistoryAsync(
            new BrewActualResultHistoryQuery(ActualResultFixtureIds.MainSession)
        );
        Assert.Equal(new QueryError(QueryFailureKind.NotFound), foreignRes.Error);
        Assert.Equal(1, foreignRecorder.SelectCount);
    }
}
