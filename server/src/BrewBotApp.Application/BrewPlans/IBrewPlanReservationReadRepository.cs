using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewPlans;

public interface IBrewPlanReservationReadRepository
{
    Task<QueryResult<BrewPlanCoverage>> GetPlanCoverageAsync(
        Guid ownerId,
        BrewPlanCoverageQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<BrewPlanReservationsDetails>> GetPlanReservationsAsync(
        Guid ownerId,
        BrewPlanReservationsQuery query,
        CancellationToken cancellationToken = default
    );
}
