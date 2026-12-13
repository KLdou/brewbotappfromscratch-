using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.BrewPlans.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.Tests.BrewPlans;

public sealed class BrewPlanResourcesQueriesTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid planId = Guid.Parse("0000000f-0000-0000-0000-000000000002");
    private static readonly Guid revisionId = Guid.Parse("00000010-0000-0000-0000-000000000002");

    [Fact]
    public async Task Cancellation_precedes_authentication_and_argument_validation()
    {
        var repository = new Repository();
        var service = Create(repository, Guid.Empty);
        using var source = new CancellationTokenSource();
        source.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            service.GetResourcesAsync(null!, source.Token)
        );
        Assert.Empty(repository.Calls);
    }

    [Fact]
    public async Task Authentication_precedes_validation_and_prevents_repository_access()
    {
        var repository = new Repository();
        var service = Create(repository, Guid.Empty);

        var result = await service.GetResourcesAsync(null!);

        Assert.Equal(new QueryError(QueryFailureKind.AuthenticationRequired), result.Error);
        Assert.Empty(repository.Calls);
    }

    [Theory]
    [InlineData("query")]
    [InlineData("BrewPlanId")]
    [InlineData("RevisionId")]
    public async Task Invalid_request_reports_the_first_field_without_repository_access(
        string field
    )
    {
        var repository = new Repository();
        var service = Create(repository, ownerId);
        var query = field switch
        {
            "query" => null,
            "BrewPlanId" => new BrewPlanResourcesQuery(Guid.Empty, Guid.Empty),
            "RevisionId" => new BrewPlanResourcesQuery(planId, Guid.Empty),
            _ => throw new ArgumentOutOfRangeException(nameof(field)),
        };

        var result = await service.GetResourcesAsync(query!);

        Assert.Equal(new QueryError(QueryFailureKind.InvalidRequest, field), result.Error);
        Assert.Empty(repository.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Successful_read_forwards_trusted_owner_selector_archive_flag_and_token(
        bool selectOld
    )
    {
        var repository = new Repository();
        var service = Create(repository, ownerId);
        var query = new BrewPlanResourcesQuery(planId, selectOld ? revisionId : null, selectOld);
        using var source = new CancellationTokenSource();

        var result = await service.GetResourcesAsync(query, source.Token);

        Assert.Same(repository.Result, result);
        Assert.True(result.IsSuccess);
        Assert.Equal((ownerId, query, source.Token), Assert.Single(repository.Calls));
    }

    [Fact]
    public async Task Repository_error_reaches_the_caller_without_changing_its_field()
    {
        var repository = new Repository
        {
            Result = QueryResult<BrewPlanResources>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "WaterAdditions")
            ),
        };

        var result = await Create(repository, ownerId)
            .GetResourcesAsync(new BrewPlanResourcesQuery(planId));

        Assert.Same(repository.Result, result);
        Assert.Single(repository.Calls);
    }

    private static BrewPlanResourcesQueries Create(Repository repository, Guid userId) =>
        new(repository, new QueryAccessService(new Actor(userId)));

    private sealed class Actor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId => userId;

        public bool CanMutateDomain => false;
    }

    private sealed class Repository : IBrewPlanResourcesRepository
    {
        public List<(
            Guid Owner,
            BrewPlanResourcesQuery Query,
            CancellationToken Token
        )> Calls { get; } = [];
        public QueryResult<BrewPlanResources> Result { get; init; } =
            QueryResult<BrewPlanResources>.Success(
                new BrewPlanResources(
                    new BrewPlanResourceContext(
                        planId,
                        revisionId,
                        1,
                        Guid.NewGuid(),
                        Guid.NewGuid(),
                        true,
                        false
                    ),
                    [],
                    []
                )
            );

        public Task<QueryResult<BrewPlanResources>> GetResourcesAsync(
            Guid userId,
            BrewPlanResourcesQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls.Add((userId, query, cancellationToken));
            return Task.FromResult(this.Result);
        }
    }
}
