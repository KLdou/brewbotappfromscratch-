using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewPlans.Queries;

public interface IBrewPlanResourcesQueries
{
    Task<QueryResult<BrewPlanResources>> GetResourcesAsync(
        BrewPlanResourcesQuery query,
        CancellationToken cancellationToken = default
    );
}
