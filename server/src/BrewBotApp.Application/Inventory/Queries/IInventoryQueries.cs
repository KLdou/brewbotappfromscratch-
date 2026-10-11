using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory.Queries;

public interface IInventoryQueries
{
    Task<QueryResult<InventorySummaryPage<InventoryCommonBalance>>> GetCommonAsync(
        InventorySummaryQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<InventorySummaryPage<InventoryIngredientBalance>>> GetDetailedAsync(
        InventorySummaryQuery query,
        CancellationToken cancellationToken = default
    );
}
