using BrewBotApp.Application.BrewMeasurements.Models.Queries;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewMeasurements.Queries;

public interface IBrewActualResultQueries
{
    Task<QueryResult<BrewActualResultCurrent>> GetCurrentAsync(
        BrewActualResultCurrentQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<BrewActualResultPage>> ListHistoryAsync(
        BrewActualResultHistoryQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<BrewActualResultDetails>> GetDetailsAsync(
        BrewActualResultDetailsQuery query,
        CancellationToken cancellationToken = default
    );
}
