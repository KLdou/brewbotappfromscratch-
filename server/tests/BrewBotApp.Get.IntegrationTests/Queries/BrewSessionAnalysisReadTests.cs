using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class BrewSessionAnalysisReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private static readonly Guid session1Id = Guid.Parse("00000013-0000-0000-0000-000000000001");
    private static readonly Guid session4Id = Guid.Parse("00000013-0000-0000-0000-000000000004");

    private readonly PersistentGetFixture fixture = fixture;

    [Fact]
    [Trait("GetScenario", "sessions.forecast")]
    public async Task ForecastActualCompositionAsync_reads_live_postgresql_session_and_enforces_ownership_and_archival()
    {
        var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var queries = session.GetRequiredService<IBrewSessionAnalysisQueries>();

        var res1 = await queries.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(session1Id)
        );
        Assert.True(res1.IsSuccess, $"Unexpected error: {res1.Error}");
        var forecast = Assert.IsType<BrewSessionActualForecast>(res1.Value);
        Assert.Equal(session1Id, forecast.BrewSessionId);
        Assert.Equal("Brewing", forecast.Status);
        Assert.Equal("Saved Revision 5", forecast.FrozenPlanNameSnapshot);

        var hidden4 = await queries.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(session4Id)
        );
        Assert.False(hidden4.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, hidden4.Error!.Kind);

        var foreignSession = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerB));
        var foreignQueries = foreignSession.GetRequiredService<IBrewSessionAnalysisQueries>();
        var foreignRes = await foreignQueries.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(session1Id)
        );
        Assert.False(foreignRes.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, foreignRes.Error!.Kind);

        session.Recorder.AssertZeroMutations();
        foreignSession.Recorder.AssertZeroMutations();
        Assert.Empty(session.Context.ChangeTracker.Entries());
        Assert.Empty(foreignSession.Context.ChangeTracker.Entries());
    }
}
