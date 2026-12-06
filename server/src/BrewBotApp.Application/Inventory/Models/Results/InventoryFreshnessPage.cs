using BrewBotApp.Application.Inventory.Models.Queries;

namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventoryFreshnessPage(
    DateOnly AsOfDate,
    int ExpiringWithinDays,
    IReadOnlyList<InventoryFreshnessAlertItem> Items,
    InventoryFreshnessQuery Query,
    int TotalRows,
    bool HasMore
);
