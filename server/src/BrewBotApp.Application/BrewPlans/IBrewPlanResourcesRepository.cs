using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewPlans;

public interface IBrewPlanResourcesRepository
{
    Task<QueryResult<BrewPlanResources>> GetResourcesAsync(
        Guid ownerId,
        BrewPlanResourcesQuery query,
        CancellationToken cancellationToken = default
    );
}
