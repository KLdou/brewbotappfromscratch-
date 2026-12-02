using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory;

public interface IInventoryBalanceRepository
{
    Task<CommandResult<CorrectInventoryPackageBalanceResult>> CorrectPackageBalanceAsync(
        Guid ownerId,
        PreparedInventoryBalanceCorrection correction,
        CancellationToken cancellationToken = default
    );
}
