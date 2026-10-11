using BrewBotApp.Application.Inventory.Models.Filters;

namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventoryPackagePage(
    IReadOnlyList<InventoryPackageSummary> Items,
    InventoryPackageFilter Query,
    int TotalRows,
    bool HasMore
);
