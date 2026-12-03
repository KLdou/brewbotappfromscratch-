namespace BrewBotApp.Application.Inventory.Models.Queries;

public sealed record InventoryPackageHistoryQuery(
    Guid PackageId,
    bool IncludeArchived = false,
    int Offset = 0,
    int Limit = 50
);
