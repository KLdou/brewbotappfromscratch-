namespace BrewBotApp.Application.Inventory.Models.Commands;

public sealed record PreparedInventoryPackageMapping(
    string IdempotencyKey,
    string RequestHash,
    Guid PackageId,
    Guid CanonicalIngredientId,
    long ExpectedConcurrencyVersion
);
