using BrewBotApp.Application.Common.Queries;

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
}
