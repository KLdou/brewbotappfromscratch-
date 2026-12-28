using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using BrewBotApp.Application.BrewMeasurements.Models.Results;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class BrewMeasurementSelectionAuditSnapshots
{
    private const int legacySchemaVersion = 1;
    private const int currentSchemaVersion = 2;

    private static readonly Regex strictDecimalRegex = new(
        @"^-?\d+(?:\.\d+)?$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled
    );

    private static readonly Regex strictIsoTimestampRegex = new(
        @"^(?<main>\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2})(?:\.(?<frac>\d+))?(?<tz>Z|[+-]\d{2}:\d{2})$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled
    );

    internal sealed record ParsedSelectionAudit(
        BrewMeasurementSelectionResult Result,
        int SchemaVersion,
        int? CreatedCorrectionCount,
        bool WasConfirmed,
        string? ConfirmedPreviewHash
    );

    internal sealed record ParsedCorrectionAudit(
        BrewMeasurementCorrectionResult Result,
        int SchemaVersion,
        int? CreatedCorrectionCount
    );

    public static JsonDocument CreateSelectionAudit(
        BrewMeasurementSelectionResult result,
        int createdCorrectionCount,
        string? confirmedPreviewHash = null
    )
    {
        ArgumentNullException.ThrowIfNull(result);
        if (
            createdCorrectionCount is < 0 or > 2
            || createdCorrectionCount != result.Corrections.Count
        )
        {
            throw new ArgumentOutOfRangeException(
                nameof(createdCorrectionCount),
                createdCorrectionCount,
                "createdCorrectionCount must match the actually inserted correction rows (0..2)."
            );
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteNumber("createdCorrectionCount", createdCorrectionCount);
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

    public static JsonDocument CreateCorrectionAudit(
        BrewMeasurementCorrectionResult result,
        int createdCorrectionCount
    )
    {
        ArgumentNullException.ThrowIfNull(result);
        if (createdCorrectionCount != 1 || createdCorrectionCount != result.Corrections.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(createdCorrectionCount),
                createdCorrectionCount,
                "createdCorrectionCount must equal 1 and match the inserted correction row."
            );
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteNumber("createdCorrectionCount", createdCorrectionCount);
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
            !TryReadVersionAndCorrectionCount(root, out var schemaVersion, out var createdCount)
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
            || (schemaVersion == currentSchemaVersion && createdCount != corrections.Count)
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
        parsed = new ParsedSelectionAudit(
            result,
            schemaVersion,
            createdCount,
            wasConfirmed,
            confirmedPreviewHash
        );
        return true;
    }

    public static bool TryParseCorrectionAudit(
        JsonDocument? document,
        Guid operationId,
        DateTimeOffset committedAt,
        out ParsedCorrectionAudit? parsed
    )
    {
        parsed = null;
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var root = document.RootElement;
        if (
            !TryReadVersionAndCorrectionCount(root, out var schemaVersion, out var createdCount)
            || !TryReadRequiredGuid(root, "brewSessionId", out var brewSessionId)
            || !TryReadRequiredLong(root, "sessionConcurrencyVersion", out var sessionVersion)
            || sessionVersion < 1
            || !TryReadRequiredGuid(root, "measurementId", out var measurementId)
            || !TryReadRequiredGuid(root, "revisionId", out var revisionId)
            || !TryReadCorrections(root, out var corrections)
            || (schemaVersion == currentSchemaVersion && createdCount != corrections.Count)
        )
        {
            return false;
        }

        var result = new BrewMeasurementCorrectionResult(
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
        parsed = new ParsedCorrectionAudit(result, schemaVersion, createdCount);
        return true;
    }

    private static bool TryReadVersionAndCorrectionCount(
        JsonElement root,
        out int schemaVersion,
        out int? createdCorrectionCount
    )
    {
        createdCorrectionCount = null;
        if (!TryReadRequiredInt(root, "schemaVersion", out schemaVersion))
        {
            return false;
        }

        if (schemaVersion == legacySchemaVersion)
        {
            return !root.TryGetProperty("createdCorrectionCount", out _);
        }

        if (schemaVersion == currentSchemaVersion)
        {
            if (
                !TryReadRequiredInt(root, "createdCorrectionCount", out var count)
                || count is < 0 or > 2
            )
            {
                return false;
            }

            createdCorrectionCount = count;
            return true;
        }

        return false;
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
            writer.WritePropertyName("warningCodes");
            writer.WriteStartArray();
            foreach (var warningCode in c.WarningCodes)
            {
                writer.WriteStringValue(warningCode);
            }

            writer.WriteEndArray();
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
                || !TryReadOptionalWarningCodes(item, out var warningCodes)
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
                {
                    WarningCodes = warningCodes,
                }
            );
        }

        corrections = list;
        return true;
    }

    private static bool TryReadOptionalWarningCodes(
        JsonElement item,
        out IReadOnlyList<string> warningCodes
    )
    {
        warningCodes = [];
        if (!item.TryGetProperty("warningCodes", out var value))
        {
            return true;
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var codes = new List<string>();
        foreach (var code in value.EnumerateArray())
        {
            if (
                code.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(code.GetString())
            )
            {
                return false;
            }

            codes.Add(code.GetString()!);
        }

        warningCodes = codes;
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

        return TryParseExactDecimal(prop.GetString(), out value);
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
            || !TryParseExactDecimal(prop.GetString(), out var d)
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
        if (!obj.TryGetProperty(name, out var prop) || prop.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        return TryParseExactUtcDateTimeOffset(prop.GetString(), out value);
    }

    private static bool TryParseExactDecimal(string? raw, out decimal value)
    {
        value = 0m;
        if (string.IsNullOrEmpty(raw) || !strictDecimalRegex.IsMatch(raw))
        {
            return false;
        }

        if (
            !decimal.TryParse(
                raw,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out value
            )
        )
        {
            return false;
        }

        // Lossless round-trip check: rejects silent rounding beyond System.Decimal precision
        // while allowing equivalent trailing fractional zeros and valid zero/negative values.
        return string.Equals(
            CanonicalizeDecimalDigits(raw),
            CanonicalizeDecimalDigits(value.ToString(CultureInfo.InvariantCulture)),
            StringComparison.Ordinal
        );
    }

    private static string CanonicalizeDecimalDigits(string raw)
    {
        var isNegative = raw[0] == '-';
        var unsigned = isNegative ? raw[1..] : raw;
        var dotIndex = unsigned.IndexOf('.', StringComparison.Ordinal);
        var intPart = (dotIndex >= 0 ? unsigned[..dotIndex] : unsigned).TrimStart('0');
        var fracPart = (dotIndex >= 0 ? unsigned[(dotIndex + 1)..] : string.Empty).TrimEnd('0');

        if (intPart.Length == 0 && fracPart.Length == 0)
        {
            return "0";
        }

        var normalizedInt = intPart.Length == 0 ? "0" : intPart;
        var sign = isNegative ? "-" : string.Empty;
        return fracPart.Length == 0 ? sign + normalizedInt : sign + normalizedInt + "." + fracPart;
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
                // Non-zero fractional digits beyond 100 ns tick precision would be silently rounded.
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
