namespace BrewBotApp.Application.Inventory.Models.Ingredients;

public sealed record InventoryIngredientReference(
    string? IngredientKind = null,
    Guid? CanonicalIngredientId = null
);
