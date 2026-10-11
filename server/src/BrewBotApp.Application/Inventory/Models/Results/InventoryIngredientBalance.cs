namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventoryIngredientBalance(
    Guid? CanonicalIngredientId,
    Guid? InventoryItemId,
    string Name,
    string? IngredientKind,
    string Unit,
    decimal Amount,
    long PackageCount
);
