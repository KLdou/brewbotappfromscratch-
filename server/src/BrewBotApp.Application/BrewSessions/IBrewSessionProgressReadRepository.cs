using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewSessions;

public interface IBrewSessionProgressReadRepository
{
    Task<QueryResult<BrewSessionProgress>> GetSessionProgressAsync(
        Guid ownerId,
        BrewSessionProgressQuery query,
        CancellationToken cancellationToken = default
    );
}
