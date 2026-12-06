using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory;

public interface IInventoryMappingRepository
{
    Task<CommandResult<MapInventoryPackageCanonicalResult>> MapPackageToCanonicalAsync(
        Guid ownerId,
        PreparedInventoryPackageMapping mapping,
        CancellationToken cancellationToken = default
    );
}
