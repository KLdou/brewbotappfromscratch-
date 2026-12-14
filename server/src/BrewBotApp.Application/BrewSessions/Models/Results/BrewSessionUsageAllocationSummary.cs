namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionUsageAllocationSummary(
    Guid AllocationId,
    Guid InventoryItemId,
    Guid TransactionId,
    Guid OperationId,
    int LineNumber,
    decimal ConsumedDelta,
    string Kind,
    Guid? ReversesId,
    DateTimeOffset CreatedAt
);
