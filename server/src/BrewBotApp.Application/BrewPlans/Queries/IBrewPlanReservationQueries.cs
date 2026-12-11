using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewPlans.Queries;

public interface IBrewPlanReservationQueries
{
    Task<QueryResult<BrewPlanCoverage>> GetPlanCoverageAsync(
        BrewPlanCoverageQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<BrewPlanReservationsDetails>> GetPlanReservationsAsync(
        BrewPlanReservationsQuery query,
        CancellationToken cancellationToken = default
    );
}
