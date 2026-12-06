using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory;

public interface IInventoryFreshnessRepository
{
    Task<string?> GetOwnerTimeZoneAsync(
        Guid ownerId,
        CancellationToken cancellationToken = default
    );

    Task<int> CountFreshnessAlertsAsync(
        Guid ownerId,
        InventoryFreshnessFilter filter,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<InventoryFreshnessAlertItem>> ListFreshnessAlertsAsync(
        Guid ownerId,
        InventoryFreshnessFilter filter,
        CancellationToken cancellationToken = default
    );
}
