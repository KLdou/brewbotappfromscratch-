using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewSessions.Queries;

public interface IBrewSessionAnalysisQueries
{
    Task<QueryResult<BrewSessionActualForecast>> ForecastActualCompositionAsync(
        BrewSessionActualForecastQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<BrewSessionTimelinePage>> ListSessionTimelineAsync(
        BrewSessionTimelineQuery query,
        CancellationToken cancellationToken = default
    );
}
