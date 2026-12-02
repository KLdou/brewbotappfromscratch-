namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record RecordInventoryReceiptResult(
    Guid OperationId,
    Guid InventoryItemId,
    Guid InventoryTransactionId,
    decimal ReceivedAmount,
    string Unit,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
