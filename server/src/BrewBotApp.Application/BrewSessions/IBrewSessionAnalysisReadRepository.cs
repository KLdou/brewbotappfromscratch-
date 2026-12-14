using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewSessions;

public interface IBrewSessionAnalysisReadRepository
{
    Task<QueryResult<BrewSessionForecastSourceContext>> LoadForecastSourceAsync(
        Guid ownerId,
        Guid brewSessionId,
        bool includeArchived,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<BrewSessionTimelinePage>> ListSessionTimelineAsync(
        Guid ownerId,
        BrewSessionTimelineQuery query,
        CancellationToken cancellationToken = default
    );
}
