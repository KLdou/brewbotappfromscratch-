using BrewBotApp.Application.Inventory.Models.Queries;

namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventoryPackageHistoryPage(
    Guid PackageId,
    string Unit,
    IReadOnlyList<InventoryPackageMovement> Items,
    InventoryPackageHistoryQuery Query,
    int TotalRows,
    bool HasMore
);
