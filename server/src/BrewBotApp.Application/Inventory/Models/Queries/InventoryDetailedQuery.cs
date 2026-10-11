using BrewBotApp.Application.Common.Models.Ingredients;

namespace BrewBotApp.Application.Inventory.Models.Queries;

public sealed record InventoryDetailedQuery(
    IReadOnlyList<IngredientIdentity>? Ingredients = null,
    bool IncludeArchived = false,
    bool IncludeEmpty = false,
    int Offset = 0,
    int Limit = 50
);
