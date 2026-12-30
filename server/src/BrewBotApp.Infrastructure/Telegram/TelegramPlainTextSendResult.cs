namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Typed result of a single plain-text Telegram send call, containing no raw transport error text.
/// </summary>
internal sealed record TelegramPlainTextSendResult(
    TelegramPlainTextSendStatus Status,
    long? TelegramMessageId
)
{
    public override string ToString()
    {
        var messageIdDisplay = this.TelegramMessageId.HasValue
            ? this.TelegramMessageId.Value.ToString(
                System.Globalization.CultureInfo.InvariantCulture
            )
            : "null";

        return $"{nameof(TelegramPlainTextSendResult)} {{ "
            + $"{nameof(this.Status)} = {this.Status}, "
            + $"HasTelegramMessageId = {this.TelegramMessageId.HasValue}, "
            + $"{nameof(this.TelegramMessageId)} = {messageIdDisplay} }}";
    }
}
