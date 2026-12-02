namespace BrewBotApp.Application.Inventory.Models.Commands;

public sealed record PreparedInventoryBalanceCorrection(
    string IdempotencyKey,
    string RequestHash,
    Guid PackageId,
    decimal RemainingAmount,
    string Unit,
    long ExpectedConcurrencyVersion,
    string Reason,
    DateTimeOffset? OccurredAt
);
