using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewPlans.Queries;

public sealed class BrewPlanResourcesQueries : IBrewPlanResourcesQueries
{
    private readonly IBrewPlanResourcesRepository repository;
    private readonly IQueryAccessService accessService;

    public BrewPlanResourcesQueries(
        IBrewPlanResourcesRepository repository,
        IQueryAccessService accessService
    )
    {
        this.repository = repository ?? throw new ArgumentNullException(nameof(repository));
        this.accessService =
            accessService ?? throw new ArgumentNullException(nameof(accessService));
    }

    public async Task<QueryResult<BrewPlanResources>> GetResourcesAsync(
        BrewPlanResourcesQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<BrewPlanResources>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<BrewPlanResources>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        if (query.BrewPlanId == Guid.Empty)
        {
            return QueryResult<BrewPlanResources>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "BrewPlanId")
            );
        }

        if (query.RevisionId == Guid.Empty)
        {
            return QueryResult<BrewPlanResources>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "RevisionId")
            );
        }

        return await this.repository.GetResourcesAsync(access.UserId, query, cancellationToken);
    }
}
