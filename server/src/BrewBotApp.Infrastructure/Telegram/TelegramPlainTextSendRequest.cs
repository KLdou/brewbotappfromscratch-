namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Plain-text Telegram delivery request with no parse mode and link previews disabled.
/// Sensitive bot, route, and body values are redacted in <see cref="ToString"/>.
/// </summary>
internal sealed record TelegramPlainTextSendRequest(string BotKey, long ChatId, string PlainText)
{
    /// <summary>Internal correlation only; not sent in the Bot API payload or headers.</summary>
    public required Guid CorrelationId { get; init; }

    public string? ParseMode => null;

    public bool DisableLinkPreviews => true;

    public override string ToString()
    {
        var plainTextLength = this.PlainText?.Length ?? 0;

        return $"{nameof(TelegramPlainTextSendRequest)} {{ "
            + $"HasBotKey = {!string.IsNullOrEmpty(this.BotKey)}, "
            + $"{nameof(this.BotKey)} = [redacted], "
            + $"{nameof(this.ChatId)} = [redacted], "
            + $"PlainTextLength = {plainTextLength}, "
            + $"{nameof(this.PlainText)} = [redacted], "
            + $"{nameof(this.ParseMode)} = null, "
            + $"{nameof(this.DisableLinkPreviews)} = true }}";
    }
}
