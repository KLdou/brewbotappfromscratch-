using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory.Waste;

public interface IInventoryWasteCommands
{
    Task<CommandResult<RecordInventoryWasteResult>> RecordWasteAsync(
        RecordInventoryWasteCommand command,
        CancellationToken cancellationToken = default
    );
}
