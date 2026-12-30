namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Typed outcome of a single offline Telegram reply delivery attempt, carrying no payload or identifiers.
/// </summary>
internal enum TelegramReplyDeliveryOutcome
{
    Unavailable,
    Suppressed,
    Sent,
    ReleasedForRetry,
    Ambiguous,
}
