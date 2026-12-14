using System.Globalization;
using System.Text.Json;
using BrewBotApp.Application.BrewMeasurements.Models.Results;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class BrewMeasurementSelectionAuditSnapshots
{
    private const int currentSchemaVersion = 1;

    internal sealed record ParsedSelectionAudit(
        BrewMeasurementSelectionResult Result,
        bool WasConfirmed,
        string? ConfirmedPreviewHash
    );

    public static JsonDocument CreateSelectionAudit(
        BrewMeasurementSelectionResult result,
        string? confirmedPreviewHash = null
    )
    {
        ArgumentNullException.ThrowIfNull(result);

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteString("brewSessionId", result.BrewSessionId.ToString("D"));
            writer.WriteNumber("sessionConcurrencyVersion", result.SessionConcurrencyVersion);
            writer.WriteString("role", result.Role);
            writer.WriteString("action", result.Action);
            writer.WriteString("measurementId", result.MeasurementId.ToString("D"));
            writer.WriteString("revisionId", result.RevisionId.ToString("D"));
            writer.WriteBoolean("wasConfirmed", confirmedPreviewHash is not null);
            WriteNullableString(writer, "confirmedPreviewHash", confirmedPreviewHash);
            WriteNullableSelectionSnapshot(writer, "previousSelection", result.PreviousSelection);
            WriteNullableSelectionSnapshot(writer, "currentSelection", result.CurrentSelection);
            WriteCorrections(writer, result.Corrections);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static JsonDocument CreateCorrectionAudit(BrewMeasurementCorrectionResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteString("brewSessionId", result.BrewSessionId.ToString("D"));
            writer.WriteNumber("sessionConcurrencyVersion", result.SessionConcurrencyVersion);
            writer.WriteString("measurementId", result.MeasurementId.ToString("D"));
            writer.WriteString("revisionId", result.RevisionId.ToString("D"));
            WriteCorrections(writer, result.Corrections);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseSelectionAudit(
        JsonDocument? document,
        Guid operationId,
        DateTimeOffset committedAt,
        out ParsedSelectionAudit? parsed
    )
    {
        parsed = null;
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var root = document.RootElement;
        if (
            !InventoryAuditJson.TryReadSchemaVersion(root, currentSchemaVersion)
            || !TryReadRequiredGuid(root, "brewSessionId", out var brewSessionId)
            || !TryReadRequiredLong(root, "sessionConcurrencyVersion", out var sessionVersion)
            || sessionVersion < 1
            || !TryReadRequiredString(root, "role", out var role)
            || !TryReadRequiredString(root, "action", out var action)
            || !TryReadRequiredGuid(root, "measurementId", out var measurementId)
            || !TryReadRequiredGuid(root, "revisionId", out var revisionId)
            || !TryReadRequiredBool(root, "wasConfirmed", out var wasConfirmed)
            || !TryReadOptionalString(root, "confirmedPreviewHash", out var confirmedPreviewHash)
            || (wasConfirmed && string.IsNullOrWhiteSpace(confirmedPreviewHash))
            || (!wasConfirmed && confirmedPreviewHash is not null)
            || !TryReadOptionalSelectionSnapshot(root, "previousSelection", out var previous)
            || !TryReadOptionalSelectionSnapshot(root, "currentSelection", out var current)
            || !TryReadCorrections(root, out var corrections)
        )
        {
            return false;
        }

        var result = new BrewMeasurementSelectionResult(
            brewSessionId,
            sessionVersion,
            role,
            action,
            measurementId,
            revisionId,
            Committed: true,
            WasReplayed: true,
            OperationId: operationId,
            CommittedAt: committedAt,
            PreviousSelection: previous,
            CurrentSelection: current,
            Corrections: corrections,
            Preview: null
        );
        parsed = new ParsedSelectionAudit(result, wasConfirmed, confirmedPreviewHash);
        return true;
    }

    public static bool TryParseCorrectionAudit(
        JsonDocument? document,
        Guid operationId,
        DateTimeOffset committedAt,
        out BrewMeasurementCorrectionResult? result
    )
    {
        result = null;
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var root = document.RootElement;
        if (
            !InventoryAuditJson.TryReadSchemaVersion(root, currentSchemaVersion)
            || !TryReadRequiredGuid(root, "brewSessionId", out var brewSessionId)
            || !TryReadRequiredLong(root, "sessionConcurrencyVersion", out var sessionVersion)
            || sessionVersion < 1
            || !TryReadRequiredGuid(root, "measurementId", out var measurementId)
            || !TryReadRequiredGuid(root, "revisionId", out var revisionId)
            || !TryReadCorrections(root, out var corrections)
        )
        {
            return false;
        }

        result = new BrewMeasurementCorrectionResult(
            brewSessionId,
            sessionVersion,
            measurementId,
            revisionId,
            Committed: true,
            WasReplayed: true,
            OperationId: operationId,
            CommittedAt: committedAt,
            Corrections: corrections
        );
        return true;
    }

    private static void WriteNullableSelectionSnapshot(
        Utf8JsonWriter writer,
        string name,
        BrewMeasurementSelectionSnapshot? snapshot
    )
    {
        if (snapshot is null)
        {
            writer.WriteNull(name);
            return;
        }

        writer.WritePropertyName(name);
        writer.WriteStartObject();
        writer.WriteString("measurementId", snapshot.MeasurementId.ToString("D"));
        writer.WriteString("revisionId", snapshot.RevisionId.ToString("D"));
        writer.WriteNumber("revisionNumber", snapshot.RevisionNumber);
        writer.WriteString("kind", snapshot.Kind);
        writer.WriteString("rawValue", snapshot.RawValue.ToString(CultureInfo.InvariantCulture));
        writer.WriteString("rawUnit", snapshot.RawUnit);
        writer.WriteString("method", snapshot.Method);
        writer.WriteString("stage", snapshot.Stage);
        writer.WriteString("fermentationContext", snapshot.FermentationContext);
        writer.WriteEndObject();
    }

    private static void WriteCorrections(
        Utf8JsonWriter writer,
        IReadOnlyList<BrewMeasurementCorrection> corrections
    )
    {
        writer.WritePropertyName("corrections");
        writer.WriteStartArray();
        foreach (var c in corrections)
        {
            writer.WriteStartObject();
            writer.WriteString("correctionId", c.CorrectionId.ToString("D"));
            writer.WriteString("measurementRevisionId", c.MeasurementRevisionId.ToString("D"));
            writer.WriteString("formulaKey", c.FormulaKey);
            writer.WriteString("formulaVersion", c.FormulaVersion);
            writer.WriteString("state", c.State);
            WriteNullableDecimal(writer, "correctedValue", c.CorrectedValue);
            WriteNullableString(writer, "correctedUnit", c.CorrectedUnit);
            WriteNullableGuid(writer, "originalExtractRevisionId", c.OriginalExtractRevisionId);
            WriteNullableDecimal(writer, "originalExtractBrix", c.OriginalExtractBrix);
            WriteNullableString(writer, "unavailableReason", c.UnavailableReason);
            writer.WriteString("createdAt", c.CreatedAt.ToUniversalTime().ToString("O"));
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static bool TryReadOptionalSelectionSnapshot(
        JsonElement obj,
        string name,
        out BrewMeasurementSelectionSnapshot? snapshot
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
            !TryReadRequiredGuid(prop, "measurementId", out var measurementId)
            || !TryReadRequiredGuid(prop, "revisionId", out var revisionId)
            || !TryReadRequiredInt(prop, "revisionNumber", out var revisionNumber)
            || revisionNumber < 1
            || !TryReadRequiredString(prop, "kind", out var kind)
            || !TryReadRequiredDecimal(prop, "rawValue", out var rawValue)
            || !TryReadRequiredString(prop, "rawUnit", out var rawUnit)
            || !TryReadRequiredString(prop, "method", out var method)
            || !TryReadRequiredString(prop, "stage", out var stage)
            || !TryReadRequiredString(prop, "fermentationContext", out var fermentationContext)
        )
        {
            return false;
        }

        snapshot = new BrewMeasurementSelectionSnapshot(
            measurementId,
            revisionId,
            revisionNumber,
            kind,
            rawValue,
            rawUnit,
            method,
            stage,
            fermentationContext
        );
        return true;
    }

    private static bool TryReadCorrections(
        JsonElement obj,
        out IReadOnlyList<BrewMeasurementCorrection> corrections
    )
    {
        corrections = [];
        if (!obj.TryGetProperty("corrections", out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var seenIds = new HashSet<Guid>();
        var list = new List<BrewMeasurementCorrection>();
        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            if (
                !TryReadRequiredGuid(item, "correctionId", out var correctionId)
                || !seenIds.Add(correctionId)
                || !TryReadRequiredGuid(item, "measurementRevisionId", out var revId)
                || !TryReadRequiredString(item, "formulaKey", out var formulaKey)
                || !TryReadRequiredString(item, "formulaVersion", out var formulaVersion)
                || !TryReadRequiredString(item, "state", out var state)
                || !TryReadOptionalDecimal(item, "correctedValue", out var correctedValue)
                || !TryReadOptionalString(item, "correctedUnit", out var correctedUnit)
                || !TryReadOptionalGuid(item, "originalExtractRevisionId", out var ogRevId)
                || (ogRevId.HasValue && ogRevId.Value == Guid.Empty)
                || !TryReadOptionalDecimal(item, "originalExtractBrix", out var ogBrix)
                || !TryReadOptionalString(item, "unavailableReason", out var reason)
                || !TryReadRequiredDateTimeOffset(item, "createdAt", out var createdAt)
            )
            {
                return false;
            }

            var isCalculated = string.Equals(state, "Calculated", StringComparison.Ordinal);
            var isUnavailable = string.Equals(state, "Unavailable", StringComparison.Ordinal);
            if (!isCalculated && !isUnavailable)
            {
                return false;
            }

            if (
                isCalculated
                && (
                    !correctedValue.HasValue
                    || string.IsNullOrWhiteSpace(correctedUnit)
                    || reason is not null
                )
            )
            {
                return false;
            }

            if (
                isUnavailable
                && (
                    correctedValue.HasValue
                    || correctedUnit is not null
                    || string.IsNullOrWhiteSpace(reason)
                )
            )
            {
                return false;
            }

            if (ogBrix.HasValue && (!ogRevId.HasValue || ogBrix.Value < 0m || ogBrix.Value > 100m))
            {
                return false;
            }

            list.Add(
                new BrewMeasurementCorrection(
                    correctionId,
                    revId,
                    formulaKey,
                    formulaVersion,
                    state,
                    correctedValue,
                    correctedUnit,
                    ogRevId,
                    ogBrix,
                    reason,
                    createdAt
                )
            );
        }

        corrections = list;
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

    private static void WriteNullableDecimal(Utf8JsonWriter writer, string name, decimal? value)
    {
        if (!value.HasValue)
        {
            writer.WriteNull(name);
            return;
        }

        writer.WriteString(name, value.Value.ToString(CultureInfo.InvariantCulture));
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
        value = 0;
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

    private static bool TryReadRequiredDecimal(JsonElement obj, string name, out decimal value)
    {
        value = 0m;
        if (!obj.TryGetProperty(name, out var prop) || prop.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        return decimal.TryParse(
            prop.GetString(),
            NumberStyles.Number,
            CultureInfo.InvariantCulture,
            out value
        );
    }

    private static bool TryReadOptionalDecimal(JsonElement obj, string name, out decimal? value)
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
            || !decimal.TryParse(
                prop.GetString(),
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out var d
            )
        )
        {
            return false;
        }

        value = d;
        return true;
    }

    private static bool TryReadRequiredDateTimeOffset(
        JsonElement obj,
        string name,
        out DateTimeOffset value
    )
    {
        value = default;
        if (
            !obj.TryGetProperty(name, out var prop)
            || prop.ValueKind != JsonValueKind.String
            || !DateTimeOffset.TryParse(
                prop.GetString(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var dto
            )
        )
        {
            return false;
        }

        value = dto.ToUniversalTime();
        return true;
    }
}
