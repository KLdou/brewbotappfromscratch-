using System.Text;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewSessions;

internal static class BrewSessionValidation
{
    private const int maxIdempotencyKeyBytes = 256;
    private const int maxNameLength = 200;
    private const int maxNotesLength = 4000;
    private const int maxReasonLength = 500;
    internal const decimal MinTemperatureC = -273.15m;
    internal const decimal MaxTemperatureC = 500m;

    public static bool TryValidateIdempotencyKey(
        string? rawKey,
        out string normalizedKey,
        out CommandError? error
    )
    {
        if (string.IsNullOrWhiteSpace(rawKey))
        {
            normalizedKey = string.Empty;
            error = new CommandError(CommandFailureKind.InvalidRequest, "IdempotencyKey");
            return false;
        }

        var trimmed = rawKey.Trim();
        if (
            trimmed.Contains('\0', StringComparison.Ordinal)
            || Encoding.UTF8.GetByteCount(trimmed) > maxIdempotencyKeyBytes
        )
        {
            normalizedKey = string.Empty;
            error = new CommandError(CommandFailureKind.InvalidRequest, "IdempotencyKey");
            return false;
        }

        normalizedKey = trimmed;
        error = null;
        return true;
    }

    public static bool TryNormalizeOptionalName(
        string? raw,
        string fieldName,
        out string? normalized,
        out CommandError? error
    ) => TryNormalizeOptionalText(raw, fieldName, maxNameLength, out normalized, out error);

    public static bool TryNormalizeOptionalNotes(
        string? raw,
        string fieldName,
        out string? normalized,
        out CommandError? error
    ) => TryNormalizeOptionalText(raw, fieldName, maxNotesLength, out normalized, out error);

    public static bool TryNormalizeOptionalReason(
        string? raw,
        out string? normalized,
        out CommandError? error
    ) => TryNormalizeOptionalText(raw, "Reason", maxReasonLength, out normalized, out error);

    public static bool TryValidateOptionalTemperatureC(
        decimal? temperatureC,
        string fieldName,
        out CommandError? error
    )
    {
        if (
            temperatureC.HasValue
            && (temperatureC.Value < MinTemperatureC || temperatureC.Value > MaxTemperatureC)
        )
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        error = null;
        return true;
    }

    public static DateTimeOffset NormalizeUtcToMicroseconds(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        var truncatedTicks = utc.Ticks - (utc.Ticks % 10L);
        return new DateTimeOffset(truncatedTicks, TimeSpan.Zero);
    }

    private static bool TryNormalizeOptionalText(
        string? raw,
        string fieldName,
        int maxLength,
        out string? normalized,
        out CommandError? error
    )
    {
        if (raw is null)
        {
            normalized = null;
            error = null;
            return true;
        }

        if (raw.Contains('\0', StringComparison.Ordinal))
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length == 0)
        {
            normalized = null;
            error = null;
            return true;
        }

        if (trimmed.Length > maxLength)
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = trimmed;
        error = null;
        return true;
    }
}
