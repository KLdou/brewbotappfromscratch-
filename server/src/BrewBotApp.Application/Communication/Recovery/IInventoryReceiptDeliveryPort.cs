using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Communication.Recovery;

public sealed record InventoryReceiptDeliveryMessage(
    InventoryReceiptRoute TrustedRoute,
    long TelegramMessageId,
    Guid CorrelationId,
    long DeliveryFencingToken,
    RecordInventoryReceiptResult Receipt
);

public sealed record InventoryReceiptDeliveryAttemptResult(
    bool IsDelivered,
    string? FailureCode = null
)
{
    public static InventoryReceiptDeliveryAttemptResult Delivered() => new(true);

    public static InventoryReceiptDeliveryAttemptResult Failed(string? failureCode = null) =>
        new(false, failureCode);
}

public interface IInventoryReceiptDeliveryPort
{
    Task<InventoryReceiptDeliveryAttemptResult> DeliverAsync(
        InventoryReceiptDeliveryMessage message,
        CancellationToken cancellationToken = default
    );
}
