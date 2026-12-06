namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record MapInventoryPackageCanonicalResult(
    Guid OperationId,
    Guid PackageId,
    Guid MappingEventId,
    Guid? PreviousCanonicalIngredientId,
    string? PreviousCanonicalName,
    Guid NewCanonicalIngredientId,
    string NewCanonicalName,
    string? PreviousIngredientKind,
    string ResolvedIngredientKind,
    int UpdatedUsageCount,
    IReadOnlyList<AffectedInventoryReservation> AffectedReservations,
    long PackageConcurrencyVersion,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
