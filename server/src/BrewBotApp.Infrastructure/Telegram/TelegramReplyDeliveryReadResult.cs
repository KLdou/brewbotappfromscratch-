namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Result returned when revalidating a claimed Telegram reply outbox entry before sending.
/// </summary>
internal sealed record TelegramReplyDeliveryReadResult(
    TelegramReplyDeliveryReadStatus Status,
    TelegramReplyDeliverySnapshot? Snapshot
)
{
    public override string ToString()
    {
        var snapshotDisplay = this.Snapshot?.ToString() ?? "null";

        return $"{nameof(TelegramReplyDeliveryReadResult)} {{ "
            + $"{nameof(this.Status)} = {this.Status}, "
            + $"{nameof(this.Snapshot)} = {snapshotDisplay} }}";
    }
}
