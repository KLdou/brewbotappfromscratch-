using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.BrewPlans.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.Tests.BrewPlans;

public sealed class BrewPlanReservationQueriesTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid planId = Guid.Parse("22222222-2222-2222-2222-222222222201");
    private static readonly Guid revisionId = Guid.Parse("22222222-2222-2222-2222-222222222202");
    private static readonly Guid ingredientId = Guid.Parse("22222222-2222-2222-2222-222222222203");

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var repo = new FakeReservationReadRepo();
        var access = new FakeQueryAccessService(ownerId);

        Assert.Throws<ArgumentNullException>(() => new BrewPlanReservationQueries(null!, access));
        Assert.Throws<ArgumentNullException>(() => new BrewPlanReservationQueries(repo, null!));
    }

    [Fact]
    public async Task Queries_check_cancellation_and_authentication_before_repository()
    {
        var repo = new FakeReservationReadRepo();
        var authed = new BrewPlanReservationQueries(repo, new FakeQueryAccessService(ownerId));
        var unauthed = new BrewPlanReservationQueries(repo, new FakeQueryAccessService(Guid.Empty));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.GetPlanCoverageAsync(new BrewPlanCoverageQuery(planId), cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.GetPlanReservationsAsync(new BrewPlanReservationsQuery(planId), cts.Token)
        );

        var unauthCoverage = await unauthed.GetPlanCoverageAsync(new BrewPlanCoverageQuery(planId));
        Assert.False(unauthCoverage.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, unauthCoverage.Error!.Kind);

        var unauthRes = await unauthed.GetPlanReservationsAsync(
            new BrewPlanReservationsQuery(planId)
        );
        Assert.False(unauthRes.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, unauthRes.Error!.Kind);

        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task Queries_validate_inputs_before_calling_repository()
    {
        var repo = new FakeReservationReadRepo();
        var queries = new BrewPlanReservationQueries(repo, new FakeQueryAccessService(ownerId));

        var nullCov = await queries.GetPlanCoverageAsync(null!);
        Assert.False(nullCov.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, nullCov.Error!.Kind);
        Assert.Equal("query", nullCov.Error.Field);

        var emptyCovPlan = await queries.GetPlanCoverageAsync(
            new BrewPlanCoverageQuery(Guid.Empty)
        );
        Assert.False(emptyCovPlan.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, emptyCovPlan.Error!.Kind);
        Assert.Equal("BrewPlanId", emptyCovPlan.Error.Field);

        var emptyCovRev = await queries.GetPlanCoverageAsync(
            new BrewPlanCoverageQuery(planId, Guid.Empty)
        );
        Assert.False(emptyCovRev.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, emptyCovRev.Error!.Kind);
        Assert.Equal("RevisionId", emptyCovRev.Error.Field);

        var nullRes = await queries.GetPlanReservationsAsync(null!);
        Assert.False(nullRes.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, nullRes.Error!.Kind);
        Assert.Equal("query", nullRes.Error.Field);

        var emptyResPlan = await queries.GetPlanReservationsAsync(
            new BrewPlanReservationsQuery(Guid.Empty)
        );
        Assert.False(emptyResPlan.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, emptyResPlan.Error!.Kind);
        Assert.Equal("BrewPlanId", emptyResPlan.Error.Field);

        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task Queries_forward_validated_requests_to_repository()
    {
        var repo = new FakeReservationReadRepo();
        var queries = new BrewPlanReservationQueries(repo, new FakeQueryAccessService(ownerId));

        var covQuery = new BrewPlanCoverageQuery(planId, revisionId, IncludeArchived: true);
        var covResult = await queries.GetPlanCoverageAsync(covQuery);
        Assert.True(covResult.IsSuccess);
        Assert.Equal(ownerId, repo.LastOwnerId);
        Assert.Equal(covQuery, repo.LastCoverageQuery);

        var resQuery = new BrewPlanReservationsQuery(
            planId,
            IncludeInactive: false,
            IncludeArchivedPlan: true,
            IncludeEvents: true
        );
        var resResult = await queries.GetPlanReservationsAsync(resQuery);
        Assert.True(resResult.IsSuccess);
        Assert.Equal(ownerId, repo.LastOwnerId);
        Assert.Equal(resQuery, repo.LastReservationsQuery);
    }

    private sealed class FakeQueryAccessService(Guid userId) : IQueryAccessService
    {
        public (Guid UserId, QueryError? Error) CheckAccess(
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            return userId == Guid.Empty
                ? (Guid.Empty, new QueryError(QueryFailureKind.AuthenticationRequired))
                : (userId, null);
        }
    }

    private sealed class FakeReservationReadRepo : IBrewPlanReservationReadRepository
    {
        public int CallCount { get; private set; }
        public Guid LastOwnerId { get; private set; }
        public BrewPlanCoverageQuery? LastCoverageQuery { get; private set; }
        public BrewPlanReservationsQuery? LastReservationsQuery { get; private set; }

        public Task<QueryResult<BrewPlanCoverage>> GetPlanCoverageAsync(
            Guid ownerId,
            BrewPlanCoverageQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastOwnerId = ownerId;
            this.LastCoverageQuery = query;
            return Task.FromResult(
                QueryResult<BrewPlanCoverage>.Success(
                    new BrewPlanCoverage(
                        query.BrewPlanId,
                        "Draft",
                        query.RevisionId ?? revisionId,
                        1,
                        true,
                        false,
                        [
                            new BrewPlanIngredientCoverageLine(
                                ingredientId,
                                0,
                                "Pilsner",
                                new IngredientIdentity("Malt", null),
                                null,
                                null,
                                "Mash",
                                "Tracked",
                                5000m,
                                "g",
                                5000m,
                                0m,
                                0m,
                                0m,
                                5000m,
                                0m,
                                0m,
                                null,
                                null,
                                null,
                                "Sufficient"
                            ),
                        ],
                        1,
                        0,
                        0,
                        1
                    )
                )
            );
        }

        public Task<QueryResult<BrewPlanReservationsDetails>> GetPlanReservationsAsync(
            Guid ownerId,
            BrewPlanReservationsQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastOwnerId = ownerId;
            this.LastReservationsQuery = query;
            return Task.FromResult(
                QueryResult<BrewPlanReservationsDetails>.Success(
                    new BrewPlanReservationsDetails(
                        query.BrewPlanId,
                        "Plan",
                        "Planned",
                        revisionId,
                        []
                    )
                )
            );
        }
    }
}
