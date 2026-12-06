using BrewBotApp.Application.Account.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.Account.Queries;

public interface IAccountQueries
{
    Task<QueryResult<AccountProfileDetails>> GetProfileAsync(
        CancellationToken cancellationToken = default
    );
}
