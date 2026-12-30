namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Coarse sanitized outcome for one bounded Telegram webhook ingress call.
/// </summary>
public enum TelegramRuntimeReceiveOutcome
{
    Forbidden = 0,
    TooLarge = 1,
    Ignored = 2,
    Stored = 3,
}

/// <summary>
/// Coarse sanitized health signal for one bounded Telegram dispatch pass.
/// </summary>
public enum TelegramRuntimeDispatchOutcome
{
    Healthy = 0,
    Degraded = 1,
    Busy = 2,
}
