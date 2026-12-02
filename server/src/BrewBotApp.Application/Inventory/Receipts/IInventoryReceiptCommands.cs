using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory.Receipts;

public interface IInventoryReceiptCommands
{
    Task<CommandResult<RecordInventoryReceiptResult>> RecordReceiptAsync(
        RecordInventoryReceiptCommand command,
        CancellationToken cancellationToken = default
    );
}
