using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewSessions.Queries;

public interface IBrewSessionProgressQueries
{
    Task<QueryResult<BrewSessionProgress>> GetSessionProgressAsync(
        BrewSessionProgressQuery query,
        CancellationToken cancellationToken = default
    );
}
