using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory.Packages;

public interface IInventoryPackageCommands
{
    Task<CommandResult<UpdateInventoryPackageResult>> UpdatePackageAsync(
        UpdateInventoryPackageCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<ArchiveInventoryPackageResult>> ArchivePackageAsync(
        ArchiveInventoryPackageCommand command,
        CancellationToken cancellationToken = default
    );
}
