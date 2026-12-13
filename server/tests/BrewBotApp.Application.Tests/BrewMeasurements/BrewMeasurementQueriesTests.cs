using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Queries;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.BrewMeasurements.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewMeasurementQueriesTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid sessionId = Guid.Parse("00000013-0000-0000-0000-000000000002");
    private static readonly Guid measurementId = Guid.Parse("00000036-0000-0000-0000-000000000001");
    private static readonly Guid revisionId = Guid.Parse("00000037-0000-0000-0000-000000000002");
    private static readonly DateOnly d13 = new(2026, 10, 13);
    private static readonly DateOnly d14 = new(2026, 10, 14);
    private static readonly DateOnly d15 = new(2026, 10, 15);

    [Fact]
    public async Task Cancellation_precedes_authentication_and_validation_for_both_methods()
    {
        var repository = new Repository();
        var queries = Create(repository, Guid.Empty);
        using var source = new CancellationTokenSource();
        source.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.ListMeasurementsAsync(null!, source.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.GetMeasurementAsync(null!, source.Token)
        );
        Assert.Empty(repository.ListCalls);
        Assert.Empty(repository.DetailCalls);
    }

    [Fact]
    public async Task Unauthenticated_requests_precede_validation_and_never_hit_repository()
    {
        var repository = new Repository();
        var queries = Create(repository, Guid.Empty);

        Assert.Equal(
            new QueryError(QueryFailureKind.AuthenticationRequired),
            (await queries.ListMeasurementsAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.AuthenticationRequired),
            (
                await queries.ListMeasurementsAsync(
                    new BrewMeasurementListQuery(
                        Guid.Empty,
                        Kind: "BadKind",
                        Stage: "BadStage",
                        ObservedFrom: d15,
                        ObservedThrough: d13,
                        Offset: -1,
                        Limit: 0
                    )
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.AuthenticationRequired),
            (await queries.GetMeasurementAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.AuthenticationRequired),
            (
                await queries.GetMeasurementAsync(
                    new BrewMeasurementDetailsQuery(Guid.Empty, Guid.Empty)
                )
            ).Error
        );

        Assert.Empty(repository.ListCalls);
        Assert.Empty(repository.DetailCalls);
    }

    [Theory]
    [InlineData("query")]
    [InlineData("BrewSessionId")]
    [InlineData("Offset")]
    [InlineData("Limit-low")]
    [InlineData("Limit-high")]
    [InlineData("Kind")]
    [InlineData("Stage")]
    [InlineData("ObservedThrough")]
    public async Task List_validation_enforces_exact_precedence_and_field_names(string scenario)
    {
        var repository = new Repository();
        var queries = Create(repository, ownerId);

        (BrewMeasurementListQuery? query, string expectedField) = scenario switch
        {
            "query" => (null, "query"),
            "BrewSessionId" => (
                new BrewMeasurementListQuery(
                    Guid.Empty,
                    Kind: "Bad",
                    Stage: "Bad",
                    ObservedFrom: d15,
                    ObservedThrough: d13,
                    Offset: -1,
                    Limit: 0
                ),
                "BrewSessionId"
            ),
            "Offset" => (
                new BrewMeasurementListQuery(
                    sessionId,
                    Kind: "Bad",
                    Stage: "Bad",
                    ObservedFrom: d15,
                    ObservedThrough: d13,
                    Offset: -1,
                    Limit: 0
                ),
                "Offset"
            ),
            "Limit-low" => (
                new BrewMeasurementListQuery(
                    sessionId,
                    Kind: "Bad",
                    Stage: "Bad",
                    ObservedFrom: d15,
                    ObservedThrough: d13,
                    Offset: 0,
                    Limit: 0
                ),
                "Limit"
            ),
            "Limit-high" => (
                new BrewMeasurementListQuery(
                    sessionId,
                    Kind: "Bad",
                    Stage: "Bad",
                    ObservedFrom: d15,
                    ObservedThrough: d13,
                    Offset: 0,
                    Limit: 201
                ),
                "Limit"
            ),
            "Kind" => (
                new BrewMeasurementListQuery(
                    sessionId,
                    Kind: "Gravity",
                    Stage: "BadStage",
                    ObservedFrom: d15,
                    ObservedThrough: d13
                ),
                "Kind"
            ),
            "Stage" => (
                new BrewMeasurementListQuery(
                    sessionId,
                    Kind: "Density",
                    Stage: "Conditioning",
                    ObservedFrom: d15,
                    ObservedThrough: d13
                ),
                "Stage"
            ),
            "ObservedThrough" => (
                new BrewMeasurementListQuery(
                    sessionId,
                    Kind: "Density",
                    Stage: "Fermentation",
                    ObservedFrom: d15,
                    ObservedThrough: d14
                ),
                "ObservedThrough"
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var result = await queries.ListMeasurementsAsync(query!);

        Assert.Equal(new QueryError(QueryFailureKind.InvalidRequest, expectedField), result.Error);
        Assert.Empty(repository.ListCalls);
    }

    [Theory]
    [InlineData("query")]
    [InlineData("BrewSessionId")]
    [InlineData("MeasurementId")]
    public async Task Detail_validation_enforces_exact_precedence_and_field_names(string scenario)
    {
        var repository = new Repository();
        var queries = Create(repository, ownerId);

        (BrewMeasurementDetailsQuery? query, string expectedField) = scenario switch
        {
            "query" => (null, "query"),
            "BrewSessionId" => (
                new BrewMeasurementDetailsQuery(Guid.Empty, Guid.Empty, IncludeArchived: true),
                "BrewSessionId"
            ),
            "MeasurementId" => (
                new BrewMeasurementDetailsQuery(sessionId, Guid.Empty, IncludeArchived: true),
                "MeasurementId"
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var result = await queries.GetMeasurementAsync(query!);

        Assert.Equal(new QueryError(QueryFailureKind.InvalidRequest, expectedField), result.Error);
        Assert.Empty(repository.DetailCalls);
    }

    [Theory]
    [InlineData(null, null, null, null)]
    [InlineData("   ", "\t\r\n", null, null)]
    [InlineData(" density ", " intofermenter ", "Density", "IntoFermenter")]
    [InlineData("ph", "MASH", "PH", "Mash")]
    [InlineData("TEMPERATURE", "preboil", "Temperature", "PreBoil")]
    [InlineData("volume", "postboil", "Volume", "PostBoil")]
    [InlineData("other", "boil", "Other", "Boil")]
    [InlineData("Density", "fermentation", "Density", "Fermentation")]
    [InlineData("Volume", "packaging", "Volume", "Packaging")]
    [InlineData("Other", "other", "Other", "Other")]
    [InlineData("Temperature", "unknown", "Temperature", "Unknown")]
    public async Task List_normalizes_kind_stage_and_date_bounds_and_forwards_actor_and_token(
        string? rawKind,
        string? rawStage,
        string? expectedKind,
        string? expectedStage
    )
    {
        var repository = new Repository();
        var queries = Create(repository, ownerId);
        using var source = new CancellationTokenSource();

        var input = new BrewMeasurementListQuery(
            sessionId,
            Kind: rawKind,
            Stage: rawStage,
            ObservedFrom: d13,
            ObservedThrough: d13,
            IncludeArchived: true,
            Offset: 5,
            Limit: 25
        );

        var result = await queries.ListMeasurementsAsync(input, source.Token);

        Assert.Same(repository.ListResult, result);
        var call = Assert.Single(repository.ListCalls);
        Assert.Equal(ownerId, call.Owner);
        Assert.Equal(source.Token, call.Token);
        Assert.Equal(
            new BrewMeasurementListQuery(
                sessionId,
                Kind: expectedKind,
                Stage: expectedStage,
                ObservedFrom: d13,
                ObservedThrough: d13,
                IncludeArchived: true,
                Offset: 5,
                Limit: 25
            ),
            call.Query
        );
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task List_allows_open_ended_date_bounds(bool setFrom, bool setThrough)
    {
        var repository = new Repository();
        var query = new BrewMeasurementListQuery(
            sessionId,
            ObservedFrom: setFrom ? d13 : null,
            ObservedThrough: setThrough ? d15 : null
        );

        var result = await Create(repository, ownerId).ListMeasurementsAsync(query);

        Assert.Same(repository.ListResult, result);
        Assert.Equal(query, Assert.Single(repository.ListCalls).Query);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Detail_forwards_trusted_owner_query_and_token_and_preserves_result(
        bool includeArchived
    )
    {
        var repository = new Repository();
        var query = new BrewMeasurementDetailsQuery(sessionId, measurementId, includeArchived);
        using var source = new CancellationTokenSource();

        var result = await Create(repository, ownerId).GetMeasurementAsync(query, source.Token);

        Assert.Same(repository.DetailResult, result);
        var call = Assert.Single(repository.DetailCalls);
        Assert.Equal(ownerId, call.Owner);
        Assert.Equal(query, call.Query);
        Assert.Equal(source.Token, call.Token);
    }

    [Theory]
    [InlineData(QueryFailureKind.NotFound, null)]
    [InlineData(QueryFailureKind.InvalidData, "CurrentRevisionId")]
    [InlineData(QueryFailureKind.InvalidData, "Revisions")]
    public async Task Repository_errors_are_preserved_without_modifying_field(
        QueryFailureKind kind,
        string? field
    )
    {
        var listError = QueryResult<BrewMeasurementPage>.Failure(new QueryError(kind, field));
        var detailError = QueryResult<BrewMeasurementDetails>.Failure(new QueryError(kind, field));
        var repository = new Repository { ListResult = listError, DetailResult = detailError };
        var queries = Create(repository, ownerId);

        Assert.Same(
            listError,
            await queries.ListMeasurementsAsync(new BrewMeasurementListQuery(sessionId))
        );
        Assert.Same(
            detailError,
            await queries.GetMeasurementAsync(
                new BrewMeasurementDetailsQuery(sessionId, measurementId)
            )
        );
    }

    private static BrewMeasurementQueries Create(Repository repository, Guid userId) =>
        new(repository, new QueryAccessService(new Actor(userId)), new QueryRequestValidator());

    private sealed class Actor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId => userId;

        public bool CanMutateDomain => false;
    }

    private sealed class Repository : IBrewMeasurementRepository
    {
        private static readonly DateTimeOffset timestamp = new(
            2026,
            10,
            16,
            9,
            1,
            0,
            TimeSpan.Zero
        );

        public List<(
            Guid Owner,
            BrewMeasurementListQuery Query,
            CancellationToken Token
        )> ListCalls { get; } = [];

        public List<(
            Guid Owner,
            BrewMeasurementDetailsQuery Query,
            CancellationToken Token
        )> DetailCalls { get; } = [];

        public QueryResult<BrewMeasurementPage> ListResult { get; init; } =
            QueryResult<BrewMeasurementPage>.Success(
                new BrewMeasurementPage(new BrewMeasurementListQuery(sessionId), [], 0, false)
            );

        public QueryResult<BrewMeasurementDetails> DetailResult { get; init; } =
            QueryResult<BrewMeasurementDetails>.Success(CreateDetailResult());

        public Task<QueryResult<BrewMeasurementPage>> ListMeasurementsAsync(
            Guid ownerId,
            BrewMeasurementListQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.ListCalls.Add((ownerId, query, cancellationToken));
            return Task.FromResult(this.ListResult);
        }

        public Task<QueryResult<BrewMeasurementDetails>> GetMeasurementAsync(
            Guid ownerId,
            BrewMeasurementDetailsQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.DetailCalls.Add((ownerId, query, cancellationToken));
            return Task.FromResult(this.DetailResult);
        }

        private static BrewMeasurementDetails CreateDetailResult()
        {
            var revision = new BrewMeasurementRevision(
                revisionId,
                2,
                12.375m,
                "Brix",
                "IntoFermenter",
                null,
                "Refractometer",
                null,
                null,
                null,
                d13,
                null,
                "Europe/Minsk",
                "Date",
                "BeforeAlcohol",
                null,
                null,
                null,
                null,
                false,
                null,
                timestamp,
                []
            );
            return new BrewMeasurementDetails(
                measurementId,
                sessionId,
                "Density",
                revisionId,
                timestamp,
                timestamp,
                revision,
                [revision],
                []
            );
        }
    }
}
