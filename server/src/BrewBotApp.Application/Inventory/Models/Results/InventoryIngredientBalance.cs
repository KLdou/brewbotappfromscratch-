using BrewBotApp.Application.Common.Models.Ingredients;

namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventoryIngredientBalance(
    IngredientIdentity Ingredient,
    Guid? InventoryItemId,
    string Name,
    string Unit,
    decimal Amount,
    long PackageCount
);
