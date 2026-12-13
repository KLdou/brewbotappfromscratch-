using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;

namespace BrewBotApp.Application.Tests.BrewSessions;

public sealed class BrewSessionDetailQueriesTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid planId = Guid.Parse("0000000f-0000-0000-0000-000000000003");
    private static readonly Guid planRevisionId = Guid.Parse(
        "00000010-0000-0000-0000-000000000005"
    );
    private static readonly Guid sessionId = Guid.Parse("00000013-0000-0000-0000-000000000001");

    [Fact]
    public async Task Cancellation_precedes_authentication_and_validation()
    {
        var repository = new Repository();
        using var source = new CancellationTokenSource();
        source.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            Create(repository, Guid.Empty).GetSessionAsync(null!, source.Token)
        );
        Assert.Empty(repository.Calls);
    }

    [Fact]
    public async Task Unauthenticated_request_precedes_validation_and_cannot_access_persistence()
    {
        var repository = new Repository();
        var queries = Create(repository, Guid.Empty);

        Assert.Equal(
            new QueryError(QueryFailureKind.AuthenticationRequired),
            (await queries.GetSessionAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.AuthenticationRequired),
            (await queries.GetSessionAsync(new BrewSessionDetailsQuery(Guid.Empty))).Error
        );
        Assert.Empty(repository.Calls);
    }

    [Theory]
    [InlineData("query")]
    [InlineData("BrewSessionId")]
    public async Task Invalid_request_reports_exact_field_without_repository_access(string field)
    {
        var repository = new Repository();
        BrewSessionDetailsQuery? query = field switch
        {
            "query" => null,
            "BrewSessionId" => new BrewSessionDetailsQuery(Guid.Empty, IncludeArchived: true),
            _ => throw new ArgumentOutOfRangeException(nameof(field)),
        };

        var result = await Create(repository, ownerId).GetSessionAsync(query!);

        Assert.Equal(new QueryError(QueryFailureKind.InvalidRequest, field), result.Error);
        Assert.Empty(repository.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Valid_request_forwards_trusted_owner_query_and_token_and_propagates_result(
        bool includeArchived
    )
    {
        var repository = new Repository();
        var query = new BrewSessionDetailsQuery(sessionId, includeArchived);
        using var source = new CancellationTokenSource();

        var result = await Create(repository, ownerId).GetSessionAsync(query, source.Token);

        Assert.Same(repository.DetailResult, result);
        var call = Assert.Single(repository.Calls);
        Assert.Equal(ownerId, call.Owner);
        Assert.Equal(query, call.Query);
        Assert.Equal(source.Token, call.Token);
    }

    [Theory]
    [InlineData(QueryFailureKind.NotFound, null)]
    [InlineData(QueryFailureKind.InvalidData, "PlanRevisionId")]
    [InlineData(QueryFailureKind.InvalidData, "CurrentRevisionId")]
    public async Task Repository_errors_are_preserved_without_changing_field(
        QueryFailureKind kind,
        string? field
    )
    {
        var expected = QueryResult<BrewSessionDetails>.Failure(new QueryError(kind, field));
        var repository = new Repository { DetailResult = expected };

        var result = await Create(repository, ownerId)
            .GetSessionAsync(new BrewSessionDetailsQuery(sessionId));

        Assert.Same(expected, result);
        Assert.Single(repository.Calls);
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
        private static readonly DateTimeOffset timestamp = new(
            2026,
            10,
            13,
            9,
            5,
            0,
            TimeSpan.Zero
        );

        public List<(
            Guid Owner,
            BrewSessionDetailsQuery Query,
            CancellationToken Token
        )> Calls { get; } = [];

        public QueryResult<BrewSessionDetails> DetailResult { get; init; } =
            QueryResult<BrewSessionDetails>.Success(
                new BrewSessionDetails(
                    new BrewSessionSummary(
                        sessionId,
                        planId,
                        planRevisionId,
                        null,
                        "Brewing",
                        timestamp,
                        null,
                        null,
                        timestamp,
                        timestamp,
                        null
                    ),
                    new BrewSessionFrozenPlanReference(planId, planRevisionId, 2, "Saved Revision"),
                    [],
                    [],
                    true,
                    null,
                    null
                )
            );

        public Task<QueryResult<BrewSessionPage>> ListSessionsAsync(
            Guid ownerId,
            BrewSessionListQuery query,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                QueryResult<BrewSessionPage>.Success(new BrewSessionPage(query, [], 0, false))
            );

        public Task<QueryResult<BrewSessionDetails>> GetSessionAsync(
            Guid ownerId,
            BrewSessionDetailsQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls.Add((ownerId, query, cancellationToken));
            return Task.FromResult(this.DetailResult);
        }
    }
}
