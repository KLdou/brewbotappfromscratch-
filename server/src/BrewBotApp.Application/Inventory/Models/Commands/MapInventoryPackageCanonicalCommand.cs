namespace BrewBotApp.Application.Inventory.Models.Commands;

public sealed record MapInventoryPackageCanonicalCommand(
    string IdempotencyKey,
    Guid PackageId,
    Guid CanonicalIngredientId,
    long ExpectedConcurrencyVersion
);
