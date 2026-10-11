using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory.Queries;

public interface IInventoryQueries
{
    Task<QueryResult<InventoryCommonPage>> GetCommonAsync(
        InventoryCommonQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<InventoryDetailedPage>> GetDetailedAsync(
        InventoryDetailedQuery query,
        CancellationToken cancellationToken = default
    );
}
