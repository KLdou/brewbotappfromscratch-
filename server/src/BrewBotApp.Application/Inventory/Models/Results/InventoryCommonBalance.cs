namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventoryCommonBalance(
    string? IngredientKind,
    Guid? RootIngredientId,
    string? RootName,
    string Unit,
    decimal Amount,
    long PackageCount,
    bool IsUnmapped
);
