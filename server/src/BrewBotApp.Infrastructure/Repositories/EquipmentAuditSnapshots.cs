using System.Globalization;
using System.Text.Json;
using BrewBotApp.Application.Equipment.Models.Results;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class EquipmentAuditSnapshots
{
    private const int currentSchemaVersion = 1;

    private static readonly HashSet<string> allowedKinds = new(StringComparer.Ordinal)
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

    public static JsonDocument CreateEquipmentDetailsAudit(EquipmentDetails details)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WritePropertyName("equipment");
            WriteEquipmentDetails(writer, details);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseEquipmentDetailsAudit(
        JsonDocument? document,
        out EquipmentDetails? details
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
            || !root.TryGetProperty("equipment", out var eqEl)
        )
        {
            return false;
        }

        return TryParseEquipmentDetails(eqEl, out details);
    }

    public static JsonDocument CreateSetPowersAudit(
        Guid equipmentId,
        long equipmentConcurrencyVersion,
        DateTimeOffset updatedAt,
        IReadOnlyList<EquipmentPower> powers
    )
    {
        var normalizedUpdatedAt = InventoryAuditJson.TruncateToUtcMicroseconds(updatedAt);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteString("equipmentId", equipmentId);
            writer.WriteNumber("equipmentConcurrencyVersion", equipmentConcurrencyVersion);
            writer.WriteString(
                "updatedAt",
                normalizedUpdatedAt.ToString("O", CultureInfo.InvariantCulture)
            );
            writer.WritePropertyName("powers");
            WritePowersArray(writer, powers);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseSetPowersAudit(
        JsonDocument? document,
        out SetPowersAuditSnapshot? snapshot
    )
    {
        snapshot = null;
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var root = document.RootElement;
        if (
            !InventoryAuditJson.TryReadSchemaVersion(root, currentSchemaVersion)
            || !InventoryAuditJson.TryReadRequiredGuid(root, "equipmentId", out var equipmentId)
            || !TryReadRequiredInt64(root, "equipmentConcurrencyVersion", 1L, out var version)
            || !InventoryAuditJson.TryReadRequiredDateTimeOffset(
                root,
                "updatedAt",
                out var updatedAt
            )
            || !root.TryGetProperty("powers", out var powersEl)
            || !TryParsePowersArray(powersEl, out var powers)
        )
        {
            return false;
        }

        snapshot = new SetPowersAuditSnapshot(equipmentId, version, updatedAt, powers);
        return true;
    }

    public static JsonDocument CreateArchiveAudit(
        Guid equipmentId,
        string kind,
        string name,
        DateTimeOffset archivedAt,
        long concurrencyVersion,
        string? reason,
        IReadOnlyList<EquipmentOccupancySummary> activeOccupancies
    )
    {
        var normalizedArchivedAt = InventoryAuditJson.TruncateToUtcMicroseconds(archivedAt);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteString("equipmentId", equipmentId);
            writer.WriteString("kind", kind);
            writer.WriteString("name", name);
            writer.WriteString(
                "archivedAt",
                normalizedArchivedAt.ToString("O", CultureInfo.InvariantCulture)
            );
            writer.WriteNumber("concurrencyVersion", concurrencyVersion);
            WriteNullableString(writer, "reason", reason);
            writer.WritePropertyName("activeOccupancies");
            writer.WriteStartArray();
            foreach (var occ in activeOccupancies)
            {
                writer.WriteStartObject();
                writer.WriteString("equipmentUseId", occ.EquipmentUseId);
                writer.WriteString("brewSessionId", occ.BrewSessionId);
                writer.WriteString("brewPlanId", occ.BrewPlanId);
                WriteNullableString(writer, "brewSessionName", occ.BrewSessionName);
                writer.WriteString("brewSessionStatus", occ.BrewSessionStatus);
                writer.WriteString("role", occ.Role);
                writer.WriteString(
                    "startedAt",
                    InventoryAuditJson
                        .TruncateToUtcMicroseconds(occ.StartedAt)
                        .ToString("O", CultureInfo.InvariantCulture)
                );
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseArchiveAudit(
        JsonDocument? document,
        out ArchiveEquipmentAuditSnapshot? snapshot
    )
    {
        snapshot = null;
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var root = document.RootElement;
        if (
            !InventoryAuditJson.TryReadSchemaVersion(root, currentSchemaVersion)
            || !InventoryAuditJson.TryReadRequiredGuid(root, "equipmentId", out var equipmentId)
            || !InventoryAuditJson.TryReadRequiredEnum(root, "kind", allowedKinds, out var kind)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(root, "name", out var name)
            || !InventoryAuditJson.TryReadRequiredDateTimeOffset(
                root,
                "archivedAt",
                out var archivedAt
            )
            || !TryReadRequiredInt64(root, "concurrencyVersion", 1L, out var version)
            || !root.TryGetProperty("activeOccupancies", out var occEl)
            || occEl.ValueKind != JsonValueKind.Array
        )
        {
            return false;
        }

        var occupancies = new List<EquipmentOccupancySummary>();
        foreach (var item in occEl.EnumerateArray())
        {
            if (
                item.ValueKind != JsonValueKind.Object
                || !InventoryAuditJson.TryReadRequiredGuid(item, "equipmentUseId", out var useId)
                || !InventoryAuditJson.TryReadRequiredGuid(item, "brewSessionId", out var sessionId)
                || !InventoryAuditJson.TryReadRequiredGuid(item, "brewPlanId", out var planId)
                || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                    item,
                    "brewSessionName",
                    out var sessionName
                )
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "brewSessionStatus",
                    out var sessionStatus
                )
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "role",
                    out var role
                )
                || !InventoryAuditJson.TryReadRequiredDateTimeOffset(
                    item,
                    "startedAt",
                    out var startedAt
                )
            )
            {
                return false;
            }

            occupancies.Add(
                new EquipmentOccupancySummary(
                    useId,
                    sessionId,
                    planId,
                    sessionName,
                    sessionStatus,
                    role,
                    startedAt
                )
            );
        }

        snapshot = new ArchiveEquipmentAuditSnapshot(
            equipmentId,
            kind,
            name,
            archivedAt,
            version,
            occupancies
        );
        return true;
    }

    private static void WriteEquipmentDetails(Utf8JsonWriter writer, EquipmentDetails details)
    {
        var s = details.Equipment;
        writer.WriteStartObject();
        writer.WriteString("equipmentId", s.EquipmentId);
        writer.WriteString("kind", s.Kind);
        writer.WriteString("name", s.Name);
        writer.WriteString("operationalStatus", s.OperationalStatus);
        WriteNullableString(writer, "statusNote", s.StatusNote);
        WriteNullableDecimal(writer, "capacityMl", s.CapacityMl);
        WriteNullableDecimal(writer, "workingMinMl", s.WorkingMinMl);
        WriteNullableDecimal(writer, "workingRecommendedMl", s.WorkingRecommendedMl);
        WriteNullableDecimal(writer, "workingMaxMl", s.WorkingMaxMl);
        WriteNullableDecimal(writer, "fermentationMaxMl", s.FermentationMaxMl);
        WriteNullableDecimal(writer, "boilOffMlPerHour", details.BoilOffMlPerHour);
        WriteNullableString(writer, "notes", details.Notes);
        writer.WriteString(
            "createdAt",
            InventoryAuditJson
                .TruncateToUtcMicroseconds(s.CreatedAt)
                .ToString("O", CultureInfo.InvariantCulture)
        );
        writer.WriteString(
            "updatedAt",
            InventoryAuditJson
                .TruncateToUtcMicroseconds(s.UpdatedAt)
                .ToString("O", CultureInfo.InvariantCulture)
        );
        WriteNullableDateTimeOffset(writer, "archivedAt", s.ArchivedAt);
        writer.WriteNumber("concurrencyVersion", details.ConcurrencyVersion);
        writer.WritePropertyName("powers");
        WritePowersArray(writer, details.Powers);
        writer.WritePropertyName("measurementDevice");
        if (details.MeasurementDevice is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            var d = details.MeasurementDevice;
            writer.WriteStartObject();
            writer.WriteString("measurementDeviceId", d.MeasurementDeviceId);
            writer.WriteString("kind", d.Kind);
            WriteNullableDecimal(writer, "rawOffset", d.RawOffset);
            WriteNullableString(writer, "offsetUnit", d.OffsetUnit);
            WriteNullableDecimal(writer, "calibrationTemperatureC", d.CalibrationTemperatureC);
            WriteNullableDecimal(writer, "wortCorrectionFactor", d.WortCorrectionFactor);
            WriteNullableString(writer, "notes", d.Notes);
            writer.WriteString(
                "createdAt",
                InventoryAuditJson
                    .TruncateToUtcMicroseconds(d.CreatedAt)
                    .ToString("O", CultureInfo.InvariantCulture)
            );
            writer.WriteString(
                "updatedAt",
                InventoryAuditJson
                    .TruncateToUtcMicroseconds(d.UpdatedAt)
                    .ToString("O", CultureInfo.InvariantCulture)
            );
            writer.WriteNumber("concurrencyVersion", d.ConcurrencyVersion);
            WriteNullableDateTimeOffset(writer, "archivedAt", d.ArchivedAt);
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    private static bool TryParseEquipmentDetails(JsonElement obj, out EquipmentDetails? details)
    {
        details = null;
        if (obj.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (
            !InventoryAuditJson.TryReadRequiredGuid(obj, "equipmentId", out var equipmentId)
            || !InventoryAuditJson.TryReadRequiredEnum(obj, "kind", allowedKinds, out var kind)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(obj, "name", out var name)
            || !InventoryAuditJson.TryReadRequiredEnum(
                obj,
                "operationalStatus",
                allowedOperationalStatuses,
                out var status
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                obj,
                "statusNote",
                out var statusNote
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                obj,
                "capacityMl",
                0m,
                false,
                InventoryAuditJson.MaxNumeric18Scale6,
                out var capacityMl
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                obj,
                "workingMinMl",
                0m,
                false,
                InventoryAuditJson.MaxNumeric18Scale6,
                out var workingMinMl
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                obj,
                "workingRecommendedMl",
                0m,
                false,
                InventoryAuditJson.MaxNumeric18Scale6,
                out var workingRecommendedMl
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                obj,
                "workingMaxMl",
                0m,
                false,
                InventoryAuditJson.MaxNumeric18Scale6,
                out var workingMaxMl
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                obj,
                "fermentationMaxMl",
                0m,
                false,
                InventoryAuditJson.MaxNumeric18Scale6,
                out var fermentationMaxMl
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                obj,
                "boilOffMlPerHour",
                0m,
                false,
                InventoryAuditJson.MaxNumeric18Scale6,
                out var boilOffMlPerHour
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(obj, "notes", out var notes)
            || !InventoryAuditJson.TryReadRequiredDateTimeOffset(
                obj,
                "createdAt",
                out var createdAt
            )
            || !InventoryAuditJson.TryReadRequiredDateTimeOffset(
                obj,
                "updatedAt",
                out var updatedAt
            )
            || !TryReadNullableDateTimeOffset(obj, "archivedAt", out var archivedAt)
            || !TryReadRequiredInt64(obj, "concurrencyVersion", 1L, out var concurrencyVersion)
            || !obj.TryGetProperty("powers", out var powersEl)
            || !TryParsePowersArray(powersEl, out var powers)
            || !obj.TryGetProperty("measurementDevice", out var deviceEl)
        )
        {
            return false;
        }

        EquipmentMeasurementDevice? device = null;
        if (deviceEl.ValueKind != JsonValueKind.Null)
        {
            if (
                deviceEl.ValueKind != JsonValueKind.Object
                || !InventoryAuditJson.TryReadRequiredGuid(
                    deviceEl,
                    "measurementDeviceId",
                    out var deviceId
                )
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    deviceEl,
                    "kind",
                    out var deviceKind
                )
                || !InventoryAuditJson.TryReadNullableDecimal(
                    deviceEl,
                    "rawOffset",
                    -InventoryAuditJson.MaxNumeric18Scale6,
                    false,
                    InventoryAuditJson.MaxNumeric18Scale6,
                    out var rawOffset
                )
                || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                    deviceEl,
                    "offsetUnit",
                    out var offsetUnit
                )
                || !InventoryAuditJson.TryReadNullableDecimal(
                    deviceEl,
                    "calibrationTemperatureC",
                    -273.15m,
                    false,
                    InventoryAuditJson.MaxNumeric18Scale6,
                    out var calibrationTempC
                )
                || !InventoryAuditJson.TryReadNullableDecimal(
                    deviceEl,
                    "wortCorrectionFactor",
                    0m,
                    false,
                    InventoryAuditJson.MaxNumeric18Scale6,
                    out var wcf
                )
                || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                    deviceEl,
                    "notes",
                    out var deviceNotes
                )
                || !InventoryAuditJson.TryReadRequiredDateTimeOffset(
                    deviceEl,
                    "createdAt",
                    out var devCreatedAt
                )
                || !InventoryAuditJson.TryReadRequiredDateTimeOffset(
                    deviceEl,
                    "updatedAt",
                    out var devUpdatedAt
                )
                || !TryReadRequiredInt64(deviceEl, "concurrencyVersion", 1L, out var devVersion)
                || !TryReadNullableDateTimeOffset(deviceEl, "archivedAt", out var devArchivedAt)
            )
            {
                return false;
            }

            device = new EquipmentMeasurementDevice(
                deviceId,
                deviceKind,
                rawOffset,
                offsetUnit,
                calibrationTempC,
                wcf,
                deviceNotes,
                devCreatedAt,
                devUpdatedAt,
                devVersion,
                devArchivedAt
            );
        }

        var summary = new EquipmentSummary(
            equipmentId,
            kind,
            name,
            status,
            statusNote,
            capacityMl,
            workingMinMl,
            workingRecommendedMl,
            workingMaxMl,
            fermentationMaxMl,
            createdAt,
            updatedAt,
            archivedAt
        );
        details = new EquipmentDetails(
            summary,
            boilOffMlPerHour,
            notes,
            concurrencyVersion,
            powers,
            device
        );
        return true;
    }

    private static void WritePowersArray(
        Utf8JsonWriter writer,
        IReadOnlyList<EquipmentPower> powers
    )
    {
        writer.WriteStartArray();
        foreach (var p in powers)
        {
            writer.WriteStartObject();
            writer.WriteString("powerId", p.PowerId);
            writer.WriteNumber("watts", p.Watts);
            writer.WriteString(
                "createdAt",
                InventoryAuditJson
                    .TruncateToUtcMicroseconds(p.CreatedAt)
                    .ToString("O", CultureInfo.InvariantCulture)
            );
            writer.WriteString(
                "updatedAt",
                InventoryAuditJson
                    .TruncateToUtcMicroseconds(p.UpdatedAt)
                    .ToString("O", CultureInfo.InvariantCulture)
            );
            writer.WriteNumber("concurrencyVersion", p.ConcurrencyVersion);
            WriteNullableDateTimeOffset(writer, "archivedAt", p.ArchivedAt);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static bool TryParsePowersArray(
        JsonElement el,
        out IReadOnlyList<EquipmentPower> powers
    )
    {
        powers = [];
        if (el.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var list = new List<EquipmentPower>();
        foreach (var item in el.EnumerateArray())
        {
            if (
                item.ValueKind != JsonValueKind.Object
                || !InventoryAuditJson.TryReadRequiredGuid(item, "powerId", out var powerId)
                || !TryReadRequiredInt32(item, "watts", 1, out var watts)
                || !InventoryAuditJson.TryReadRequiredDateTimeOffset(
                    item,
                    "createdAt",
                    out var createdAt
                )
                || !InventoryAuditJson.TryReadRequiredDateTimeOffset(
                    item,
                    "updatedAt",
                    out var updatedAt
                )
                || !TryReadRequiredInt64(item, "concurrencyVersion", 1L, out var version)
                || !TryReadNullableDateTimeOffset(item, "archivedAt", out var archivedAt)
            )
            {
                return false;
            }

            list.Add(new EquipmentPower(powerId, watts, createdAt, updatedAt, version, archivedAt));
        }

        powers = list;
        return true;
    }

    private static void WriteNullableString(Utf8JsonWriter writer, string property, string? value)
    {
        if (value is null)
        {
            writer.WriteNull(property);
        }
        else
        {
            writer.WriteString(property, value);
        }
    }

    private static void WriteNullableDecimal(Utf8JsonWriter writer, string property, decimal? value)
    {
        if (!value.HasValue)
        {
            writer.WriteNull(property);
        }
        else
        {
            writer.WriteNumber(property, value.Value);
        }
    }

    private static void WriteNullableDateTimeOffset(
        Utf8JsonWriter writer,
        string property,
        DateTimeOffset? value
    )
    {
        if (!value.HasValue)
        {
            writer.WriteNull(property);
        }
        else
        {
            writer.WriteString(
                property,
                InventoryAuditJson
                    .TruncateToUtcMicroseconds(value.Value)
                    .ToString("O", CultureInfo.InvariantCulture)
            );
        }
    }

    private static bool TryReadRequiredInt32(
        JsonElement obj,
        string property,
        int minInclusive,
        out int value
    )
    {
        value = 0;
        return obj.TryGetProperty(property, out var el)
            && el.ValueKind == JsonValueKind.Number
            && el.TryGetInt32(out value)
            && value >= minInclusive;
    }

    private static bool TryReadRequiredInt64(
        JsonElement obj,
        string property,
        long minInclusive,
        out long value
    )
    {
        value = 0;
        return obj.TryGetProperty(property, out var el)
            && el.ValueKind == JsonValueKind.Number
            && el.TryGetInt64(out value)
            && value >= minInclusive;
    }

    private static bool TryReadNullableDateTimeOffset(
        JsonElement obj,
        string property,
        out DateTimeOffset? value
    )
    {
        value = null;
        if (!obj.TryGetProperty(property, out var el))
        {
            return false;
        }

        if (el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (el.ValueKind != JsonValueKind.String || !el.TryGetDateTimeOffset(out var parsed))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    internal sealed record SetPowersAuditSnapshot(
        Guid EquipmentId,
        long EquipmentConcurrencyVersion,
        DateTimeOffset UpdatedAt,
        IReadOnlyList<EquipmentPower> Powers
    );

    internal sealed record ArchiveEquipmentAuditSnapshot(
        Guid EquipmentId,
        string Kind,
        string Name,
        DateTimeOffset ArchivedAt,
        long ConcurrencyVersion,
        IReadOnlyList<EquipmentOccupancySummary> ActiveOccupancies
    );
}
