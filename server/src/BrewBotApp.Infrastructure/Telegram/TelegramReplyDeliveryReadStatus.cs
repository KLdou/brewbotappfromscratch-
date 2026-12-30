namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Result status returned by <see cref="ITelegramReplyDeliveryStore.ReadForSendAsync"/>.
/// </summary>
internal enum TelegramReplyDeliveryReadStatus
{
    Unavailable,
    AccessLost,
    Ready,
}
