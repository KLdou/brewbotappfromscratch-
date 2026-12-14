using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.BrewingCalculations.Recipes;

namespace BrewBotApp.Application.Tests.BrewSessions;

public sealed class BrewSessionAnalysisQueriesTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid sessionId = Guid.Parse("22222222-2222-2222-2222-222222222201");

    [Fact]
    public async Task Analysis_queries_allow_read_only_viewer_and_reject_empty_actor_or_invalid_paging()
    {
        var repo = new FakeAnalysisReadRepo();
        var viewer = CreateSut(ownerId, repo, canMutateDomain: false);
        var unauthed = CreateSut(Guid.Empty, repo);

        var unauthedRes = await unauthed.ListSessionTimelineAsync(
            new BrewSessionTimelineQuery(sessionId)
        );
        Assert.Equal(QueryFailureKind.AuthenticationRequired, unauthedRes.Error!.Kind);

        var badLimit = await viewer.ListSessionTimelineAsync(
            new BrewSessionTimelineQuery(sessionId, Limit: 201)
        );
        Assert.Equal(QueryFailureKind.InvalidRequest, badLimit.Error!.Kind);
        Assert.Equal("Limit", badLimit.Error.Field);

        var badNullChar = await viewer.ListSessionTimelineAsync(
            new BrewSessionTimelineQuery(sessionId, EventKinds: ["Step\0Started"])
        );
        Assert.Equal(QueryFailureKind.InvalidRequest, badNullChar.Error!.Kind);
        Assert.Equal("EventKinds", badNullChar.Error.Field);

        var okTimeline = await viewer.ListSessionTimelineAsync(
            new BrewSessionTimelineQuery(sessionId)
        );
        Assert.True(okTimeline.IsSuccess);

        var okForecast = await viewer.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(sessionId)
        );
        Assert.True(okForecast.IsSuccess);
        Assert.Equal(sessionId, okForecast.Value!.BrewSessionId);
    }

    private static BrewSessionAnalysisQueries CreateSut(
        Guid userId,
        FakeAnalysisReadRepo repo,
        bool canMutateDomain = true
    ) =>
        new(
            new QueryAccessService(new ActorFake(userId, canMutateDomain)),
            repo,
            new BrewRecipeAndBatchCalculator()
        );

    private sealed class ActorFake(Guid userId, bool canMutateDomain) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;
        public bool CanMutateDomain { get; } = canMutateDomain;
    }

    private sealed class FakeAnalysisReadRepo : IBrewSessionAnalysisReadRepository
    {
        public Task<QueryResult<BrewSessionForecastSourceContext>> LoadForecastSourceAsync(
            Guid ownerId,
            Guid brewSessionId,
            bool includeArchived,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                QueryResult<BrewSessionForecastSourceContext>.Success(
                    new BrewSessionForecastSourceContext(
                        brewSessionId,
                        "Brewing",
                        Guid.NewGuid(),
                        Guid.NewGuid(),
                        "Plan",
                        25000m,
                        "IntoFermenter",
                        12m,
                        3m,
                        30m,
                        10m,
                        5m,
                        75m,
                        "IntoFermenter",
                        1000m,
                        75m,
                        []
                    )
                )
            );

        public Task<QueryResult<BrewSessionTimelinePage>> ListSessionTimelineAsync(
            Guid ownerId,
            BrewSessionTimelineQuery query,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                QueryResult<BrewSessionTimelinePage>.Success(
                    new BrewSessionTimelinePage(query.BrewSessionId, "Brewing", 0, false, [], [])
                )
            );
    }
}
