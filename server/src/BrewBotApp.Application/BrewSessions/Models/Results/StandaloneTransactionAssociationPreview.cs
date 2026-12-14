namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record StandaloneTransactionAssociationPreview(
    Guid InventoryTransactionId,
    Guid InventoryItemId,
    string PackageOriginalName,
    string TransactionKind,
    decimal TotalOutgoingAmount,
    decimal AlreadyAllocatedAmount,
    decimal RemainingAllocatableAmount,
    string Unit,
    DateTimeOffset? OccurredAt
);
