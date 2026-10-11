using BrewBotApp.Application.Inventory.Models.Queries;

namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventoryDetailedPage(
    IReadOnlyList<InventoryIngredientBalance> Items,
    InventoryDetailedQuery Query,
    int TotalRows,
    bool HasMore
);
