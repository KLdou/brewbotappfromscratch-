using BrewBotApp.Application.Common.Models.Ingredients;

namespace BrewBotApp.Application.Inventory.Models.Filters;

public sealed record InventoryBalanceFilter(
    IReadOnlyList<IngredientIdentity>? Ingredients = null,
    bool IncludeArchived = false,
    bool IncludeEmpty = false
);
