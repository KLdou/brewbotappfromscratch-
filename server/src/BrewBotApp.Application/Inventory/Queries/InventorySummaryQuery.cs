namespace BrewBotApp.Application.Inventory.Queries;

public sealed record InventorySummaryQuery(
    string? IngredientKind = null,
    Guid? CanonicalIngredientId = null,
    bool IncludeArchived = false,
    bool IncludeEmpty = false,
    int Offset = 0,
    int Limit = 50
);
