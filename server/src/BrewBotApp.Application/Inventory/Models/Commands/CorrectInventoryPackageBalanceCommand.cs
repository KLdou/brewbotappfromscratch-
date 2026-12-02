namespace BrewBotApp.Application.Inventory.Models.Commands;

public sealed record CorrectInventoryPackageBalanceCommand(
    string IdempotencyKey,
    Guid PackageId,
    decimal RemainingAmount,
    string Unit,
    long ExpectedConcurrencyVersion,
    string? Reason = null,
    DateTimeOffset? OccurredAt = null
);
