using BrewBotApp.Application.Common.Models.Ingredients;

namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventoryCommonBalance(
    IngredientIdentity RootIngredient,
    string? RootName,
    string Unit,
    decimal Amount,
    long PackageCount,
    bool IsUnmapped
);
