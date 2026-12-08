using System.Globalization;
using System.Text.Json;
using BrewBotApp.Application.Equipment.Models.Results;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class MeasurementDeviceAuditSnapshots
{
    private const int currentSchemaVersion = 1;

    private static readonly HashSet<string> allowedDeviceKinds = new(StringComparer.Ordinal)
    {
        "Hydrometer",
        "Refractometer",
        "PhMeter",
        "Thermometer",
        "Other",
    };

    private static readonly HashSet<string> allowedEquipmentKinds = new(StringComparer.Ordinal)
    {
        "Kettle",
        "Fermenter",
        "Mill",
        "Chiller",
        "TemperatureController",
        "MeasuringDevice",
        "Other",
    };

    private static readonly HashSet<string> allowedOperationalStatuses = new(StringComparer.Ordinal)
    {
        "Unknown",
        "Serviceable",
        "Faulty",
        "Maintenance",
    };

    public static JsonDocument CreateDeviceDetailsAudit(MeasurementDeviceDetails details)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WritePropertyName("device");
            WriteDeviceDetails(writer, details);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseDeviceDetailsAudit(
        JsonDocument? document,
        out MeasurementDeviceDetails? details
    )
    {
        details = null;
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var root = document.RootElement;
        if (
            !InventoryAuditJson.TryReadSchemaVersion(root, currentSchemaVersion)
            || !root.TryGetProperty("device", out var el)
            || el.ValueKind != JsonValueKind.Object
        )
        {
            return false;
        }

        if (
            !InventoryAuditJson.TryReadRequiredGuid(el, "measurementDeviceId", out var deviceId)
            || !InventoryAuditJson.TryReadRequiredGuid(el, "equipmentId", out var equipmentId)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                el,
                "equipmentName",
                out var equipmentName
            )
            || !InventoryAuditJson.TryReadRequiredEnum(
                el,
                "equipmentKind",
                allowedEquipmentKinds,
                out var equipmentKind
            )
            || !InventoryAuditJson.TryReadRequiredEnum(
                el,
                "equipmentOperationalStatus",
                allowedOperationalStatuses,
                out var equipmentStatus
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                el,
                "equipmentStatusNote",
                out var equipmentStatusNote
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                el,
                "equipmentNotes",
                out var equipmentNotes
            )
            || !InventoryAuditJson.TryReadRequiredDateTimeOffset(
                el,
                "equipmentCreatedAt",
                out var equipmentCreatedAt
            )
            || !InventoryAuditJson.TryReadRequiredDateTimeOffset(
                el,
                "equipmentUpdatedAt",
                out var equipmentUpdatedAt
            )
            || !TryReadRequiredInt64(el, "equipmentConcurrencyVersion", 1L, out var eqVersion)
            || !TryReadNullableDateTimeOffset(
                el,
                "equipmentArchivedAt",
                out var equipmentArchivedAt
            )
            || !InventoryAuditJson.TryReadRequiredEnum(el, "kind", allowedDeviceKinds, out var kind)
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "rawOffset",
                -InventoryAuditJson.MaxNumeric18Scale6,
                false,
                InventoryAuditJson.MaxNumeric18Scale6,
                out var rawOffset
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                el,
                "offsetUnit",
                out var offsetUnit
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "calibrationTemperatureC",
                -273.15m,
                false,
                InventoryAuditJson.MaxNumeric18Scale6,
                out var calibrationTemperatureC
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "wortCorrectionFactor",
                0m,
                false,
                InventoryAuditJson.MaxNumeric18Scale6,
                out var wortCorrectionFactor
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(el, "notes", out var notes)
            || !InventoryAuditJson.TryReadRequiredDateTimeOffset(el, "createdAt", out var createdAt)
            || !InventoryAuditJson.TryReadRequiredDateTimeOffset(el, "updatedAt", out var updatedAt)
            || !TryReadRequiredInt64(el, "concurrencyVersion", 1L, out var version)
            || !TryReadNullableDateTimeOffset(el, "archivedAt", out var archivedAt)
        )
        {
            return false;
        }

        details = new MeasurementDeviceDetails(
            deviceId,
            equipmentId,
            equipmentName,
            equipmentKind,
            equipmentStatus,
            equipmentStatusNote,
            equipmentNotes,
            equipmentCreatedAt,
            equipmentUpdatedAt,
            eqVersion,
            equipmentArchivedAt,
            kind,
            rawOffset,
            offsetUnit,
            calibrationTemperatureC,
            wortCorrectionFactor,
            notes,
            createdAt,
            updatedAt,
            version,
            archivedAt
        );
        return true;
    }

    private static void WriteDeviceDetails(Utf8JsonWriter writer, MeasurementDeviceDetails details)
    {
        writer.WriteStartObject();
        writer.WriteString("measurementDeviceId", details.MeasurementDeviceId);
        writer.WriteString("equipmentId", details.EquipmentId);
        writer.WriteString("equipmentName", details.EquipmentName);
        writer.WriteString("equipmentKind", details.EquipmentKind);
        writer.WriteString("equipmentOperationalStatus", details.EquipmentOperationalStatus);
        WriteNullableString(writer, "equipmentStatusNote", details.EquipmentStatusNote);
        WriteNullableString(writer, "equipmentNotes", details.EquipmentNotes);
        WriteDateTimeOffset(writer, "equipmentCreatedAt", details.EquipmentCreatedAt);
        WriteDateTimeOffset(writer, "equipmentUpdatedAt", details.EquipmentUpdatedAt);
        writer.WriteNumber("equipmentConcurrencyVersion", details.EquipmentConcurrencyVersion);
        WriteNullableDateTimeOffset(writer, "equipmentArchivedAt", details.EquipmentArchivedAt);
        writer.WriteString("kind", details.Kind);
        WriteNullableDecimal(writer, "rawOffset", details.RawOffset);
        WriteNullableString(writer, "offsetUnit", details.OffsetUnit);
        WriteNullableDecimal(writer, "calibrationTemperatureC", details.CalibrationTemperatureC);
        WriteNullableDecimal(writer, "wortCorrectionFactor", details.WortCorrectionFactor);
        WriteNullableString(writer, "notes", details.Notes);
        WriteDateTimeOffset(writer, "createdAt", details.CreatedAt);
        WriteDateTimeOffset(writer, "updatedAt", details.UpdatedAt);
        writer.WriteNumber("concurrencyVersion", details.ConcurrencyVersion);
        WriteNullableDateTimeOffset(writer, "archivedAt", details.ArchivedAt);
        writer.WriteEndObject();
    }

    private static void WriteNullableString(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is null)
        {
            writer.WriteNull(name);
        }
        else
        {
            writer.WriteString(name, value);
        }
    }

    private static void WriteNullableDecimal(Utf8JsonWriter writer, string name, decimal? value)
    {
        if (!value.HasValue)
        {
            writer.WriteNull(name);
        }
        else
        {
            writer.WriteNumber(name, value.Value);
        }
    }

    private static void WriteDateTimeOffset(
        Utf8JsonWriter writer,
        string name,
        DateTimeOffset value
    )
    {
        var truncated = InventoryAuditJson.TruncateToUtcMicroseconds(value);
        writer.WriteString(name, truncated.ToString("O", CultureInfo.InvariantCulture));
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
        }
        else
        {
            WriteDateTimeOffset(writer, name, value.Value);
        }
    }

    private static bool TryReadRequiredInt64(
        JsonElement root,
        string propertyName,
        long minValue,
        out long value
    )
    {
        value = default;
        if (
            !root.TryGetProperty(propertyName, out var el)
            || el.ValueKind != JsonValueKind.Number
            || !el.TryGetInt64(out var parsed)
            || parsed < minValue
        )
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private static bool TryReadNullableDateTimeOffset(
        JsonElement root,
        string propertyName,
        out DateTimeOffset? value
    )
    {
        value = null;
        if (!root.TryGetProperty(propertyName, out var el))
        {
            return false;
        }

        if (el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (!InventoryAuditJson.TryReadRequiredDateTimeOffset(root, propertyName, out var parsed))
        {
            return false;
        }

        value = parsed;
        return true;
    }
}
