using BrewBotApp.Application.Communication.Recovery;

namespace BrewBotApp.Application.Tests.Communication.Recovery;

internal sealed class RecordingInventoryReceiptDeliveryPort : IInventoryReceiptDeliveryPort
{
    private readonly object gate = new();
    private readonly List<InventoryReceiptDeliveryMessage> deliveredMessages = [];
    private readonly List<string> eventLog;
    private readonly Queue<
        Func<
            InventoryReceiptDeliveryMessage,
            CancellationToken,
            Task<InventoryReceiptDeliveryAttemptResult>
        >
    > scriptedHandlers = new();

    public RecordingInventoryReceiptDeliveryPort(List<string>? eventLog = null)
    {
        this.eventLog = eventLog ?? [];
    }

    public IReadOnlyList<InventoryReceiptDeliveryMessage> Messages
    {
        get
        {
            lock (this.gate)
            {
                return [.. this.deliveredMessages];
            }
        }
    }

    public void EnqueueHandler(
        Func<
            InventoryReceiptDeliveryMessage,
            CancellationToken,
            Task<InventoryReceiptDeliveryAttemptResult>
        > handler
    )
    {
        lock (this.gate)
        {
            this.scriptedHandlers.Enqueue(handler);
        }
    }

    public Task<InventoryReceiptDeliveryAttemptResult> DeliverAsync(
        InventoryReceiptDeliveryMessage message,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        Func<
            InventoryReceiptDeliveryMessage,
            CancellationToken,
            Task<InventoryReceiptDeliveryAttemptResult>
        >? handler;
        lock (this.gate)
        {
            this.deliveredMessages.Add(message);
            this.eventLog.Add("delivery:send");
            handler = this.scriptedHandlers.Count > 0 ? this.scriptedHandlers.Dequeue() : null;
        }

        if (handler is not null)
        {
            return handler(message, cancellationToken);
        }

        return Task.FromResult(InventoryReceiptDeliveryAttemptResult.Delivered());
    }
}
