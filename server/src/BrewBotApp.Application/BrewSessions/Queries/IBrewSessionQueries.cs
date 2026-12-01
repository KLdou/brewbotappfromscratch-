using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewSessions.Queries;

public interface IBrewSessionQueries
{
    Task<QueryResult<BrewSessionPage>> ListSessionsAsync(
        BrewSessionListQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<BrewSessionDetails>> GetSessionAsync(
        BrewSessionDetailsQuery query,
        CancellationToken cancellationToken = default
    );
}
