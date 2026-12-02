using BrewBotApp.Application.BrewMeasurements.Models.Queries;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewMeasurements.Queries;

public interface IBrewMeasurementQueries
{
    Task<QueryResult<BrewMeasurementPage>> ListMeasurementsAsync(
        BrewMeasurementListQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<BrewMeasurementDetails>> GetMeasurementAsync(
        BrewMeasurementDetailsQuery query,
        CancellationToken cancellationToken = default
    );
}
