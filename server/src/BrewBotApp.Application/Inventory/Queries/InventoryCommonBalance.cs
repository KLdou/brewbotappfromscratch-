namespace BrewBotApp.Application.Inventory.Queries;

public sealed record InventoryCommonBalance(
    string? IngredientKind,
    Guid? RootIngredientId,
    string? RootName,
    string Unit,
    decimal Amount,
    long PackageCount,
    bool IsUnmapped
);
