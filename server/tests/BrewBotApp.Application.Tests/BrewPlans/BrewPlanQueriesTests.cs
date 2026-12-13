// Requirements-derived Codex tests.
using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.BrewPlans.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;

namespace BrewBotApp.Application.Tests.BrewPlans;

public sealed class BrewPlanQueriesTests
{
    private static readonly Guid owner = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid plan = Guid.Parse("0000000f-0000-0000-0000-000000000003");
    private static readonly Guid oldRevision = Guid.Parse("00000010-0000-0000-0000-000000000004");

    [Theory]
    [InlineData(-1, 0, "Offset")]
    [InlineData(0, 0, "Limit")]
    [InlineData(0, 201, "Limit")]
    public async Task Pagination_error_precedes_text_and_status_errors(
        int offset,
        int limit,
        string field
    )
    {
        var repository = new Repository();
        var result = await Create(repository)
            .ListPlansAsync(
                new BrewPlanListQuery(new string('a', 201), ["Ready"], Offset: offset, Limit: limit)
            );
        Assert.Equal(new QueryError(QueryFailureKind.InvalidRequest, field), result.Error);
        Assert.Equal(0, repository.CallCount);
    }

    [Fact]
    public async Task Text_error_precedes_status_error()
    {
        var repository = new Repository();
        var result = await Create(repository)
            .ListPlansAsync(new BrewPlanListQuery(" " + new string('a', 201) + " ", ["Ready"]));
        Assert.Equal(new QueryError(QueryFailureKind.InvalidRequest, "Text"), result.Error);
        Assert.Equal(0, repository.CallCount);
    }

    [Theory]
    [InlineData("Ready")]
    [InlineData(" ")]
    [InlineData(null)]
    public async Task Unknown_blank_or_null_status_is_invalid(string? status)
    {
        var repository = new Repository();
        var result = await Create(repository)
            .ListPlansAsync(new BrewPlanListQuery(Statuses: [status!]));
        Assert.Equal(new QueryError(QueryFailureKind.InvalidRequest, "Statuses"), result.Error);
        Assert.Equal(0, repository.CallCount);
    }

    [Fact]
    public async Task Status_limit_is_checked_before_deduplication()
    {
        var repository = new Repository();
        var result = await Create(repository)
            .ListPlansAsync(
                new BrewPlanListQuery(Statuses: Enumerable.Repeat("Draft", 6).ToArray())
            );
        Assert.Equal(new QueryError(QueryFailureKind.InvalidRequest, "Statuses"), result.Error);
        Assert.Equal(0, repository.CallCount);
    }

    [Fact]
    public async Task Canonical_status_snapshot_preserves_first_order_and_is_detached_from_caller()
    {
        var repository = new Repository();
        var statuses = new[] { " planned ", "DRAFT", "Planned", " completed ", "draft" };
        var result = await Create(repository)
            .ListPlansAsync(new BrewPlanListQuery("  %_!\\  ", statuses, true, 3, 200));
        statuses[0] = "Ready";
        Assert.True(result.IsSuccess);
        Assert.Equal(new[] { "Planned", "Draft", "Completed" }, repository.ListQuery!.Statuses);
        Assert.NotSame(statuses, repository.ListQuery.Statuses);
        Assert.Equal("%_!\\", repository.ListQuery.Text);
        Assert.True(repository.ListQuery.IncludeArchived);
        Assert.Equal(3, repository.ListQuery.Offset);
        Assert.Equal(200, repository.ListQuery.Limit);
        Assert.Equal(owner, repository.OwnerId);
        Assert.Equal(repository.ListQuery, result.Value!.Query);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \t ")]
    public async Task Empty_text_is_normalized_to_absent(string? text)
    {
        var repository = new Repository();
        var result = await Create(repository).ListPlansAsync(new BrewPlanListQuery(Text: text));
        Assert.True(result.IsSuccess);
        Assert.Null(repository.ListQuery!.Text);
        Assert.Equal(1, repository.CallCount);
    }

    [Fact]
    public async Task Missing_actor_wins_over_invalid_or_null_query()
    {
        var repository = new Repository();
        var queries = Create(repository, Guid.Empty);
        Assert.Equal(
            QueryFailureKind.AuthenticationRequired,
            (await queries.ListPlansAsync(null!)).Error!.Kind
        );
        Assert.Equal(
            QueryFailureKind.AuthenticationRequired,
            (await queries.GetPlanAsync(null!)).Error!.Kind
        );
        Assert.Equal(0, repository.CallCount);
    }

    [Fact]
    public async Task Precancelled_call_does_not_reach_repository_even_for_missing_actor()
    {
        var repository = new Repository();
        var queries = Create(repository, Guid.Empty);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.ListPlansAsync(null!, cancelled.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.GetPlanAsync(null!, cancelled.Token)
        );
        Assert.Equal(0, repository.CallCount);
    }

    [Fact]
    public async Task Empty_plan_id_is_rejected_before_empty_revision()
    {
        var repository = new Repository();
        var result = await Create(repository)
            .GetPlanAsync(new BrewPlanDetailsQuery(Guid.Empty, Guid.Empty));
        Assert.Equal(new QueryError(QueryFailureKind.InvalidRequest, "BrewPlanId"), result.Error);
        Assert.Equal(0, repository.CallCount);
    }

    [Fact]
    public async Task Explicit_empty_revision_is_invalid()
    {
        var repository = new Repository();
        var result = await Create(repository)
            .GetPlanAsync(new BrewPlanDetailsQuery(plan, Guid.Empty));
        Assert.Equal(new QueryError(QueryFailureKind.InvalidRequest, "RevisionId"), result.Error);
        Assert.Equal(0, repository.CallCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Current_or_explicit_old_selector_is_forwarded_with_trusted_owner(
        bool selectOld
    )
    {
        var repository = new Repository();
        var query = new BrewPlanDetailsQuery(plan, selectOld ? oldRevision : null, true);
        using var cancellation = new CancellationTokenSource();
        var result = await Create(repository).GetPlanAsync(query, cancellation.Token);
        Assert.Equal(QueryFailureKind.NotFound, result.Error!.Kind);
        Assert.Equal(owner, repository.OwnerId);
        Assert.Equal(query, repository.DetailQuery);
        Assert.Equal(cancellation.Token, repository.Cancellation);
        Assert.Equal(1, repository.CallCount);
    }

    [Fact]
    public async Task Authenticated_null_queries_return_query_field_without_repository_access()
    {
        var repository = new Repository();
        var queries = Create(repository);
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "query"),
            (await queries.ListPlansAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "query"),
            (await queries.GetPlanAsync(null!)).Error
        );
        Assert.Equal(0, repository.CallCount);
    }

    [Fact]
    public async Task Maximum_text_limit_and_default_paging_are_forwarded_without_permission_grants()
    {
        var repository = new Repository();
        var result = await Create(repository)
            .ListPlansAsync(new BrewPlanListQuery(" " + new string('x', 200) + " "));
        Assert.True(result.IsSuccess);
        Assert.Equal(new string('x', 200), repository.ListQuery!.Text);
        Assert.Equal(0, repository.ListQuery.Offset);
        Assert.Equal(50, repository.ListQuery.Limit);
        Assert.False(repository.ListQuery.IncludeArchived);
        Assert.Equal(owner, repository.OwnerId);
    }

    [Theory]
    [InlineData(QueryFailureKind.InvalidData, "CurrentRevisionId")]
    [InlineData(QueryFailureKind.InvalidData, "FrozenRevisionId")]
    [InlineData(QueryFailureKind.InvalidData, "RevisionId")]
    [InlineData(QueryFailureKind.InvalidData, "Ingredients")]
    [InlineData(QueryFailureKind.InvalidData, "Steps")]
    [InlineData(QueryFailureKind.InvalidData, "SessionReference")]
    [InlineData(QueryFailureKind.NotFound, null)]
    public async Task Repository_detail_errors_are_preserved_exactly(
        QueryFailureKind kind,
        string? field
    )
    {
        var expected = QueryResult<BrewPlanDetails>.Failure(new QueryError(kind, field));
        var repository = new Repository { DetailResult = expected };
        var result = await Create(repository).GetPlanAsync(new BrewPlanDetailsQuery(plan));
        Assert.Same(expected, result);
        Assert.Equal(1, repository.CallCount);
        Assert.Equal(owner, repository.OwnerId);
    }

    [Theory]
    [InlineData("\0")]
    [InlineData(" \0 ")]
    [InlineData("plan\0a")]
    public async Task Null_character_in_text_is_invalid(string text)
    {
        var repository = new Repository();
        var result = await Create(repository).ListPlansAsync(new BrewPlanListQuery(Text: text));
        Assert.Equal(new QueryError(QueryFailureKind.InvalidRequest, "Text"), result.Error);
        Assert.Equal(0, repository.CallCount);
    }

    [Fact]
    public async Task Repository_list_error_and_cancellation_token_are_preserved()
    {
        var expected = QueryResult<BrewPlanPage>.Failure(
            new QueryError(QueryFailureKind.InvalidData, "CurrentRevisionId")
        );
        var repository = new Repository { ListResult = expected };
        using var source = new CancellationTokenSource();
        var result = await Create(repository).ListPlansAsync(new BrewPlanListQuery(), source.Token);
        Assert.Same(expected, result);
        Assert.Equal(source.Token, repository.Cancellation);
    }

    private static BrewPlanQueries Create(Repository repository, Guid? actorId = null) =>
        new(
            repository,
            new QueryAccessService(new Actor(actorId ?? owner)),
            new QueryRequestValidator()
        );

    private sealed record Actor(Guid UserId, bool CanMutateDomain = false)
        : IApplicationActorContext;

    private sealed class Repository : IBrewPlanRepository
    {
        public int CallCount { get; private set; }
        public Guid OwnerId { get; private set; }
        public BrewPlanListQuery? ListQuery { get; private set; }
        public BrewPlanDetailsQuery? DetailQuery { get; private set; }
        public CancellationToken Cancellation { get; private set; }
        public QueryResult<BrewPlanPage>? ListResult { get; set; }
        public QueryResult<BrewPlanDetails> DetailResult { get; set; } =
            QueryResult<BrewPlanDetails>.Failure(new QueryError(QueryFailureKind.NotFound));

        public Task<QueryResult<BrewPlanPage>> ListPlansAsync(
            Guid ownerId,
            BrewPlanListQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.OwnerId = ownerId;
            this.ListQuery = query;
            this.Cancellation = cancellationToken;
            return Task.FromResult(
                this.ListResult
                    ?? QueryResult<BrewPlanPage>.Success(new BrewPlanPage(query, [], 0, false))
            );
        }

        public Task<QueryResult<BrewPlanDetails>> GetPlanAsync(
            Guid ownerId,
            BrewPlanDetailsQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.OwnerId = ownerId;
            this.DetailQuery = query;
            this.Cancellation = cancellationToken;
            return Task.FromResult(this.DetailResult);
        }
    }
}
