using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory.Packages;

public interface IInventoryPackageQueries
{
    Task<QueryResult<InventoryPackagePage>> ListPackagesAsync(
        InventoryPackageFilter query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<InventoryPackageDetails>> GetPackageAsync(
        InventoryPackageQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<InventoryPackageHistoryPage>> ListPackageHistoryAsync(
        InventoryPackageHistoryQuery query,
        CancellationToken cancellationToken = default
    );
}
