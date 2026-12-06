using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory.Freshness;

public interface IInventoryFreshnessQueries
{
    Task<QueryResult<InventoryFreshnessPage>> ListFreshnessAlertsAsync(
        InventoryFreshnessQuery query,
        CancellationToken cancellationToken = default
    );
}
