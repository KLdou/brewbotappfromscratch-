using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Queries;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.BrewMeasurements.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewActualResultQueriesTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid sessionId = Guid.Parse("00000044-0000-0000-0000-000000000001");
    private static readonly Guid calcId = Guid.Parse("0000004b-0000-0000-0000-000000000004");
    private static readonly Guid planId = Guid.Parse("00000043-0000-0000-0000-000000000001");
    private static readonly Guid planRevisionId = Guid.Parse(
        "00000043-0000-0000-0000-000000000011"
    );
    private static readonly DateTimeOffset t0 = new(2026, 12, 15, 11, 45, 0, TimeSpan.Zero);

    [Fact]
    public void Constructor_rejects_null_dependencies()
    {
        var repo = new FakeRepository();
        var access = new QueryAccessService(new TestActor(ownerId));
        var validator = new QueryRequestValidator();

        Assert.Throws<ArgumentNullException>(() =>
            new BrewActualResultQueries(null!, access, validator)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewActualResultQueries(repo, null!, validator)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewActualResultQueries(repo, access, null!)
        );
    }

    [Fact]
    public async Task Cancellation_precedes_authentication_and_validation_for_all_methods()
    {
        var repository = new FakeRepository();
        var queries = Create(repository, Guid.Empty);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.GetCurrentAsync(null!, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.ListHistoryAsync(null!, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.GetDetailsAsync(null!, cts.Token)
        );

        Assert.Empty(repository.CurrentCalls);
        Assert.Empty(repository.HistoryCalls);
        Assert.Empty(repository.DetailsCalls);
    }

    [Fact]
    public async Task Unauthenticated_requests_precede_validation_and_never_hit_repository()
    {
        var repository = new FakeRepository();
        var queries = Create(repository, Guid.Empty);
        var expected = new QueryError(QueryFailureKind.AuthenticationRequired);

        Assert.Equal(expected, (await queries.GetCurrentAsync(null!)).Error);
        Assert.Equal(
            expected,
            (await queries.GetCurrentAsync(new BrewActualResultCurrentQuery(Guid.Empty))).Error
        );
        Assert.Equal(expected, (await queries.ListHistoryAsync(null!)).Error);
        Assert.Equal(
            expected,
            (
                await queries.ListHistoryAsync(
                    new BrewActualResultHistoryQuery(Guid.Empty, Offset: -1, Limit: 0)
                )
            ).Error
        );
        Assert.Equal(expected, (await queries.GetDetailsAsync(null!)).Error);
        Assert.Equal(
            expected,
            (
                await queries.GetDetailsAsync(
                    new BrewActualResultDetailsQuery(Guid.Empty, Guid.Empty)
                )
            ).Error
        );

        Assert.Empty(repository.CurrentCalls);
        Assert.Empty(repository.HistoryCalls);
        Assert.Empty(repository.DetailsCalls);
    }

    [Theory]
    [InlineData("current-null", "query")]
    [InlineData("current-session", "BrewSessionId")]
    [InlineData("history-null", "query")]
    [InlineData("history-session", "BrewSessionId")]
    [InlineData("history-offset", "Offset")]
    [InlineData("history-limit-low", "Limit")]
    [InlineData("history-limit-high", "Limit")]
    [InlineData("details-null", "query")]
    [InlineData("details-session", "BrewSessionId")]
    [InlineData("details-calc", "CalculationId")]
    public async Task Validation_enforces_exact_precedence_and_field_names(
        string scenario,
        string expectedField
    )
    {
        var repository = new FakeRepository();
        var queries = Create(repository, ownerId);

        QueryError? actualError = scenario switch
        {
            "current-null" => (await queries.GetCurrentAsync(null!)).Error,
            "current-session" => (
                await queries.GetCurrentAsync(new BrewActualResultCurrentQuery(Guid.Empty))
            ).Error,
            "history-null" => (await queries.ListHistoryAsync(null!)).Error,
            "history-session" => (
                await queries.ListHistoryAsync(
                    new BrewActualResultHistoryQuery(Guid.Empty, Offset: -1, Limit: 0)
                )
            ).Error,
            "history-offset" => (
                await queries.ListHistoryAsync(
                    new BrewActualResultHistoryQuery(sessionId, Offset: -1, Limit: 0)
                )
            ).Error,
            "history-limit-low" => (
                await queries.ListHistoryAsync(
                    new BrewActualResultHistoryQuery(sessionId, Offset: 0, Limit: 0)
                )
            ).Error,
            "history-limit-high" => (
                await queries.ListHistoryAsync(
                    new BrewActualResultHistoryQuery(sessionId, Offset: 0, Limit: 201)
                )
            ).Error,
            "details-null" => (await queries.GetDetailsAsync(null!)).Error,
            "details-session" => (
                await queries.GetDetailsAsync(
                    new BrewActualResultDetailsQuery(Guid.Empty, Guid.Empty)
                )
            ).Error,
            "details-calc" => (
                await queries.GetDetailsAsync(
                    new BrewActualResultDetailsQuery(sessionId, Guid.Empty)
                )
            ).Error,
            _ => throw new InvalidOperationException($"Unknown scenario: {scenario}"),
        };

        Assert.Equal(new QueryError(QueryFailureKind.InvalidRequest, expectedField), actualError);
        Assert.Empty(repository.CurrentCalls);
        Assert.Empty(repository.HistoryCalls);
        Assert.Empty(repository.DetailsCalls);
    }

    [Fact]
    public async Task Valid_queries_delegate_with_trusted_owner_and_cancellation_token()
    {
        var expectedDetails = new BrewActualResultDetails(
            calcId,
            sessionId,
            planId,
            planRevisionId,
            1,
            3,
            null,
            true,
            t0,
            "1.0.0",
            5.32m,
            "asbc_balling_abv",
            "1.0.0",
            41.52m,
            "tinseth_ibu",
            "1.0.0",
            null,
            12.39m,
            2.56m,
            null,
            20000m,
            null,
            null,
            null,
            null,
            null,
            "Unknown",
            null,
            null,
            null,
            null,
            null,
            [],
            [],
            []
        );
        var currentQuery = new BrewActualResultCurrentQuery(sessionId, IncludeArchived: true);
        var historyQuery = new BrewActualResultHistoryQuery(
            sessionId,
            IncludeArchived: true,
            Offset: 0,
            Limit: 200
        );
        var detailsQuery = new BrewActualResultDetailsQuery(
            sessionId,
            calcId,
            IncludeArchived: true
        );

        var repository = new FakeRepository
        {
            NextCurrentResult = QueryResult<BrewActualResultCurrent>.Success(
                new BrewActualResultCurrent(sessionId, expectedDetails)
            ),
            NextHistoryResult = QueryResult<BrewActualResultPage>.Success(
                new BrewActualResultPage(historyQuery, [], 0, false)
            ),
            NextDetailsResult = QueryResult<BrewActualResultDetails>.Success(expectedDetails),
        };
        var queries = Create(repository, ownerId);
        using var cts = new CancellationTokenSource();

        var currentRes = await queries.GetCurrentAsync(currentQuery, cts.Token);
        var historyRes = await queries.ListHistoryAsync(historyQuery, cts.Token);
        var detailsRes = await queries.GetDetailsAsync(detailsQuery, cts.Token);

        Assert.True(currentRes.IsSuccess);
        Assert.Equal(expectedDetails, currentRes.Value!.Result);
        Assert.True(historyRes.IsSuccess);
        Assert.Equal(0, historyRes.Value!.TotalRows);
        Assert.True(detailsRes.IsSuccess);
        Assert.Equal(expectedDetails, detailsRes.Value);

        var currentCall = Assert.Single(repository.CurrentCalls);
        Assert.Equal(ownerId, currentCall.OwnerId);
        Assert.Equal(currentQuery, currentCall.Query);
        Assert.Equal(cts.Token, currentCall.Token);

        var historyCall = Assert.Single(repository.HistoryCalls);
        Assert.Equal(ownerId, historyCall.OwnerId);
        Assert.Equal(historyQuery, historyCall.Query);
        Assert.Equal(cts.Token, historyCall.Token);

        var detailsCall = Assert.Single(repository.DetailsCalls);
        Assert.Equal(ownerId, detailsCall.OwnerId);
        Assert.Equal(detailsQuery, detailsCall.Query);
        Assert.Equal(cts.Token, detailsCall.Token);
    }

    private static BrewActualResultQueries Create(FakeRepository repository, Guid userId) =>
        new(repository, new QueryAccessService(new TestActor(userId)), new QueryRequestValidator());

    private sealed class TestActor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;
        public bool IsAdmin => false;
        public bool CanMutateDomain => false;
    }

    private sealed class FakeRepository : IBrewActualResultReadRepository
    {
        public List<(
            Guid OwnerId,
            BrewActualResultCurrentQuery Query,
            CancellationToken Token
        )> CurrentCalls { get; } = [];
        public List<(
            Guid OwnerId,
            BrewActualResultHistoryQuery Query,
            CancellationToken Token
        )> HistoryCalls { get; } = [];
        public List<(
            Guid OwnerId,
            BrewActualResultDetailsQuery Query,
            CancellationToken Token
        )> DetailsCalls { get; } = [];

        public QueryResult<BrewActualResultCurrent> NextCurrentResult { get; set; } =
            QueryResult<BrewActualResultCurrent>.Failure(new QueryError(QueryFailureKind.NotFound));

        public QueryResult<BrewActualResultPage> NextHistoryResult { get; set; } =
            QueryResult<BrewActualResultPage>.Failure(new QueryError(QueryFailureKind.NotFound));

        public QueryResult<BrewActualResultDetails> NextDetailsResult { get; set; } =
            QueryResult<BrewActualResultDetails>.Failure(new QueryError(QueryFailureKind.NotFound));

        public Task<QueryResult<BrewActualResultCurrent>> GetCurrentAsync(
            Guid ownerId,
            BrewActualResultCurrentQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.CurrentCalls.Add((ownerId, query, cancellationToken));
            return Task.FromResult(this.NextCurrentResult);
        }

        public Task<QueryResult<BrewActualResultPage>> ListHistoryAsync(
            Guid ownerId,
            BrewActualResultHistoryQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.HistoryCalls.Add((ownerId, query, cancellationToken));
            return Task.FromResult(this.NextHistoryResult);
        }

        public Task<QueryResult<BrewActualResultDetails>> GetDetailsAsync(
            Guid ownerId,
            BrewActualResultDetailsQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.DetailsCalls.Add((ownerId, query, cancellationToken));
            return Task.FromResult(this.NextDetailsResult);
        }
    }
}
