using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewPlans;

public interface IBrewPlanRepository
{
    Task<QueryResult<BrewPlanPage>> ListPlansAsync(
        Guid ownerId,
        BrewPlanListQuery query,
        CancellationToken cancellationToken = default
    );
    Task<QueryResult<BrewPlanDetails>> GetPlanAsync(
        Guid ownerId,
        BrewPlanDetailsQuery query,
        CancellationToken cancellationToken = default
    );
}
