using BrewBotApp.Application.Inventory.Models.Ingredients;

namespace BrewBotApp.Application.Inventory.Models.Filters;

public sealed record InventoryBalanceFilter(
    IReadOnlyList<InventoryIngredientReference>? Ingredients = null,
    bool IncludeArchived = false,
    bool IncludeEmpty = false
);
