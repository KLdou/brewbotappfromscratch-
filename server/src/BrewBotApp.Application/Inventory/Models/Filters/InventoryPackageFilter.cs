using BrewBotApp.Application.Common.Models.Ingredients;

namespace BrewBotApp.Application.Inventory.Models.Filters;

public sealed record InventoryPackageFilter(
    IReadOnlyList<IngredientIdentity>? Ingredients = null,
    bool IncludeArchived = false,
    int Offset = 0,
    int Limit = 50
);
