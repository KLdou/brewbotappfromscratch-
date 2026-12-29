using System.Globalization;
using System.Text.Json;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Notifications;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class ReminderAcknowledgementWriteRepository
{
    private const int auditSchemaVersion = 1;

    private async Task<(
        ReminderAcknowledgementResult? Payload,
        CommandError? Error
    )> LoadAndVerifyReplayAsync(
        Guid ownerId,
        DomainOperationRow existingOp,
        PreparedAcknowledgeReminder command,
        CancellationToken cancellationToken
    )
    {
        var audits = await BuildOperationAuditsQueryable(
                this.unitOfWork.GetTable<DomainAuditRow>(),
                ownerId,
                existingOp.Id
            )
            .ToListAsync(cancellationToken);

        try
        {
            var committedUtc = existingOp.CommittedAt!.Value.ToUniversalTime();
            if (audits.Count != 1)
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            var row = audits[0];
            if (
                !string.Equals(row.EntityKind, auditEntityKind, StringComparison.Ordinal)
                || row.EntityId != command.Command.NotificationId
                || !string.Equals(row.Action, operationKind, StringComparison.Ordinal)
                || row.CreatedAt.ToUniversalTime() != committedUtc
            )
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            if (
                !TryParseAcknowledgementAudit(
                    row.Details,
                    existingOp.Id,
                    committedUtc,
                    existingOp.TargetPlanId,
                    existingOp.TargetSessionId,
                    command.Command.NotificationId,
                    command.Command.ExpectedNotificationConcurrencyVersion,
                    out var result
                )
            )
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            return (result, null);
        }
        finally
        {
            foreach (var row in audits)
            {
                if (this.dbContext.Entry(row).State == EntityState.Detached)
                {
                    row.Details?.Dispose();
                }
            }
        }
    }

    internal static JsonDocument CreateAcknowledgementAudit(
        ReminderAcknowledgementResult result,
        long expectedNotificationConcurrencyVersion,
        AcknowledgementStateSnapshot before,
        AcknowledgementStateSnapshot after,
        IReadOnlyList<Guid> invalidatedDeliveryIds
    )
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", auditSchemaVersion);
            writer.WriteString("notificationId", result.NotificationId.ToString("D"));
            writer.WriteNumber(
                "expectedNotificationConcurrencyVersion",
                expectedNotificationConcurrencyVersion
            );
            writer.WriteNumber(
                "resultingNotificationConcurrencyVersion",
                result.NotificationConcurrencyVersion
            );
            writer.WriteString("status", result.Status);
            writer.WriteString("acknowledgedAtUtc", FormatUtc(result.AcknowledgedAtUtc));
            writer.WritePropertyName("before");
            WriteSnapshot(writer, before);
            writer.WritePropertyName("after");
            WriteSnapshot(writer, after);
            writer.WritePropertyName("invalidatedDeliveryIds");
            writer.WriteStartArray();
            foreach (var deliveryId in invalidatedDeliveryIds)
            {
                writer.WriteStringValue(deliveryId.ToString("D"));
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    private static void WriteSnapshot(Utf8JsonWriter writer, AcknowledgementStateSnapshot snapshot)
    {
        writer.WriteStartObject();
        writer.WriteString("status", snapshot.Status);
        if (snapshot.AcknowledgedAtUtc.HasValue)
        {
            writer.WriteString("acknowledgedAtUtc", FormatUtc(snapshot.AcknowledgedAtUtc.Value));
        }
        else
        {
            writer.WriteNull("acknowledgedAtUtc");
        }

        writer.WriteNumber("concurrencyVersion", snapshot.ConcurrencyVersion);
        WriteNullableGuid(writer, "brewPlanId", snapshot.BrewPlanId);
        WriteNullableGuid(writer, "brewSessionId", snapshot.BrewSessionId);
        WriteNullableGuid(writer, "stepId", snapshot.StepId);
        writer.WriteString("kind", snapshot.Kind);
        writer.WriteEndObject();
    }

    private static void WriteNullableGuid(Utf8JsonWriter writer, string name, Guid? value)
    {
        if (value.HasValue)
        {
            writer.WriteString(name, value.Value.ToString("D"));
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    private static bool TryParseAcknowledgementAudit(
        JsonDocument? details,
        Guid operationId,
        DateTimeOffset committedUtc,
        Guid? expectedTargetPlanId,
        Guid? expectedTargetSessionId,
        Guid expectedNotificationId,
        long expectedNotificationVersion,
        out ReminderAcknowledgementResult? result
    )
    {
        result = null;
        if (details is null || details.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var root = details.RootElement;
        if (
            !TryGetInt32(root, "schemaVersion", out var schemaVersion)
            || schemaVersion != auditSchemaVersion
            || !TryGetGuid(root, "notificationId", out var notificationId)
            || notificationId != expectedNotificationId
            || !TryGetInt64(
                root,
                "expectedNotificationConcurrencyVersion",
                out var recordedExpectedVersion
            )
            || recordedExpectedVersion != expectedNotificationVersion
            || !TryGetInt64(
                root,
                "resultingNotificationConcurrencyVersion",
                out var resultingVersion
            )
            || resultingVersion != checked(expectedNotificationVersion + 1L)
            || !TryGetString(root, "status", out var status)
            || !string.Equals(
                status,
                ReminderNotificationStatuses.Acknowledged,
                StringComparison.Ordinal
            )
            || !TryGetUtcTimestamp(root, "acknowledgedAtUtc", out var acknowledgedAtUtc)
            || !TryParseSnapshot(root, "before", out var before)
            || !TryParseSnapshot(root, "after", out var after)
        )
        {
            return false;
        }

        if (
            acknowledgedAtUtc != committedUtc
            || !string.Equals(
                before.Status,
                ReminderNotificationStatuses.Sent,
                StringComparison.Ordinal
            )
            || before.AcknowledgedAtUtc.HasValue
            || before.ConcurrencyVersion != expectedNotificationVersion
            || !string.Equals(
                after.Status,
                ReminderNotificationStatuses.Acknowledged,
                StringComparison.Ordinal
            )
            || after.AcknowledgedAtUtc != acknowledgedAtUtc
            || after.ConcurrencyVersion != resultingVersion
            || before.BrewPlanId != after.BrewPlanId
            || before.BrewSessionId != after.BrewSessionId
            || before.StepId != after.StepId
            || before.BrewPlanId != expectedTargetPlanId
            || before.BrewSessionId != expectedTargetSessionId
            || !IsValidManagedShape(
                before.Kind,
                before.BrewPlanId,
                before.BrewSessionId,
                before.StepId
            )
            || !string.Equals(before.Kind, after.Kind, StringComparison.Ordinal)
            || !TryValidateInvalidatedDeliveryIds(root)
        )
        {
            return false;
        }

        result = new ReminderAcknowledgementResult(
            notificationId,
            status,
            acknowledgedAtUtc,
            resultingVersion,
            WasReplayed: true,
            OperationId: operationId,
            CommittedAt: committedUtc
        );
        return true;
    }

    private static bool TryValidateInvalidatedDeliveryIds(JsonElement root)
    {
        if (
            !root.TryGetProperty("invalidatedDeliveryIds", out var prop)
            || prop.ValueKind != JsonValueKind.Array
        )
        {
            return false;
        }

        var seen = new HashSet<Guid>();
        foreach (var item in prop.EnumerateArray())
        {
            if (
                item.ValueKind != JsonValueKind.String
                || !Guid.TryParseExact(item.GetString(), "D", out var deliveryId)
                || deliveryId == Guid.Empty
                || !seen.Add(deliveryId)
            )
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryParseSnapshot(
        JsonElement parent,
        string propertyName,
        out AcknowledgementStateSnapshot snapshot
    )
    {
        snapshot = default!;
        if (
            !parent.TryGetProperty(propertyName, out var element)
            || element.ValueKind != JsonValueKind.Object
            || !TryGetString(element, "status", out var status)
            || !TryGetNullableUtcTimestamp(element, "acknowledgedAtUtc", out var acknowledgedAtUtc)
            || !TryGetInt64(element, "concurrencyVersion", out var concurrencyVersion)
            || !TryGetNullableGuid(element, "brewPlanId", out var brewPlanId)
            || !TryGetNullableGuid(element, "brewSessionId", out var brewSessionId)
            || !TryGetNullableGuid(element, "stepId", out var stepId)
            || !TryGetString(element, "kind", out var kind)
        )
        {
            return false;
        }

        snapshot = new AcknowledgementStateSnapshot(
            status,
            acknowledgedAtUtc,
            concurrencyVersion,
            brewPlanId,
            brewSessionId,
            stepId,
            kind
        );
        return true;
    }

    private static string FormatUtc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static bool TryGetInt32(JsonElement element, string name, out int value)
    {
        value = default;
        return element.TryGetProperty(name, out var prop)
            && prop.ValueKind == JsonValueKind.Number
            && prop.TryGetInt32(out value);
    }

    private static bool TryGetInt64(JsonElement element, string name, out long value)
    {
        value = default;
        return element.TryGetProperty(name, out var prop)
            && prop.ValueKind == JsonValueKind.Number
            && prop.TryGetInt64(out value);
    }

    private static bool TryGetString(JsonElement element, string name, out string value)
    {
        value = string.Empty;
        if (!element.TryGetProperty(name, out var prop) || prop.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        var str = prop.GetString();
        if (str is null)
        {
            return false;
        }

        value = str;
        return true;
    }

    private static bool TryGetGuid(JsonElement element, string name, out Guid value)
    {
        value = Guid.Empty;
        return TryGetString(element, name, out var raw)
            && Guid.TryParseExact(raw, "D", out value)
            && value != Guid.Empty;
    }

    private static bool TryGetNullableGuid(JsonElement element, string name, out Guid? value)
    {
        value = null;
        if (!element.TryGetProperty(name, out var prop))
        {
            return false;
        }

        if (prop.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (
            prop.ValueKind == JsonValueKind.String
            && Guid.TryParseExact(prop.GetString(), "D", out var parsed)
            && parsed != Guid.Empty
        )
        {
            value = parsed;
            return true;
        }

        return false;
    }

    private static bool TryGetUtcTimestamp(
        JsonElement element,
        string name,
        out DateTimeOffset value
    )
    {
        value = default;
        if (
            !TryGetString(element, name, out var raw)
            || !DateTimeOffset.TryParse(
                raw,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var parsed
            )
        )
        {
            return false;
        }

        value = parsed.ToUniversalTime();
        return true;
    }

    private static bool TryGetNullableUtcTimestamp(
        JsonElement element,
        string name,
        out DateTimeOffset? value
    )
    {
        value = null;
        if (!element.TryGetProperty(name, out var prop))
        {
            return false;
        }

        if (prop.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (
            prop.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(
                prop.GetString(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var parsed
            )
        )
        {
            value = parsed.ToUniversalTime();
            return true;
        }

        return false;
    }
}
