namespace BrewBotApp.Application.Inventory.Models.Filters;

public sealed record InventoryBalanceFilter(
    string? IngredientKind = null,
    Guid? CanonicalIngredientId = null,
    bool IncludeArchived = false,
    bool IncludeEmpty = false
);
