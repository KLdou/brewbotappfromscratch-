namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record RecordInventoryWasteResult(
    RecordInventoryWasteStatus Status,
    Guid? OperationId,
    Guid PackageId,
    Guid? InventoryTransactionId,
    decimal PreviousAmount,
    decimal RequestedAmount,
    decimal? RemainingAmount,
    decimal? DeltaAmount,
    string Unit,
    long PackageConcurrencyVersion,
    DateTimeOffset? CommittedAt,
    bool WasReplayed,
    decimal? MissingPhysicalAmount,
    IReadOnlyList<InventoryBalanceShortfall> Shortfalls
);
