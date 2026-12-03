using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory;

public interface IInventoryRepository
{
    Task<IReadOnlyList<InventoryIngredientBalance>> ListIngredientBalancesAsync(
        Guid ownerId,
        InventoryBalanceFilter filter,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<InventoryPackageSummary>> ListPackagesAsync(
        Guid ownerId,
        InventoryPackageFilter filter,
        CancellationToken cancellationToken = default
    );

    Task<InventoryPackageDetails?> GetPackageAsync(
        Guid ownerId,
        Guid packageId,
        bool includeArchived = false,
        CancellationToken cancellationToken = default
    );

    Task<InventoryPackageHistoryPage?> GetPackageHistoryAsync(
        Guid ownerId,
        InventoryPackageHistoryQuery query,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<InventoryReservationSnapshot>> ListActiveReservationsAsync(
        Guid ownerId,
        InventoryReservationFilter filter,
        CancellationToken cancellationToken = default
    );

    Task<int> CountPackagesAsync(
        Guid ownerId,
        InventoryPackageFilter filter,
        CancellationToken cancellationToken = default
    );

    Task<int> CountActiveReservationsAsync(
        Guid ownerId,
        InventoryReservationFilter filter,
        CancellationToken cancellationToken = default
    );
}
