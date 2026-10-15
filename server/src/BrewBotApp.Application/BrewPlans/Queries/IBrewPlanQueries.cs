using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewPlans.Queries;

public interface IBrewPlanQueries
{
    Task<QueryResult<BrewPlanPage>> ListPlansAsync(
        BrewPlanListQuery query,
        CancellationToken cancellationToken = default
    );
    Task<QueryResult<BrewPlanDetails>> GetPlanAsync(
        BrewPlanDetailsQuery query,
        CancellationToken cancellationToken = default
    );
}
