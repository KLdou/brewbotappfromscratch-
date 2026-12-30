namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Delivery lifecycle status for a durable Telegram reply outbox entry.
/// </summary>
internal enum TelegramReplyDeliveryStatus
{
    Pending,
    Claimed,
    Sent,
    Suppressed,
}
