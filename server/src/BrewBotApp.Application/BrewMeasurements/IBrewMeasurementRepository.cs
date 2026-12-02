using BrewBotApp.Application.BrewMeasurements.Models.Queries;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewMeasurements;

public interface IBrewMeasurementRepository
{
    Task<QueryResult<BrewMeasurementPage>> ListMeasurementsAsync(
        Guid ownerId,
        BrewMeasurementListQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<BrewMeasurementDetails>> GetMeasurementAsync(
        Guid ownerId,
        BrewMeasurementDetailsQuery query,
        CancellationToken cancellationToken = default
    );
}
