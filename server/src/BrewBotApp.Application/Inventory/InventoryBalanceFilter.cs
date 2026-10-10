namespace BrewBotApp.Application.Inventory;

public sealed record InventoryBalanceFilter(
    string? IngredientKind = null,
    Guid? CanonicalIngredientId = null,
    bool IncludeArchived = false,
    bool IncludeEmpty = false
);
