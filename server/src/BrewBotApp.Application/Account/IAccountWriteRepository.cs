using BrewBotApp.Application.Account.Models.Commands;
using BrewBotApp.Application.Account.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.Account;

public interface IAccountWriteRepository
{
    Task<CommandResult<UpdateAccountProfileResult>> UpdateProfileAsync(
        Guid ownerId,
        PreparedAccountProfileUpdate update,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<UpdateAccountSettingsResult>> UpdateSettingsAsync(
        Guid ownerId,
        PreparedAccountSettingsUpdate update,
        CancellationToken cancellationToken = default
    );
}
