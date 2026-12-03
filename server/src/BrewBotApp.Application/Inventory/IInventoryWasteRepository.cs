using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory;

public interface IInventoryWasteRepository
{
    Task<CommandResult<RecordInventoryWasteResult>> RecordWasteAsync(
        Guid ownerId,
        PreparedInventoryWaste waste,
        CancellationToken cancellationToken = default
    );
}
