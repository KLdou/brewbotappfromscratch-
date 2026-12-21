using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Results;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class BrewSessionBoilStepAuditSnapshots
{
    private const int currentSchemaVersion = 1;
    private static readonly TimeSpan confirmationLifetime = TimeSpan.FromMinutes(30);

    private static readonly Regex strictIsoTimestampRegex = new(
        @"^(?<main>\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2})(?:\.(?<frac>\d+))?(?<tz>Z|[+-]\d{2}:\d{2})$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled
    );

    internal sealed record ParsedBoilStepAudit(
        BrewSessionBoilStepResult Result,
        int SchemaVersion,
        long ExpectedSessionConcurrencyVersion,
        long ExpectedStepConcurrencyVersion,
        Guid BrewPlanId,
        Guid PlanRevisionId,
        Guid? PreviousCurrentCalculationId,
        IReadOnlyList<string>? ConsequenceCodes,
        DateTimeOffset? PreviewIssuedAtUtc,
        DateTimeOffset? PreviewExpiresAtUtc,
        bool WasConfirmed,
        string? ConfirmedPreviewHash,
        DateTimeOffset CommittedAtUtc
    );

    public static JsonDocument CreateBoilStepAudit(
        BrewSessionBoilStepResult result,
        long expectedSessionConcurrencyVersion,
        long expectedStepConcurrencyVersion,
        Guid brewPlanId,
        Guid planRevisionId,
        Guid? previousCurrentCalculationId,
        IReadOnlyList<string>? consequenceCodes,
        DateTimeOffset? previewIssuedAtUtc,
        DateTimeOffset? previewExpiresAtUtc,
        string? confirmedPreviewHash
    )
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!result.Committed || !result.OperationId.HasValue || !result.CommittedAt.HasValue)
        {
            throw new ArgumentException("Audit requires a committed result.", nameof(result));
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteString("brewSessionId", result.BrewSessionId.ToString("D"));
            writer.WriteNumber("sessionConcurrencyVersion", result.SessionConcurrencyVersion);
            writer.WriteString("action", result.Action);
            writer.WriteString("stepId", result.StepId.ToString("D"));
            writer.WriteNumber(
                "expectedSessionConcurrencyVersion",
                expectedSessionConcurrencyVersion
            );
            writer.WriteNumber("expectedStepConcurrencyVersion", expectedStepConcurrencyVersion);
            writer.WriteString("brewPlanId", brewPlanId.ToString("D"));
            writer.WriteString("planRevisionId", planRevisionId.ToString("D"));
            WriteNullableGuid(writer, "previousCurrentCalculationId", previousCurrentCalculationId);
            writer.WriteBoolean("wasConfirmed", confirmedPreviewHash is not null);
            WriteNullableString(writer, "confirmedPreviewHash", confirmedPreviewHash);
            WriteNullableStringArray(writer, "consequenceCodes", consequenceCodes);
            WriteNullableDateTimeOffset(writer, "previewIssuedAtUtc", previewIssuedAtUtc);
            WriteNullableDateTimeOffset(writer, "previewExpiresAtUtc", previewExpiresAtUtc);
            writer.WriteString(
                "committedAt",
                result.CommittedAt.Value.ToUniversalTime().ToString("O")
            );
            WriteNullableSnapshot(writer, "previousSelection", result.PreviousSelection);
            WriteNullableSnapshot(writer, "currentSelection", result.CurrentSelection);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseBoilStepAudit(
        JsonDocument? document,
        Guid operationId,
        DateTimeOffset committedAt,
        out ParsedBoilStepAudit? parsed
    )
    {
        parsed = null;
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var root = document.RootElement;
        if (
            !TryReadRequiredInt(root, "schemaVersion", out var schemaVersion)
            || schemaVersion != currentSchemaVersion
            || !TryReadRequiredGuid(root, "brewSessionId", out var brewSessionId)
            || !TryReadRequiredLong(root, "sessionConcurrencyVersion", out var sessionVersion)
            || sessionVersion < 1L
            || !TryReadRequiredString(root, "action", out var action)
            || (
                !string.Equals(action, "Set", StringComparison.Ordinal)
                && !string.Equals(action, "Clear", StringComparison.Ordinal)
            )
            || !TryReadRequiredGuid(root, "stepId", out var stepId)
            || !TryReadRequiredLong(
                root,
                "expectedSessionConcurrencyVersion",
                out var expectedSessionVersion
            )
            || expectedSessionVersion < 1L
            || expectedSessionVersion == long.MaxValue
            || sessionVersion != expectedSessionVersion + 1L
            || !TryReadRequiredLong(
                root,
                "expectedStepConcurrencyVersion",
                out var expectedStepVersion
            )
            || expectedStepVersion < 1L
            || !TryReadRequiredGuid(root, "brewPlanId", out var brewPlanId)
            || !TryReadRequiredGuid(root, "planRevisionId", out var planRevisionId)
            || !TryReadOptionalGuid(
                root,
                "previousCurrentCalculationId",
                out var previousCurrentCalculationId
            )
            || (
                previousCurrentCalculationId.HasValue
                && previousCurrentCalculationId.Value == Guid.Empty
            )
            || !TryReadRequiredBool(root, "wasConfirmed", out var wasConfirmed)
            || !TryReadOptionalString(root, "confirmedPreviewHash", out var confirmedPreviewHash)
            || !TryReadOptionalStringArray(root, "consequenceCodes", out var consequenceCodes)
            || !TryReadOptionalDateTimeOffset(
                root,
                "previewIssuedAtUtc",
                out var previewIssuedAtUtc
            )
            || !TryReadOptionalDateTimeOffset(
                root,
                "previewExpiresAtUtc",
                out var previewExpiresAtUtc
            )
            || !TryReadRequiredDateTimeOffset(root, "committedAt", out var jsonCommittedAt)
            || jsonCommittedAt != committedAt.ToUniversalTime()
            || !TryReadOptionalSnapshot(root, "previousSelection", out var previousSelection)
            || !TryReadOptionalSnapshot(root, "currentSelection", out var currentSelection)
        )
        {
            return false;
        }

        if (wasConfirmed)
        {
            if (
                confirmedPreviewHash is null
                || !BrewSessionBoilStepValidation.IsLowerHex64(confirmedPreviewHash)
                || consequenceCodes is null
                || consequenceCodes.Count == 0
                || !previewIssuedAtUtc.HasValue
                || !previewExpiresAtUtc.HasValue
                || previewIssuedAtUtc.Value.UtcTicks % 10L != 0L
                || previewExpiresAtUtc.Value.UtcTicks % 10L != 0L
                || previewIssuedAtUtc.Value > DateTimeOffset.MaxValue - confirmationLifetime
                || previewIssuedAtUtc.Value + confirmationLifetime != previewExpiresAtUtc.Value
            )
            {
                return false;
            }
        }
        else if (
            confirmedPreviewHash is not null
            || consequenceCodes is not null
            || previewIssuedAtUtc.HasValue
            || previewExpiresAtUtc.HasValue
        )
        {
            return false;
        }

        var result = new BrewSessionBoilStepResult(
            brewSessionId,
            sessionVersion,
            action,
            stepId,
            previousSelection,
            currentSelection,
            Committed: true,
            WasReplayed: true,
            OperationId: operationId,
            CommittedAt: committedAt,
            Preview: null
        );
        parsed = new ParsedBoilStepAudit(
            result,
            schemaVersion,
            expectedSessionVersion,
            expectedStepVersion,
            brewPlanId,
            planRevisionId,
            previousCurrentCalculationId,
            consequenceCodes,
            previewIssuedAtUtc,
            previewExpiresAtUtc,
            wasConfirmed,
            confirmedPreviewHash,
            jsonCommittedAt
        );
        return true;
    }

    private static void WriteNullableSnapshot(
        Utf8JsonWriter writer,
        string name,
        BrewSessionBoilStepSnapshot? snapshot
    )
    {
        if (snapshot is null)
        {
            writer.WriteNull(name);
            return;
        }

        writer.WritePropertyName(name);
        writer.WriteStartObject();
        writer.WriteString("stepId", snapshot.StepId.ToString("D"));
        writer.WriteNumber("concurrencyVersion", snapshot.ConcurrencyVersion);
        writer.WriteString("kind", snapshot.Kind);
        writer.WriteString("nameSnapshot", snapshot.NameSnapshot);
        writer.WriteString("status", snapshot.Status);
        WriteNullableDateTimeOffset(writer, "actualStartAt", snapshot.ActualStartAt);
        WriteNullableDateTimeOffset(writer, "actualEndAt", snapshot.ActualEndAt);
        writer.WriteEndObject();
    }

    private static bool TryReadOptionalSnapshot(
        JsonElement obj,
        string name,
        out BrewSessionBoilStepSnapshot? snapshot
    )
    {
        snapshot = null;
        if (!obj.TryGetProperty(name, out var prop))
        {
            return false;
        }

        if (prop.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (prop.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (
            !TryReadRequiredGuid(prop, "stepId", out var stepId)
            || !TryReadRequiredLong(prop, "concurrencyVersion", out var concurrencyVersion)
            || concurrencyVersion < 1L
            || !TryReadRequiredString(prop, "kind", out var kind)
            || !string.Equals(kind, "Timed", StringComparison.Ordinal)
            || !TryReadRequiredString(prop, "nameSnapshot", out var nameSnapshot)
            || string.IsNullOrWhiteSpace(nameSnapshot)
            || !TryReadRequiredString(prop, "status", out var status)
            || !BrewSessionBoilStepValidation.IsKnownStepStatus(status)
            || !TryReadOptionalDateTimeOffset(prop, "actualStartAt", out var actualStartAt)
            || !TryReadOptionalDateTimeOffset(prop, "actualEndAt", out var actualEndAt)
            || BrewSessionBoilStepValidation.HasSubMicrosecondPrecision(actualStartAt)
            || BrewSessionBoilStepValidation.HasSubMicrosecondPrecision(actualEndAt)
            || (
                actualStartAt.HasValue
                && actualEndAt.HasValue
                && actualEndAt.Value < actualStartAt.Value
            )
        )
        {
            return false;
        }

        snapshot = new BrewSessionBoilStepSnapshot(
            stepId,
            concurrencyVersion,
            kind,
            nameSnapshot,
            status,
            actualStartAt,
            actualEndAt
        );
        return true;
    }

    private static void WriteNullableString(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is null)
        {
            writer.WriteNull(name);
            return;
        }

        writer.WriteString(name, value);
    }

    private static void WriteNullableGuid(Utf8JsonWriter writer, string name, Guid? value)
    {
        if (!value.HasValue)
        {
            writer.WriteNull(name);
            return;
        }

        writer.WriteString(name, value.Value.ToString("D"));
    }

    private static void WriteNullableDateTimeOffset(
        Utf8JsonWriter writer,
        string name,
        DateTimeOffset? value
    )
    {
        if (!value.HasValue)
        {
            writer.WriteNull(name);
            return;
        }

        writer.WriteString(name, value.Value.ToUniversalTime().ToString("O"));
    }

    private static void WriteNullableStringArray(
        Utf8JsonWriter writer,
        string name,
        IReadOnlyList<string>? values
    )
    {
        if (values is null)
        {
            writer.WriteNull(name);
            return;
        }

        writer.WritePropertyName(name);
        writer.WriteStartArray();
        foreach (var item in values)
        {
            writer.WriteStringValue(item);
        }

        writer.WriteEndArray();
    }

    private static bool TryReadRequiredBool(JsonElement obj, string name, out bool value)
    {
        value = false;
        if (
            !obj.TryGetProperty(name, out var prop)
            || (prop.ValueKind != JsonValueKind.True && prop.ValueKind != JsonValueKind.False)
        )
        {
            return false;
        }

        value = prop.GetBoolean();
        return true;
    }

    private static bool TryReadRequiredString(JsonElement obj, string name, out string value)
    {
        value = string.Empty;
        if (!obj.TryGetProperty(name, out var prop) || prop.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        var str = prop.GetString();
        if (string.IsNullOrEmpty(str))
        {
            return false;
        }

        value = str;
        return true;
    }

    private static bool TryReadOptionalString(JsonElement obj, string name, out string? value)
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

        if (prop.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = prop.GetString();
        return true;
    }

    private static bool TryReadOptionalStringArray(
        JsonElement obj,
        string name,
        out IReadOnlyList<string>? values
    )
    {
        values = null;
        if (!obj.TryGetProperty(name, out var prop))
        {
            return false;
        }

        if (prop.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (prop.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var list = new List<string>();
        foreach (var item in prop.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            var str = item.GetString();
            if (string.IsNullOrWhiteSpace(str))
            {
                return false;
            }

            list.Add(str);
        }

        values = list;
        return true;
    }

    private static bool TryReadRequiredGuid(JsonElement obj, string name, out Guid value)
    {
        value = Guid.Empty;
        if (!obj.TryGetProperty(name, out var prop) || prop.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        return Guid.TryParse(prop.GetString(), out value) && value != Guid.Empty;
    }

    private static bool TryReadOptionalGuid(JsonElement obj, string name, out Guid? value)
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

        if (prop.ValueKind != JsonValueKind.String || !Guid.TryParse(prop.GetString(), out var g))
        {
            return false;
        }

        value = g;
        return true;
    }

    private static bool TryReadRequiredLong(JsonElement obj, string name, out long value)
    {
        value = 0L;
        return obj.TryGetProperty(name, out var prop)
            && prop.ValueKind == JsonValueKind.Number
            && prop.TryGetInt64(out value);
    }

    private static bool TryReadRequiredInt(JsonElement obj, string name, out int value)
    {
        value = 0;
        return obj.TryGetProperty(name, out var prop)
            && prop.ValueKind == JsonValueKind.Number
            && prop.TryGetInt32(out value);
    }

    private static bool TryReadRequiredDateTimeOffset(
        JsonElement obj,
        string name,
        out DateTimeOffset value
    )
    {
        value = default;
        if (!obj.TryGetProperty(name, out var prop) || prop.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        return TryParseExactUtcDateTimeOffset(prop.GetString(), out value);
    }

    private static bool TryReadOptionalDateTimeOffset(
        JsonElement obj,
        string name,
        out DateTimeOffset? value
    )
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
            prop.ValueKind != JsonValueKind.String
            || !TryParseExactUtcDateTimeOffset(prop.GetString(), out var parsed)
        )
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private static bool TryParseExactUtcDateTimeOffset(string? raw, out DateTimeOffset utcValue)
    {
        utcValue = default;
        if (string.IsNullOrEmpty(raw))
        {
            return false;
        }

        var match = strictIsoTimestampRegex.Match(raw);
        if (!match.Success)
        {
            return false;
        }

        var main = match.Groups["main"].Value;
        var tz = match.Groups["tz"].Value;
        var fracGroup = match.Groups["frac"];
        string normalized;
        string format;

        if (fracGroup.Success)
        {
            var trimmedFrac = fracGroup.Value.TrimEnd('0');
            if (trimmedFrac.Length > 7)
            {
                return false;
            }

            if (trimmedFrac.Length > 0)
            {
                normalized = main + "." + trimmedFrac.PadRight(7, '0') + tz;
                format = "yyyy-MM-dd'T'HH:mm:ss.fffffffK";
            }
            else
            {
                normalized = main + tz;
                format = "yyyy-MM-dd'T'HH:mm:ssK";
            }
        }
        else
        {
            normalized = main + tz;
            format = "yyyy-MM-dd'T'HH:mm:ssK";
        }

        if (
            !DateTimeOffset.TryParseExact(
                normalized,
                format,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var dto
            )
        )
        {
            return false;
        }

        utcValue = dto.ToUniversalTime();
        return true;
    }
}
