using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.Notifications;

public static class SessionReminderValidation
{
    public const int MaxIdempotencyKeyUtf8Bytes = 256;

    public static bool IsWritableSessionStatus(string? status) =>
        string.Equals(status, "Brewing", StringComparison.Ordinal)
        || string.Equals(status, "Fermenting", StringComparison.Ordinal)
        || string.Equals(status, "Packaging", StringComparison.Ordinal);

    public static bool IsSelectableStepStatus(string? status) =>
        string.Equals(status, "Pending", StringComparison.Ordinal)
        || string.Equals(status, "Active", StringComparison.Ordinal)
        || string.Equals(status, "Completed", StringComparison.Ordinal);

    public static bool IsKnownStepStatus(string? status) =>
        IsSelectableStepStatus(status)
        || string.Equals(status, "Skipped", StringComparison.Ordinal)
        || string.Equals(status, "Cancelled", StringComparison.Ordinal);

    public static bool IsKnownStepKind(string? kind) =>
        string.Equals(kind, "Action", StringComparison.Ordinal)
        || string.Equals(kind, "Timed", StringComparison.Ordinal)
        || string.Equals(kind, "Wait", StringComparison.Ordinal)
        || string.Equals(kind, "Measurement", StringComparison.Ordinal)
        || string.Equals(kind, "Heating", StringComparison.Ordinal)
        || string.Equals(kind, "Fermentation", StringComparison.Ordinal);

    public static DateTimeOffset NormalizeUtcToMicroseconds(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        var truncatedTicks = utc.Ticks - (utc.Ticks % 10L);
        return new DateTimeOffset(truncatedTicks, TimeSpan.Zero);
    }

    public static bool TryValidateSetSessionReminders(
        SetSessionRemindersCommand? command,
        out SetSessionRemindersCommand? normalized,
        out bool remindersEnabled,
        out CommandError? error
    )
    {
        normalized = null;
        remindersEnabled = false;
        error = null;

        if (command is null)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "command");
            return false;
        }

        if (!TryNormalizeIdempotencyKey(command.IdempotencyKey, out var normalizedKey))
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "IdempotencyKey");
            return false;
        }

        if (command.BrewSessionId == Guid.Empty)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "BrewSessionId");
            return false;
        }

        if (command.ExpectedSessionConcurrencyVersion < 1L)
        {
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                "ExpectedSessionConcurrencyVersion"
            );
            return false;
        }

        if (!command.RemindersEnabled.HasValue)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "RemindersEnabled");
            return false;
        }

        remindersEnabled = command.RemindersEnabled.Value;
        normalized = command with { IdempotencyKey = normalizedKey };
        return true;
    }

    public static bool TryValidateChangeReminderStep(
        ChangeSessionReminderStepCommand? command,
        out ChangeSessionReminderStepCommand? normalized,
        out CommandError? error
    )
    {
        normalized = null;
        error = null;

        if (command is null)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "command");
            return false;
        }

        if (!TryNormalizeIdempotencyKey(command.IdempotencyKey, out var normalizedKey))
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "IdempotencyKey");
            return false;
        }

        if (command.BrewSessionId == Guid.Empty)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "BrewSessionId");
            return false;
        }

        if (command.ExpectedSessionConcurrencyVersion < 1L)
        {
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                "ExpectedSessionConcurrencyVersion"
            );
            return false;
        }

        if (!Enum.IsDefined(command.Role))
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "Role");
            return false;
        }

        if (!Enum.IsDefined(command.Action))
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "Action");
            return false;
        }

        if (command.StepId == Guid.Empty)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "StepId");
            return false;
        }

        if (command.ExpectedStepConcurrencyVersion < 1L)
        {
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                "ExpectedStepConcurrencyVersion"
            );
            return false;
        }

        normalized = command with { IdempotencyKey = normalizedKey };
        return true;
    }

    public static bool TryNormalizeIdempotencyKey(string? raw, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(raw) || raw.Contains('\0', StringComparison.Ordinal))
        {
            return false;
        }

        var trimmed = raw.Trim();
        var byteCount = Encoding.UTF8.GetByteCount(trimmed);
        if (byteCount < 1 || byteCount > MaxIdempotencyKeyUtf8Bytes)
        {
            return false;
        }

        normalized = trimmed;
        return true;
    }
}

public static class SessionReminderHash
{
    public static string ComputeSetSessionRemindersHash(
        SetSessionRemindersCommand normalizedCommand,
        bool remindersEnabled
    )
    {
        ArgumentNullException.ThrowIfNull(normalizedCommand);

        using var ms = new MemoryStream();
        using (var writer = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            WriteString(writer, "session-reminders-toggle:v1");
            WriteGuid(writer, normalizedCommand.BrewSessionId);
            writer.Write(normalizedCommand.ExpectedSessionConcurrencyVersion);
            writer.Write(remindersEnabled);
        }

        return Convert.ToHexString(SHA256.HashData(ms.ToArray())).ToLowerInvariant();
    }

    public static string ComputeChangeReminderStepHash(
        ChangeSessionReminderStepCommand normalizedCommand
    )
    {
        ArgumentNullException.ThrowIfNull(normalizedCommand);

        using var ms = new MemoryStream();
        using (var writer = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            WriteString(writer, "session-reminder-step-change:v1");
            WriteGuid(writer, normalizedCommand.BrewSessionId);
            writer.Write(normalizedCommand.ExpectedSessionConcurrencyVersion);
            WriteString(writer, normalizedCommand.Role.ToString());
            WriteString(writer, normalizedCommand.Action.ToString());
            WriteGuid(writer, normalizedCommand.StepId);
            writer.Write(normalizedCommand.ExpectedStepConcurrencyVersion);
        }

        return Convert.ToHexString(SHA256.HashData(ms.ToArray())).ToLowerInvariant();
    }

    private static void WriteString(BinaryWriter writer, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }

    private static void WriteGuid(BinaryWriter writer, Guid value) =>
        WriteString(writer, value.ToString("D"));
}
