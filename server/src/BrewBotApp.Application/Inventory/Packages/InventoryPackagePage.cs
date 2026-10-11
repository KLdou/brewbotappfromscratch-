namespace BrewBotApp.Application.Inventory.Packages;

public sealed record InventoryPackagePage(
    IReadOnlyList<InventoryPackageSummary> Items,
    InventoryPackageFilter Query,
    int TotalRows,
    bool HasMore
);
