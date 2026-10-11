using BrewBotApp.Application.Inventory.Models.Ingredients;

namespace BrewBotApp.Application.Inventory.Models.Queries;

public sealed record InventoryDetailedQuery(
    IReadOnlyList<InventoryIngredientReference>? Ingredients = null,
    bool IncludeArchived = false,
    bool IncludeEmpty = false,
    int Offset = 0,
    int Limit = 50
);
