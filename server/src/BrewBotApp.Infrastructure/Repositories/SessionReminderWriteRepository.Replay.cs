using System.Globalization;
using System.Text.Json;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Notifications;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class SessionReminderWriteRepository
{
    private const int auditSchemaVersion = 1;

    private async Task<(
        SessionReminderSettingsResult? Payload,
        CommandError? Error
    )> LoadAndVerifyToggleReplayAsync(
        Guid ownerId,
        Guid operationId,
        DateTimeOffset committedAt,
        PreparedSetSessionReminders command,
        CancellationToken cancellationToken
    )
    {
        var audits = await BuildOperationAuditsQueryable(
                this.unitOfWork.GetTable<DomainAuditRow>(),
                ownerId,
                operationId
            )
            .ToListAsync(cancellationToken);

        try
        {
            var committedUtc = committedAt.ToUniversalTime();
            if (audits.Count != 1)
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            var row = audits[0];
            if (
                !string.Equals(row.EntityKind, auditEntityKind, StringComparison.Ordinal)
                || row.EntityId != command.Command.BrewSessionId
                || !string.Equals(row.Action, toggleOperationKind, StringComparison.Ordinal)
                || row.CreatedAt.ToUniversalTime() != committedUtc
            )
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            if (
                !TryParseToggleAudit(
                    row.Details,
                    operationId,
                    committedUtc,
                    command.Command.BrewSessionId,
                    command.Command.ExpectedSessionConcurrencyVersion,
                    command.RemindersEnabled,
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
                row.Details?.Dispose();
            }
        }
    }

    private async Task<(
        SessionReminderSettingsResult? Payload,
        CommandError? Error
    )> LoadAndVerifyStepReplayAsync(
        Guid ownerId,
        Guid operationId,
        DateTimeOffset committedAt,
        PreparedChangeSessionReminderStep command,
        CancellationToken cancellationToken
    )
    {
        var audits = await BuildOperationAuditsQueryable(
                this.unitOfWork.GetTable<DomainAuditRow>(),
                ownerId,
                operationId
            )
            .ToListAsync(cancellationToken);

        try
        {
            var committedUtc = committedAt.ToUniversalTime();
            if (audits.Count != 1)
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            var row = audits[0];
            if (
                !string.Equals(row.EntityKind, auditEntityKind, StringComparison.Ordinal)
                || row.EntityId != command.Command.BrewSessionId
                || !string.Equals(row.Action, stepOperationKind, StringComparison.Ordinal)
                || row.CreatedAt.ToUniversalTime() != committedUtc
            )
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            if (
                !TryParseStepChangeAudit(
                    row.Details,
                    operationId,
                    committedUtc,
                    command.Command,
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
                row.Details?.Dispose();
            }
        }
    }

    internal static JsonDocument CreateToggleAudit(
        SessionReminderSettingsResult result,
        long expectedSessionConcurrencyVersion,
        ReminderSettingsSnapshot before,
        ReminderSettingsSnapshot after
    )
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", auditSchemaVersion);
            writer.WriteString("brewSessionId", result.BrewSessionId.ToString("D"));
            writer.WriteNumber(
                "expectedSessionConcurrencyVersion",
                expectedSessionConcurrencyVersion
            );
            writer.WriteNumber("sessionConcurrencyVersion", result.SessionConcurrencyVersion);
            writer.WriteString(
                "committedAt",
                result.CommittedAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)
            );
            WriteSnapshot(writer, "before", before);
            WriteSnapshot(writer, "after", after);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    internal static JsonDocument CreateStepChangeAudit(
        SessionReminderSettingsResult result,
        long expectedSessionConcurrencyVersion,
        SessionReminderStepRole role,
        SessionReminderStepAction action,
        Guid stepId,
        long expectedStepConcurrencyVersion,
        ReminderSettingsSnapshot before,
        ReminderSettingsSnapshot after
    )
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", auditSchemaVersion);
            writer.WriteString("brewSessionId", result.BrewSessionId.ToString("D"));
            writer.WriteNumber(
                "expectedSessionConcurrencyVersion",
                expectedSessionConcurrencyVersion
            );
            writer.WriteNumber("sessionConcurrencyVersion", result.SessionConcurrencyVersion);
            writer.WriteString("role", role.ToString());
            writer.WriteString("action", action.ToString());
            writer.WriteString("stepId", stepId.ToString("D"));
            writer.WriteNumber("expectedStepConcurrencyVersion", expectedStepConcurrencyVersion);
            writer.WriteString(
                "committedAt",
                result.CommittedAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)
            );
            WriteSnapshot(writer, "before", before);
            WriteSnapshot(writer, "after", after);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    private static bool TryParseToggleAudit(
        JsonDocument? document,
        Guid operationId,
        DateTimeOffset committedUtc,
        Guid expectedSessionId,
        long expectedSessionVersion,
        bool expectedRemindersEnabled,
        out SessionReminderSettingsResult? result
    )
    {
        result = null;
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var root = document.RootElement;
        if (
            !TryReadInt(root, "schemaVersion", out var schemaVersion)
            || schemaVersion != auditSchemaVersion
            || !TryReadGuid(root, "brewSessionId", out var brewSessionId)
            || brewSessionId != expectedSessionId
            || !TryReadLong(root, "expectedSessionConcurrencyVersion", out var storedExpectedVer)
            || storedExpectedVer != expectedSessionVersion
            || !TryReadLong(root, "sessionConcurrencyVersion", out var storedNextVer)
            || storedNextVer != expectedSessionVersion + 1L
            || !TryReadUtcDateTimeOffset(root, "committedAt", out var storedCommittedUtc)
            || storedCommittedUtc != committedUtc
            || !TryReadSnapshot(root, "before", out var before)
            || !TryReadSnapshot(root, "after", out var after)
        )
        {
            return false;
        }

        if (
            before!.RemindersEnabled == expectedRemindersEnabled
            || after!.RemindersEnabled != expectedRemindersEnabled
            || before.BoilStepId != after.BoilStepId
            || before.MashInStepId != after.MashInStepId
            || before.MashOutStepId != after.MashOutStepId
            || before.GravityCheckStepId != after.GravityCheckStepId
        )
        {
            return false;
        }

        result = new SessionReminderSettingsResult(
            brewSessionId,
            storedNextVer,
            after.RemindersEnabled,
            after.BoilStepId,
            after.MashInStepId,
            after.MashOutStepId,
            after.GravityCheckStepId,
            WasReplayed: true,
            OperationId: operationId,
            CommittedAt: committedUtc
        );
        return true;
    }

    private static bool TryParseStepChangeAudit(
        JsonDocument? document,
        Guid operationId,
        DateTimeOffset committedUtc,
        ChangeSessionReminderStepCommand command,
        out SessionReminderSettingsResult? result
    )
    {
        result = null;
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var root = document.RootElement;
        if (
            !TryReadInt(root, "schemaVersion", out var schemaVersion)
            || schemaVersion != auditSchemaVersion
            || !TryReadGuid(root, "brewSessionId", out var brewSessionId)
            || brewSessionId != command.BrewSessionId
            || !TryReadLong(root, "expectedSessionConcurrencyVersion", out var storedExpectedVer)
            || storedExpectedVer != command.ExpectedSessionConcurrencyVersion
            || !TryReadLong(root, "sessionConcurrencyVersion", out var storedNextVer)
            || storedNextVer != command.ExpectedSessionConcurrencyVersion + 1L
            || !TryReadString(root, "role", out var roleText)
            || !string.Equals(roleText, command.Role.ToString(), StringComparison.Ordinal)
            || !TryReadString(root, "action", out var actionText)
            || !string.Equals(actionText, command.Action.ToString(), StringComparison.Ordinal)
            || !TryReadGuid(root, "stepId", out var storedStepId)
            || storedStepId != command.StepId
            || !TryReadLong(root, "expectedStepConcurrencyVersion", out var storedStepVer)
            || storedStepVer != command.ExpectedStepConcurrencyVersion
            || !TryReadUtcDateTimeOffset(root, "committedAt", out var storedCommittedUtc)
            || storedCommittedUtc != committedUtc
            || !TryReadSnapshot(root, "before", out var before)
            || !TryReadSnapshot(root, "after", out var after)
        )
        {
            return false;
        }

        var expectedAfter = WithRoleStepId(
            before!,
            command.Role,
            command.Action == SessionReminderStepAction.Set ? command.StepId : null
        );
        var beforeRoleStepId = GetSnapshotRoleStepId(before!, command.Role);

        if (command.Action == SessionReminderStepAction.Set)
        {
            if (beforeRoleStepId == command.StepId)
            {
                return false;
            }
        }
        else
        {
            if (beforeRoleStepId != command.StepId)
            {
                return false;
            }
        }

        if (!Equals(expectedAfter, after))
        {
            return false;
        }

        result = new SessionReminderSettingsResult(
            brewSessionId,
            storedNextVer,
            after!.RemindersEnabled,
            after.BoilStepId,
            after.MashInStepId,
            after.MashOutStepId,
            after.GravityCheckStepId,
            WasReplayed: true,
            OperationId: operationId,
            CommittedAt: committedUtc
        );
        return true;
    }

    private static Guid? GetSnapshotRoleStepId(
        ReminderSettingsSnapshot snapshot,
        SessionReminderStepRole role
    ) =>
        role switch
        {
            SessionReminderStepRole.MashIn => snapshot.MashInStepId,
            SessionReminderStepRole.MashOut => snapshot.MashOutStepId,
            SessionReminderStepRole.GravityCheck => snapshot.GravityCheckStepId,
            _ => null,
        };

    private static void WriteSnapshot(
        Utf8JsonWriter writer,
        string propertyName,
        ReminderSettingsSnapshot snapshot
    )
    {
        writer.WritePropertyName(propertyName);
        writer.WriteStartObject();
        writer.WriteBoolean("remindersEnabled", snapshot.RemindersEnabled);
        WriteNullableGuid(writer, "boilStepId", snapshot.BoilStepId);
        WriteNullableGuid(writer, "mashInStepId", snapshot.MashInStepId);
        WriteNullableGuid(writer, "mashOutStepId", snapshot.MashOutStepId);
        WriteNullableGuid(writer, "gravityCheckStepId", snapshot.GravityCheckStepId);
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

    private static bool TryReadSnapshot(
        JsonElement root,
        string name,
        out ReminderSettingsSnapshot? snapshot
    )
    {
        snapshot = null;
        if (
            !root.TryGetProperty(name, out var elem)
            || elem.ValueKind != JsonValueKind.Object
            || !TryReadBool(elem, "remindersEnabled", out var enabled)
            || !TryReadNullableGuid(elem, "boilStepId", out var boil)
            || !TryReadNullableGuid(elem, "mashInStepId", out var mashIn)
            || !TryReadNullableGuid(elem, "mashOutStepId", out var mashOut)
            || !TryReadNullableGuid(elem, "gravityCheckStepId", out var gravityCheck)
        )
        {
            return false;
        }

        snapshot = new ReminderSettingsSnapshot(enabled, boil, mashIn, mashOut, gravityCheck);
        return true;
    }

    private static bool TryReadInt(JsonElement obj, string name, out int value)
    {
        value = 0;
        return obj.TryGetProperty(name, out var prop)
            && prop.ValueKind == JsonValueKind.Number
            && prop.TryGetInt32(out value);
    }

    private static bool TryReadLong(JsonElement obj, string name, out long value)
    {
        value = 0;
        return obj.TryGetProperty(name, out var prop)
            && prop.ValueKind == JsonValueKind.Number
            && prop.TryGetInt64(out value);
    }

    private static bool TryReadBool(JsonElement obj, string name, out bool value)
    {
        value = false;
        if (!obj.TryGetProperty(name, out var prop))
        {
            return false;
        }

        if (prop.ValueKind == JsonValueKind.True)
        {
            value = true;
            return true;
        }

        if (prop.ValueKind == JsonValueKind.False)
        {
            value = false;
            return true;
        }

        return false;
    }

    private static bool TryReadString(JsonElement obj, string name, out string value)
    {
        value = string.Empty;
        if (!obj.TryGetProperty(name, out var prop) || prop.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        var text = prop.GetString();
        if (text is null)
        {
            return false;
        }

        value = text;
        return true;
    }

    private static bool TryReadGuid(JsonElement obj, string name, out Guid value)
    {
        value = Guid.Empty;
        return TryReadString(obj, name, out var text)
            && Guid.TryParseExact(text, "D", out value)
            && value != Guid.Empty;
    }

    private static bool TryReadNullableGuid(JsonElement obj, string name, out Guid? value)
    {
        value = null;
        if (!obj.TryGetProperty(name, out var prop))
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

    private static bool TryReadUtcDateTimeOffset(
        JsonElement obj,
        string name,
        out DateTimeOffset value
    )
    {
        value = default;
        if (
            !TryReadString(obj, name, out var text)
            || !DateTimeOffset.TryParseExact(
                text,
                "O",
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
}
