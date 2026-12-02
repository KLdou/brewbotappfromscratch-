using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory;

public interface IInventoryReceiptRepository
{
    Task<CommandResult<RecordInventoryReceiptResult>> RecordReceiptAsync(
        Guid ownerId,
        PreparedInventoryReceipt receipt,
        CancellationToken cancellationToken = default
    );
}
