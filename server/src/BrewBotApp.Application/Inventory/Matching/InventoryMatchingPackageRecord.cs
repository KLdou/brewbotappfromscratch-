using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory.Matching;

public sealed record InventoryMatchingPackageRecord(
    InventoryPackageDetails Details,
    Guid CanonicalIngredientId,
    string CanonicalName,
    string CanonicalKind
);
