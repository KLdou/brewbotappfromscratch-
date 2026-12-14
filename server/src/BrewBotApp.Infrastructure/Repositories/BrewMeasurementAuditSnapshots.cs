using System.Globalization;
using System.Text.Json;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Results;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class BrewMeasurementAuditSnapshots
{
    private const int currentSchemaVersion = 1;

    internal sealed record ParsedMeasurementAudit(
        BrewMeasurementWriteResult Result,
        bool WasConfirmed,
        string? ConfirmedPreviewHash
    );

    public static JsonDocument CreateOperationAudit(
        BrewMeasurementWriteResult result,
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
            writer.WriteString("measurementId", result.MeasurementId.ToString("D"));
            writer.WriteNumber("sessionConcurrencyVersion", result.SessionConcurrencyVersion);
            writer.WriteString("revisionId", result.RevisionId!.Value.ToString("D"));
            writer.WriteNumber("revisionNumber", result.RevisionNumber!.Value);
            writer.WriteBoolean("wasConfirmed", confirmedPreviewHash is not null);
            WriteNullableString(writer, "confirmedPreviewHash", confirmedPreviewHash);

            writer.WritePropertyName("observation");
            WriteSnapshot(writer, result.Observation);

            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseOperationAudit(
        JsonDocument? document,
        Guid operationId,
        DateTimeOffset committedAt,
        out ParsedMeasurementAudit? parsed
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
            || !TryReadRequiredGuid(root, "measurementId", out var measurementId)
            || !TryReadRequiredLong(root, "sessionConcurrencyVersion", out var sessionVersion)
            || sessionVersion < 1
            || !TryReadRequiredGuid(root, "revisionId", out var revisionId)
            || !TryReadRequiredInt(root, "revisionNumber", out var revisionNumber)
            || revisionNumber < 1
            || !TryReadRequiredBool(root, "wasConfirmed", out var wasConfirmed)
            || !TryReadOptionalString(root, "confirmedPreviewHash", out var confirmedPreviewHash)
            || (wasConfirmed && string.IsNullOrWhiteSpace(confirmedPreviewHash))
            || (!wasConfirmed && confirmedPreviewHash is not null)
            || !root.TryGetProperty("observation", out var obsEl)
            || !TryReadSnapshot(obsEl, out var snapshot)
            || snapshot is null
        )
        {
            return false;
        }

        var result = new BrewMeasurementWriteResult(
            brewSessionId,
            measurementId,
            sessionVersion,
            Committed: true,
            WasReplayed: true,
            OperationId: operationId,
            RevisionId: revisionId,
            RevisionNumber: revisionNumber,
            CommittedAt: committedAt,
            Observation: snapshot,
            Preview: null
        );
        parsed = new ParsedMeasurementAudit(result, wasConfirmed, confirmedPreviewHash);
        return true;
    }

    private static void WriteSnapshot(Utf8JsonWriter writer, BrewObservationSnapshot s)
    {
        writer.WriteStartObject();
        writer.WriteString("kind", s.Kind);
        writer.WriteString("rawValue", s.RawValue.ToString(CultureInfo.InvariantCulture));
        writer.WriteString("rawUnit", s.RawUnit);
        writer.WriteString("stage", s.Stage);
        WriteNullableGuid(writer, "stepId", s.StepId);
        writer.WriteString("method", s.Method);
        WriteNullableGuid(writer, "deviceId", s.DeviceId);
        WriteNullableString(writer, "deviceNameSnapshot", s.DeviceNameSnapshot);
        WriteNullableDecimal(writer, "temperatureC", s.TemperatureC);
        writer.WriteString(
            "observedOn",
            s.ObservedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        );
        WriteNullableDateTimeOffset(writer, "observedAt", s.ObservedAt);
        writer.WriteString("observedTimeZone", s.ObservedTimeZone);
        writer.WriteString("timePrecision", s.TimePrecision);
        writer.WriteString("fermentationContext", s.FermentationContext);
        WriteNullableDecimal(writer, "instrumentOffset", s.InstrumentOffset);
        WriteNullableString(writer, "instrumentOffsetUnit", s.InstrumentOffsetUnit);
        WriteNullableDecimal(writer, "calibrationTemperatureC", s.CalibrationTemperatureC);
        WriteNullableDecimal(writer, "wortCorrectionFactor", s.WortCorrectionFactor);
        WriteNullableString(writer, "notes", s.Notes);
        writer.WriteEndObject();
    }

    private static bool TryReadSnapshot(JsonElement el, out BrewObservationSnapshot? snapshot)
    {
        snapshot = null;
        if (el.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (
            !TryReadRequiredString(el, "kind", out var kind)
            || !TryReadRequiredDecimal(el, "rawValue", out var rawValue)
            || !TryReadRequiredString(el, "rawUnit", out var rawUnit)
            || !TryReadRequiredString(el, "stage", out var stage)
            || !TryReadOptionalGuid(el, "stepId", out var stepId)
            || !TryReadRequiredString(el, "method", out var method)
            || !TryReadOptionalGuid(el, "deviceId", out var deviceId)
            || !TryReadOptionalString(el, "deviceNameSnapshot", out var deviceNameSnapshot)
            || !TryReadOptionalDecimal(el, "temperatureC", out var temperatureC)
            || !TryReadRequiredDateOnly(el, "observedOn", out var observedOn)
            || !TryReadOptionalDateTimeOffset(el, "observedAt", out var observedAt)
            || !TryReadRequiredString(el, "observedTimeZone", out var observedTimeZone)
            || !TryReadRequiredString(el, "timePrecision", out var timePrecision)
            || !TryReadRequiredString(el, "fermentationContext", out var fermentationContext)
            || !TryReadOptionalDecimal(el, "instrumentOffset", out var instrumentOffset)
            || !TryReadOptionalString(el, "instrumentOffsetUnit", out var instrumentOffsetUnit)
            || !TryReadOptionalDecimal(el, "calibrationTemperatureC", out var calTempC)
            || !TryReadOptionalDecimal(el, "wortCorrectionFactor", out var wcf)
            || !TryReadOptionalString(el, "notes", out var notes)
        )
        {
            return false;
        }

        var precisionValid =
            (string.Equals(timePrecision, "Date", StringComparison.Ordinal) && observedAt is null)
            || (
                string.Equals(timePrecision, "Instant", StringComparison.Ordinal)
                && observedAt is not null
            );
        if (!precisionValid)
        {
            return false;
        }

        if (
            !BrewMeasurementWriteValidation.TryValidateRawValueForUnit(
                kind,
                rawUnit,
                rawValue,
                out _
            )
        )
        {
            return false;
        }

        snapshot = new BrewObservationSnapshot(
            kind,
            rawValue,
            rawUnit,
            stage,
            stepId,
            method,
            deviceId,
            deviceNameSnapshot,
            temperatureC,
            observedOn,
            observedAt,
            observedTimeZone,
            timePrecision,
            fermentationContext,
            instrumentOffset,
            instrumentOffsetUnit,
            calTempC,
            wcf,
            notes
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

    private static bool TryReadRequiredDateOnly(JsonElement obj, string name, out DateOnly value)
    {
        value = default;
        if (!obj.TryGetProperty(name, out var prop) || prop.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        return DateOnly.TryParseExact(
            prop.GetString(),
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out value
        );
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
