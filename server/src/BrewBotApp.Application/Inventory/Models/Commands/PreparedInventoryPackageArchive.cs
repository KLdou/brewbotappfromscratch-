namespace BrewBotApp.Application.Inventory.Models.Commands;

public sealed record PreparedInventoryPackageArchive(
    string IdempotencyKey,
    string RequestHash,
    Guid PackageId,
    long ExpectedConcurrencyVersion,
    string? Reason
);
