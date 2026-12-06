namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record ArchiveInventoryPackageResult(
    Guid OperationId,
    Guid PackageId,
    DateTimeOffset ArchivedAt,
    long PackageConcurrencyVersion,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
