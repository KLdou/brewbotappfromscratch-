using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory.Mapping;

public interface IInventoryMappingCommands
{
    Task<CommandResult<MapInventoryPackageCanonicalResult>> MapPackageToCanonicalAsync(
        MapInventoryPackageCanonicalCommand command,
        CancellationToken cancellationToken = default
    );
}
