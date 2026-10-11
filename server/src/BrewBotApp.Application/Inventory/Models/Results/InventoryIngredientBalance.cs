using BrewBotApp.Application.Inventory.Models.Ingredients;

namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventoryIngredientBalance(
    InventoryIngredientReference Ingredient,
    Guid? InventoryItemId,
    string Name,
    string Unit,
    decimal Amount,
    long PackageCount
);
