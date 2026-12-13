using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;

namespace BrewBotApp.Application.Tests.BrewSessions;

public sealed class BrewSessionQueriesTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid planId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public async Task Cancellation_precedes_authentication_and_validation()
    {
        var repository = new Repository();
        using var source = new CancellationTokenSource();
        source.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            Create(repository, Guid.Empty).ListSessionsAsync(null!, source.Token)
        );
        Assert.Empty(repository.Calls);
    }

    [Fact]
    public async Task Unauthenticated_request_cannot_access_persistence()
    {
        var repository = new Repository();
        var result = await Create(repository, Guid.Empty).ListSessionsAsync(null!);

        Assert.Equal(new QueryError(QueryFailureKind.AuthenticationRequired), result.Error);
        Assert.Empty(repository.Calls);
    }

    [Theory]
    [InlineData("query")]
    [InlineData("BrewPlanId")]
    [InlineData("Offset")]
    [InlineData("Limit")]
    [InlineData("Statuses")]
    public async Task Invalid_request_reports_the_first_field(string field)
    {
        var repository = new Repository();
        BrewSessionListQuery? query = field switch
        {
            "query" => null,
            "BrewPlanId" => new(Guid.Empty, Offset: -1, Limit: 0),
            "Offset" => new(Offset: -1, Limit: 0, Statuses: ["Planned"]),
            "Limit" => new(Limit: 201, Statuses: ["Planned"]),
            "Statuses" => new(Statuses: ["Planned"]),
            _ => throw new ArgumentOutOfRangeException(nameof(field)),
        };

        var result = await Create(repository, ownerId).ListSessionsAsync(query!);

        Assert.Equal(new QueryError(QueryFailureKind.InvalidRequest, field), result.Error);
        Assert.Empty(repository.Calls);
    }

    [Fact]
    public async Task Raw_status_limit_and_invalid_members_are_checked_before_repository_access()
    {
        var repository = new Repository();
        var queries = Create(repository, ownerId);
        IReadOnlyList<string>[] invalid =
        [
            ["Brewing", null!],
            ["\t "],
            Enumerable.Repeat("Brewing", 6).ToArray(),
        ];

        foreach (var statuses in invalid)
        {
            var result = await queries.ListSessionsAsync(
                new BrewSessionListQuery(Statuses: statuses)
            );
            Assert.Equal(new QueryError(QueryFailureKind.InvalidRequest, "Statuses"), result.Error);
        }
        Assert.Empty(repository.Calls);
    }

    [Fact]
    public async Task Trusted_owner_and_detached_normalized_request_reach_repository()
    {
        var repository = new Repository();
        string[] statuses = [" fermenting ", "BREWING", "FERMENTING", " packaging", "Cancelled"];
        var query = new BrewSessionListQuery(planId, statuses, true, 7, 200);
        using var source = new CancellationTokenSource();

        var result = await Create(repository, ownerId).ListSessionsAsync(query, source.Token);
        statuses[0] = "Completed";

        Assert.Same(repository.Result, result);
        var call = Assert.Single(repository.Calls);
        Assert.Equal(ownerId, call.Owner);
        Assert.Equal(source.Token, call.Token);
        Assert.Equal(planId, call.Query.BrewPlanId);
        Assert.True(call.Query.IncludeArchived);
        Assert.Equal(7, call.Query.Offset);
        Assert.Equal(200, call.Query.Limit);
        Assert.Equal(
            new[] { "Fermenting", "Brewing", "Packaging", "Cancelled" },
            call.Query.Statuses
        );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Missing_statuses_normalize_to_null_and_repository_error_is_preserved(
        bool empty
    )
    {
        var repository = new Repository
        {
            Result = QueryResult<BrewSessionPage>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "BrewSessionId")
            ),
        };

        var result = await Create(repository, ownerId)
            .ListSessionsAsync(new BrewSessionListQuery(Statuses: empty ? [] : null));

        Assert.Same(repository.Result, result);
        Assert.Equal(new BrewSessionListQuery(), Assert.Single(repository.Calls).Query);
    }

    private static BrewSessionQueries Create(Repository repository, Guid userId) =>
        new(repository, new QueryAccessService(new Actor(userId)), new QueryRequestValidator());

    private sealed class Actor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId => userId;

        public bool CanMutateDomain => false;
    }

    private sealed class Repository : IBrewSessionRepository
    {
        public List<(
            Guid Owner,
            BrewSessionListQuery Query,
            CancellationToken Token
        )> Calls { get; } = [];

        public QueryResult<BrewSessionPage> Result { get; init; } =
            QueryResult<BrewSessionPage>.Success(
                new BrewSessionPage(new BrewSessionListQuery(), [], 0, false)
            );

        public Task<QueryResult<BrewSessionPage>> ListSessionsAsync(
            Guid ownerId,
            BrewSessionListQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls.Add((ownerId, query, cancellationToken));
            return Task.FromResult(this.Result);
        }

        public Task<QueryResult<BrewSessionDetails>> GetSessionAsync(
            Guid ownerId,
            BrewSessionDetailsQuery query,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                QueryResult<BrewSessionDetails>.Failure(new QueryError(QueryFailureKind.NotFound))
            );
    }
}
