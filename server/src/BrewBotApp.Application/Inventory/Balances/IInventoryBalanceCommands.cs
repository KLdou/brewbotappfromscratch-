using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory.Balances;

public interface IInventoryBalanceCommands
{
    Task<CommandResult<CorrectInventoryPackageBalanceResult>> CorrectPackageBalanceAsync(
        CorrectInventoryPackageBalanceCommand command,
        CancellationToken cancellationToken = default
    );
}
