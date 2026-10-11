using BrewBotApp.Application.Inventory.Models.Ingredients;

namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventoryCommonBalance(
    InventoryIngredientReference RootIngredient,
    string? RootName,
    string Unit,
    decimal Amount,
    long PackageCount,
    bool IsUnmapped
);
