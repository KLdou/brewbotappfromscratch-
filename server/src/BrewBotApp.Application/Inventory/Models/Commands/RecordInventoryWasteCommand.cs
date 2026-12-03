namespace BrewBotApp.Application.Inventory.Models.Commands;

public sealed record RecordInventoryWasteCommand(
    string IdempotencyKey,
    Guid PackageId,
    decimal Amount,
    string Unit,
    long ExpectedConcurrencyVersion,
    InventoryWasteIntent Intent,
    string Reason,
    DateTimeOffset? OccurredAt = null
);
