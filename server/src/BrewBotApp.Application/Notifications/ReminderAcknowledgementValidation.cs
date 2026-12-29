using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.Notifications;

public static class ReminderAcknowledgementValidation
{
    public static bool TryValidateAcknowledgeReminder(
        AcknowledgeReminderCommand? command,
        out AcknowledgeReminderCommand? normalized,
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

        if (
            !SessionReminderValidation.TryNormalizeIdempotencyKey(
                command.IdempotencyKey,
                out var normalizedKey
            )
        )
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "IdempotencyKey");
            return false;
        }

        if (command.NotificationId == Guid.Empty)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "NotificationId");
            return false;
        }

        if (command.ExpectedNotificationConcurrencyVersion < 1L)
        {
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                "ExpectedNotificationConcurrencyVersion"
            );
            return false;
        }

        normalized = command with { IdempotencyKey = normalizedKey };
        return true;
    }
}

public static class ReminderAcknowledgementHash
{
    public static string ComputeAcknowledgeReminderHash(
        AcknowledgeReminderCommand normalizedCommand
    )
    {
        ArgumentNullException.ThrowIfNull(normalizedCommand);

        using var ms = new MemoryStream();
        using (var writer = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            WriteString(writer, "reminder-acknowledgement:v1");
            WriteGuid(writer, normalizedCommand.NotificationId);
            writer.Write(normalizedCommand.ExpectedNotificationConcurrencyVersion);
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
