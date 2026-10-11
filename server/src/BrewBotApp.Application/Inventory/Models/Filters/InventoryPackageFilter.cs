namespace BrewBotApp.Application.Inventory.Models.Filters;

public sealed record InventoryPackageFilter(
    Guid? CanonicalIngredientId = null,
    string? IngredientKind = null,
    bool IncludeArchived = false,
    int Offset = 0,
    int Limit = 50
);
