namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventoryPackageMovement(
    Guid Id,
    Guid PackageId,
    Guid OperationId,
    string Kind,
    decimal AmountDelta,
    string Unit,
    string Reason,
    DateTimeOffset? OccurredAt,
    DateTimeOffset CreatedAt,
    Guid? CorrectionOfId
);
