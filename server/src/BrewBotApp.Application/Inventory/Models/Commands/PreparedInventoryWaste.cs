namespace BrewBotApp.Application.Inventory.Models.Commands;

public sealed record PreparedInventoryWaste(
    string IdempotencyKey,
    string RequestHash,
    Guid PackageId,
    decimal Amount,
    string Unit,
    long ExpectedConcurrencyVersion,
    InventoryWasteIntent Intent,
    string Reason,
    DateTimeOffset? OccurredAt
);
