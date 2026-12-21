using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using BrewBotApp.Application.BrewMeasurements.Models.Results;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class BrewActualResultAuditSnapshots
{
    private const int currentSchemaVersion = 1;

    private static readonly Regex strictDecimalRegex = new(
        @"^-?\d+(?:\.\d+)?$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled
    );

    private static readonly Regex strictIsoTimestampRegex = new(
        @"^(?<main>\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2})(?:\.(?<frac>\d+))?(?<tz>Z|[+-]\d{2}:\d{2})$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled
    );

    internal sealed record AuditMeasurementInputKey(
        string Role,
        Guid MeasurementId,
        Guid MeasurementRevisionId,
        Guid CorrectionId
    );

    internal sealed record AuditUsageInputKey(Guid UsageId, Guid UsageRevisionId);

    internal sealed record ParsedRecalculateAudit(
        int SchemaVersion,
        Guid BrewSessionId,
        long ExpectedSessionConcurrencyVersion,
        long SessionConcurrencyVersion,
        Guid CalculationId,
        Guid? PreviousCalculationId,
        int CreatedCorrectionCount,
        IReadOnlyList<Guid> CreatedCorrectionIds,
        DateTimeOffset CommittedAtUtc,
        string EngineVersion,
        string EfficiencySource,
        decimal? EffectiveEfficiencyPercent,
        string? EffectiveEfficiencyBasis,
        decimal? PreBoilMl,
        decimal? PostBoilMl,
        decimal? IntoFermenterMl,
        decimal? PackagedMl,
        decimal? PredictedIntoFermenterMl,
        decimal? Ibu,
        string? IbuMethod,
        string? IbuFormulaVersion,
        decimal? ColorEbc,
        decimal? OgBrix,
        decimal? FgBrix,
        decimal? AbvPercent,
        string? AbvMethod,
        string? AbvFormulaVersion,
        Guid? BoilStepId,
        long? BoilStepVersion,
        string? BoilStepStatus,
        DateTimeOffset? BoilStartedAt,
        DateTimeOffset? BoilEndedAt,
        IReadOnlyList<string> MissingInputCodes,
        IReadOnlyList<AuditMeasurementInputKey> MeasurementInputs,
        IReadOnlyList<AuditUsageInputKey> UsageInputs
    );

    public static JsonDocument CreateRecalculateAudit(
        BrewActualResultCommandResult result,
        BrewActualResultWriteReceipt receipt,
        long expectedSessionConcurrencyVersion
    )
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(receipt);
        if (result.CalculationId != receipt.CalculationId)
        {
            throw new ArgumentException("CalculationId mismatch between result and receipt.");
        }

        var snapshot = result.Snapshot;
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteString("brewSessionId", result.BrewSessionId.ToString("D"));
            writer.WriteNumber(
                "expectedSessionConcurrencyVersion",
                expectedSessionConcurrencyVersion
            );
            writer.WriteNumber("sessionConcurrencyVersion", result.SessionConcurrencyVersion);
            writer.WriteString("calculationId", result.CalculationId.ToString("D"));
            WriteNullableGuid(writer, "previousCalculationId", result.PreviousCalculationId);
            writer.WriteNumber("createdCorrectionCount", result.CreatedCorrectionIds.Count);
            WriteGuidArray(writer, "createdCorrectionIds", result.CreatedCorrectionIds);
            writer.WriteString("committedAt", result.CommittedAt.ToUniversalTime().ToString("O"));

            writer.WriteString("engineVersion", snapshot.EngineVersion);
            writer.WriteString("efficiencySource", snapshot.EfficiencySource);
            WriteNullableDecimal(
                writer,
                "effectiveEfficiencyPercent",
                snapshot.EffectiveEfficiencyPercent
            );
            WriteNullableString(
                writer,
                "effectiveEfficiencyBasis",
                snapshot.EffectiveEfficiencyBasis
            );
            WriteNullableDecimal(writer, "preBoilMl", snapshot.PreBoilMl);
            WriteNullableDecimal(writer, "postBoilMl", snapshot.PostBoilMl);
            WriteNullableDecimal(writer, "intoFermenterMl", snapshot.IntoFermenterMl);
            WriteNullableDecimal(writer, "packagedMl", snapshot.PackagedMl);
            WriteNullableDecimal(
                writer,
                "predictedIntoFermenterMl",
                snapshot.PredictedIntoFermenterMl
            );
            WriteNullableDecimal(writer, "ibu", snapshot.Ibu);
            WriteNullableString(writer, "ibuMethod", snapshot.IbuMethod);
            WriteNullableString(writer, "ibuFormulaVersion", snapshot.IbuFormulaVersion);
            WriteNullableDecimal(writer, "colorEbc", snapshot.ColorEbc);
            WriteNullableDecimal(writer, "ogBrix", snapshot.OgBrix);
            WriteNullableDecimal(writer, "fgBrix", snapshot.FgBrix);
            WriteNullableDecimal(writer, "abvPercent", snapshot.AbvPercent);
            WriteNullableString(writer, "abvMethod", snapshot.AbvMethod);
            WriteNullableString(writer, "abvFormulaVersion", snapshot.AbvFormulaVersion);
            WriteNullableGuid(writer, "boilStepId", snapshot.BoilStepId);
            WriteNullableLong(writer, "boilStepVersion", snapshot.BoilStepVersion);
            WriteNullableString(writer, "boilStepStatus", snapshot.BoilStepStatus);
            WriteNullableDateTimeOffset(writer, "boilStartedAt", snapshot.BoilStartedAt);
            WriteNullableDateTimeOffset(writer, "boilEndedAt", snapshot.BoilEndedAt);
            WriteStringArray(writer, "missingInputCodes", snapshot.MissingInputCodes);

            writer.WriteNumber("measurementInputCount", receipt.MeasurementInputs.Count);
            writer.WritePropertyName("measurementInputs");
            writer.WriteStartArray();
            foreach (var mi in receipt.MeasurementInputs)
            {
                writer.WriteStartObject();
                writer.WriteString("role", mi.Role);
                writer.WriteString("measurementId", mi.MeasurementId.ToString("D"));
                writer.WriteString("measurementRevisionId", mi.MeasurementRevisionId.ToString("D"));
                writer.WriteString("correctionId", mi.CorrectionId.ToString("D"));
                writer.WriteEndObject();
            }

            writer.WriteEndArray();

            writer.WriteNumber("usageInputCount", receipt.UsageInputs.Count);
            writer.WritePropertyName("usageInputs");
            writer.WriteStartArray();
            foreach (var ui in receipt.UsageInputs)
            {
                writer.WriteStartObject();
                writer.WriteString("usageId", ui.UsageId.ToString("D"));
                writer.WriteString("usageRevisionId", ui.UsageRevisionId.ToString("D"));
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseRecalculateAudit(
        JsonDocument? document,
        DateTimeOffset committedAt,
        out ParsedRecalculateAudit? parsed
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
            || !TryReadRequiredLong(
                root,
                "expectedSessionConcurrencyVersion",
                out var expectedSessionVersion
            )
            || expectedSessionVersion < 1L
            || expectedSessionVersion == long.MaxValue
            || !TryReadRequiredLong(root, "sessionConcurrencyVersion", out var sessionVersion)
            || sessionVersion != expectedSessionVersion + 1L
            || !TryReadRequiredGuid(root, "calculationId", out var calculationId)
            || !TryReadOptionalGuid(root, "previousCalculationId", out var previousCalculationId)
            || (
                previousCalculationId.HasValue
                && (
                    previousCalculationId.Value == Guid.Empty
                    || previousCalculationId.Value == calculationId
                )
            )
            || !TryReadRequiredInt(root, "createdCorrectionCount", out var createdCorrectionCount)
            || createdCorrectionCount < 0
            || !TryReadGuidArray(root, "createdCorrectionIds", out var createdCorrectionIds)
            || createdCorrectionCount != createdCorrectionIds.Count
            || !TryReadRequiredDateTimeOffset(root, "committedAt", out var jsonCommittedAt)
            || jsonCommittedAt != committedAt.ToUniversalTime()
            || !TryReadRequiredString(root, "engineVersion", out var engineVersion)
            || string.IsNullOrWhiteSpace(engineVersion)
            || !TryReadRequiredString(root, "efficiencySource", out var efficiencySource)
            || string.IsNullOrWhiteSpace(efficiencySource)
            || !TryReadOptionalDecimal(
                root,
                "effectiveEfficiencyPercent",
                out var effectiveEfficiencyPercent
            )
            || !TryReadOptionalString(
                root,
                "effectiveEfficiencyBasis",
                out var effectiveEfficiencyBasis
            )
            || !TryReadOptionalDecimal(root, "preBoilMl", out var preBoilMl)
            || !TryReadOptionalDecimal(root, "postBoilMl", out var postBoilMl)
            || !TryReadOptionalDecimal(root, "intoFermenterMl", out var intoFermenterMl)
            || !TryReadOptionalDecimal(root, "packagedMl", out var packagedMl)
            || !TryReadOptionalDecimal(
                root,
                "predictedIntoFermenterMl",
                out var predictedIntoFermenterMl
            )
            || !TryReadOptionalDecimal(root, "ibu", out var ibu)
            || !TryReadOptionalString(root, "ibuMethod", out var ibuMethod)
            || !TryReadOptionalString(root, "ibuFormulaVersion", out var ibuFormulaVersion)
            || !TryReadOptionalDecimal(root, "colorEbc", out var colorEbc)
            || !TryReadOptionalDecimal(root, "ogBrix", out var ogBrix)
            || !TryReadOptionalDecimal(root, "fgBrix", out var fgBrix)
            || !TryReadOptionalDecimal(root, "abvPercent", out var abvPercent)
            || !TryReadOptionalString(root, "abvMethod", out var abvMethod)
            || !TryReadOptionalString(root, "abvFormulaVersion", out var abvFormulaVersion)
            || !TryReadOptionalGuid(root, "boilStepId", out var boilStepId)
            || (boilStepId.HasValue && boilStepId.Value == Guid.Empty)
            || !TryReadOptionalLong(root, "boilStepVersion", out var boilStepVersion)
            || (boilStepVersion.HasValue && boilStepVersion.Value < 1L)
            || !TryReadOptionalString(root, "boilStepStatus", out var boilStepStatus)
            || !TryReadOptionalDateTimeOffset(root, "boilStartedAt", out var boilStartedAt)
            || !TryReadOptionalDateTimeOffset(root, "boilEndedAt", out var boilEndedAt)
            || !TryReadStringArray(root, "missingInputCodes", out var missingInputCodes)
            || !TryReadRequiredInt(root, "measurementInputCount", out var measurementInputCount)
            || measurementInputCount < 0
            || !TryReadMeasurementInputs(root, out var measurementInputs)
            || measurementInputs.Count != measurementInputCount
            || !TryReadRequiredInt(root, "usageInputCount", out var usageInputCount)
            || usageInputCount < 0
            || !TryReadUsageInputs(root, out var usageInputs)
            || usageInputs.Count != usageInputCount
        )
        {
            return false;
        }

        parsed = new ParsedRecalculateAudit(
            schemaVersion,
            brewSessionId,
            expectedSessionVersion,
            sessionVersion,
            calculationId,
            previousCalculationId,
            createdCorrectionCount,
            createdCorrectionIds,
            jsonCommittedAt,
            engineVersion,
            efficiencySource,
            effectiveEfficiencyPercent,
            effectiveEfficiencyBasis,
            preBoilMl,
            postBoilMl,
            intoFermenterMl,
            packagedMl,
            predictedIntoFermenterMl,
            ibu,
            ibuMethod,
            ibuFormulaVersion,
            colorEbc,
            ogBrix,
            fgBrix,
            abvPercent,
            abvMethod,
            abvFormulaVersion,
            boilStepId,
            boilStepVersion,
            boilStepStatus,
            boilStartedAt,
            boilEndedAt,
            missingInputCodes,
            measurementInputs,
            usageInputs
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

    private static void WriteNullableLong(Utf8JsonWriter writer, string name, long? value)
    {
        if (!value.HasValue)
        {
            writer.WriteNull(name);
            return;
        }

        writer.WriteNumber(name, value.Value);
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

    private static void WriteGuidArray(
        Utf8JsonWriter writer,
        string name,
        IReadOnlyList<Guid> values
    )
    {
        writer.WritePropertyName(name);
        writer.WriteStartArray();
        foreach (var id in values)
        {
            writer.WriteStringValue(id.ToString("D"));
        }

        writer.WriteEndArray();
    }

    private static void WriteStringArray(
        Utf8JsonWriter writer,
        string name,
        IReadOnlyList<string> values
    )
    {
        writer.WritePropertyName(name);
        writer.WriteStartArray();
        foreach (var item in values)
        {
            writer.WriteStringValue(item);
        }

        writer.WriteEndArray();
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
        value = 0L;
        return obj.TryGetProperty(name, out var prop)
            && prop.ValueKind == JsonValueKind.Number
            && prop.TryGetInt64(out value);
    }

    private static bool TryReadOptionalLong(JsonElement obj, string name, out long? value)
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

        if (prop.ValueKind != JsonValueKind.Number || !prop.TryGetInt64(out var l))
        {
            return false;
        }

        value = l;
        return true;
    }

    private static bool TryReadRequiredInt(JsonElement obj, string name, out int value)
    {
        value = 0;
        return obj.TryGetProperty(name, out var prop)
            && prop.ValueKind == JsonValueKind.Number
            && prop.TryGetInt32(out value);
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

    private static bool TryReadGuidArray(
        JsonElement obj,
        string name,
        out IReadOnlyList<Guid> values
    )
    {
        values = [];
        if (!obj.TryGetProperty(name, out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var list = new List<Guid>();
        var seen = new HashSet<Guid>();
        foreach (var item in arr.EnumerateArray())
        {
            if (
                item.ValueKind != JsonValueKind.String
                || !Guid.TryParse(item.GetString(), out var g)
                || g == Guid.Empty
                || !seen.Add(g)
            )
            {
                return false;
            }

            list.Add(g);
        }

        values = list;
        return true;
    }

    private static bool TryReadStringArray(
        JsonElement obj,
        string name,
        out IReadOnlyList<string> values
    )
    {
        values = [];
        if (!obj.TryGetProperty(name, out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            var str = item.GetString();
            if (string.IsNullOrWhiteSpace(str) || !seen.Add(str))
            {
                return false;
            }

            list.Add(str);
        }

        values = list;
        return true;
    }

    private static bool TryReadMeasurementInputs(
        JsonElement obj,
        out IReadOnlyList<AuditMeasurementInputKey> inputs
    )
    {
        inputs = [];
        if (
            !obj.TryGetProperty("measurementInputs", out var arr)
            || arr.ValueKind != JsonValueKind.Array
        )
        {
            return false;
        }

        var list = new List<AuditMeasurementInputKey>();
        var seenRoles = new HashSet<string>(StringComparer.Ordinal);
        var seenMeas = new HashSet<Guid>();
        var seenRevs = new HashSet<Guid>();

        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            if (
                !TryReadRequiredString(item, "role", out var role)
                || string.IsNullOrWhiteSpace(role)
                || !seenRoles.Add(role)
                || !TryReadRequiredGuid(item, "measurementId", out var measurementId)
                || !seenMeas.Add(measurementId)
                || !TryReadRequiredGuid(item, "measurementRevisionId", out var revId)
                || !seenRevs.Add(revId)
                || !TryReadRequiredGuid(item, "correctionId", out var corrId)
            )
            {
                return false;
            }

            list.Add(new AuditMeasurementInputKey(role, measurementId, revId, corrId));
        }

        inputs = list;
        return true;
    }

    private static bool TryReadUsageInputs(
        JsonElement obj,
        out IReadOnlyList<AuditUsageInputKey> inputs
    )
    {
        inputs = [];
        if (!obj.TryGetProperty("usageInputs", out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var list = new List<AuditUsageInputKey>();
        var seenUsages = new HashSet<Guid>();
        var seenRevs = new HashSet<Guid>();

        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            if (
                !TryReadRequiredGuid(item, "usageId", out var usageId)
                || !seenUsages.Add(usageId)
                || !TryReadRequiredGuid(item, "usageRevisionId", out var revId)
                || !seenRevs.Add(revId)
            )
            {
                return false;
            }

            list.Add(new AuditUsageInputKey(usageId, revId));
        }

        inputs = list;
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
