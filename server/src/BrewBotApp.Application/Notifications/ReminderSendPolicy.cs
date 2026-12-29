namespace BrewBotApp.Application.Notifications;

public static class ReminderSendPolicy
{
    public const int MaxAttempts = 5;
    public const int MaxErrorCodeLength = 64;

    public const string TransientFallbackErrorCode = "transport_transient_failure";
    public const string PermanentFallbackErrorCode = "transport_permanent_failure";
    public const string AmbiguousFallbackErrorCode = "transport_ambiguous_outcome";
    public const string SuppressedErrorCode = "delivery_suppressed";

    public const string TelegramRateLimitedErrorCode = "telegram_429";
    public const string TelegramServerErrorCode = "telegram_5xx";
    public const string GatewayTimeoutErrorCode = "gateway_timeout";
    public const string NetworkResetErrorCode = "network_reset";
    public const string ChatBlockedErrorCode = "chat_blocked";
    public const string ChatNotFoundErrorCode = "chat_not_found";
    public const string MessageTooLongErrorCode = "message_too_long";
    public const string InvalidRecipientErrorCode = "invalid_recipient";

    private static readonly HashSet<string> allowedErrorCodes = new(StringComparer.Ordinal)
    {
        TransientFallbackErrorCode,
        PermanentFallbackErrorCode,
        AmbiguousFallbackErrorCode,
        SuppressedErrorCode,
        TelegramRateLimitedErrorCode,
        TelegramServerErrorCode,
        GatewayTimeoutErrorCode,
        NetworkResetErrorCode,
        ChatBlockedErrorCode,
        ChatNotFoundErrorCode,
        MessageTooLongErrorCode,
        InvalidRecipientErrorCode,
    };

    private static readonly TimeSpan baseRetryBackoff = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan maxRetryBackoff = TimeSpan.FromMinutes(15);

    public static string NormalizeErrorCode(string? raw, string fallback)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fallback);

        if (string.IsNullOrWhiteSpace(raw))
        {
            return fallback;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length == 0 || trimmed.Length > MaxErrorCodeLength)
        {
            return fallback;
        }

        return allowedErrorCodes.Contains(trimmed) ? trimmed : fallback;
    }

    public static TimeSpan ComputeRetryBackoff(int attempts)
    {
        var exponent = Math.Clamp(attempts - 1, 0, 10);
        var multiplier = 1L << exponent;
        var scaledTicks = baseRetryBackoff.Ticks * multiplier;
        var boundedTicks = Math.Min(scaledTicks, maxRetryBackoff.Ticks);
        return TimeSpan.FromTicks(Math.Max(baseRetryBackoff.Ticks, boundedTicks));
    }

    public static bool TryComputeRetryNotBefore(
        DateTimeOffset nowUtc,
        int attempts,
        out DateTimeOffset notBeforeUtc
    )
    {
        var backoff = ComputeRetryBackoff(attempts);
        if (backoff > DateTimeOffset.MaxValue - nowUtc)
        {
            notBeforeUtc = default;
            return false;
        }

        notBeforeUtc = nowUtc + backoff;
        return true;
    }
}
