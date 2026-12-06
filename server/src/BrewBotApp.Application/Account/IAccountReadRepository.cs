using BrewBotApp.Application.Account.Models.Results;

namespace BrewBotApp.Application.Account;

public interface IAccountReadRepository
{
    Task<AccountProfileDetails?> GetProfileAsync(
        Guid ownerId,
        CancellationToken cancellationToken = default
    );
}
