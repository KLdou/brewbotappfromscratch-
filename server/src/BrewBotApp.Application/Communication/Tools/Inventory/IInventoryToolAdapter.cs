using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Communication.Tools.Inventory;

public interface IInventoryToolAdapter
{
    Task<QueryResult<InventoryDetailedPage>> GetDetailedAsync(
        InventoryDetailedQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<InventoryPackageHistoryPage>> ListPackageHistoryAsync(
        InventoryPackageHistoryQuery query,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<RecordInventoryReceiptResult>> RecordReceiptAsync(
        InventoryReceiptArguments arguments,
        string idempotencyKey,
        CancellationToken cancellationToken = default
    );
}
