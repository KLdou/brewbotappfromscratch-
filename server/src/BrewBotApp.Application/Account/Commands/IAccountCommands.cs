using BrewBotApp.Application.Account.Models.Commands;
using BrewBotApp.Application.Account.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.Account.Commands;

public interface IAccountCommands
{
    Task<CommandResult<UpdateAccountProfileResult>> UpdateProfileAsync(
        UpdateAccountProfileCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<UpdateAccountSettingsResult>> UpdateSettingsAsync(
        UpdateAccountSettingsCommand command,
        CancellationToken cancellationToken = default
    );
}
