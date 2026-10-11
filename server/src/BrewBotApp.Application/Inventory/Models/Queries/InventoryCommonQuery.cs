namespace BrewBotApp.Application.Inventory.Models.Queries;

public sealed record InventoryCommonQuery(
    bool IncludeArchived = false,
    bool IncludeEmpty = false,
    int Offset = 0,
    int Limit = 50
);
