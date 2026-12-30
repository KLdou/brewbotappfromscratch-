namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Outcome status returned by <see cref="ITelegramPlainTextSender.SendPlainTextAsync"/>.
/// </summary>
internal enum TelegramPlainTextSendStatus
{
    Sent,
    RetryableNotSent,
    Ambiguous,
}
