using BrewBotApp.Application.BrewMeasurements.Models.Queries;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewMeasurements;

public interface IBrewActualResultReadRepository
{
    Task<QueryResult<BrewActualResultCurrent>> GetCurrentAsync(
        Guid ownerId,
        BrewActualResultCurrentQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<BrewActualResultPage>> ListHistoryAsync(
        Guid ownerId,
        BrewActualResultHistoryQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<BrewActualResultDetails>> GetDetailsAsync(
        Guid ownerId,
        BrewActualResultDetailsQuery query,
        CancellationToken cancellationToken = default
    );
}
