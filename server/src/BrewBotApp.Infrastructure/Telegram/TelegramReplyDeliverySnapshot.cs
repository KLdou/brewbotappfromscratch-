namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Revalidated immutable snapshot required for a single Telegram plain-text reply send attempt.
/// Sensitive bot, lease token, route, and body values are redacted in <see cref="ToString"/>.
/// </summary>
internal sealed record TelegramReplyDeliverySnapshot(
    string BotKey,
    TelegramReplyDeliveryLeaseFence Fence,
    Guid InboxId,
    long ChatId,
    long SenderUserId,
    string PlainText
)
{
    public override string ToString()
    {
        var fenceDisplay = this.Fence?.ToString() ?? "null";
        var plainTextLength = this.PlainText?.Length ?? 0;

        return $"{nameof(TelegramReplyDeliverySnapshot)} {{ "
            + $"HasBotKey = {!string.IsNullOrEmpty(this.BotKey)}, "
            + $"{nameof(this.BotKey)} = [redacted], "
            + $"{nameof(this.Fence)} = {fenceDisplay}, "
            + $"{nameof(this.InboxId)} = {this.InboxId}, "
            + $"{nameof(this.ChatId)} = [redacted], "
            + $"{nameof(this.SenderUserId)} = [redacted], "
            + $"PlainTextLength = {plainTextLength}, "
            + $"{nameof(this.PlainText)} = [redacted] }}";
    }
}
