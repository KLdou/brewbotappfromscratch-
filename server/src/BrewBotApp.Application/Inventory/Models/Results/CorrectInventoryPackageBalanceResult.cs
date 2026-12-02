namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record CorrectInventoryPackageBalanceResult(
    Guid OperationId,
    Guid PackageId,
    Guid InventoryTransactionId,
    decimal PreviousAmount,
    decimal CorrectedAmount,
    decimal DeltaAmount,
    string Unit,
    long ResultingConcurrencyVersion,
    DateTimeOffset CommittedAt,
    bool WasReplayed,
    IReadOnlyList<InventoryBalanceShortfall> Shortfalls
);
