using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewSessions;

public interface IBrewSessionRepository
{
    Task<QueryResult<BrewSessionPage>> ListSessionsAsync(
        Guid ownerId,
        BrewSessionListQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<BrewSessionDetails>> GetSessionAsync(
        Guid ownerId,
        BrewSessionDetailsQuery query,
        CancellationToken cancellationToken = default
    );
}
