using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory;

public interface IInventoryPackageWriteRepository
{
    Task<CommandResult<UpdateInventoryPackageResult>> UpdatePackageAsync(
        Guid ownerId,
        PreparedInventoryPackageUpdate update,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<ArchiveInventoryPackageResult>> ArchivePackageAsync(
        Guid ownerId,
        PreparedInventoryPackageArchive archive,
        CancellationToken cancellationToken = default
    );
}
