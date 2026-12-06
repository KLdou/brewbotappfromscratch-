namespace BrewBotApp.Application.Inventory.Models.Commands;

public sealed record ArchiveInventoryPackageCommand(
    string IdempotencyKey,
    Guid PackageId,
    long ExpectedConcurrencyVersion,
    string? Reason = null
);
