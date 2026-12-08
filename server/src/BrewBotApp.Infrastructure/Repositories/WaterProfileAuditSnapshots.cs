using System.Globalization;
using System.Text.Json;
using BrewBotApp.Application.WaterChemistry;
using BrewBotApp.Application.WaterChemistry.Models.Results;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class WaterProfileAuditSnapshots
{
    private const int currentSchemaVersion = 1;
    private const decimal maxIonPpm = 50000m;
    private const decimal maxPh = 14m;

    public static JsonDocument CreateWaterProfileDetailsAudit(WaterProfileDetails details)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WritePropertyName("waterProfile");
            WriteWaterProfileDetails(writer, details);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseWaterProfileDetailsAudit(
        JsonDocument? document,
        out WaterProfileDetails? details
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
            || !root.TryGetProperty("waterProfile", out var el)
            || el.ValueKind != JsonValueKind.Object
        )
        {
            return false;
        }

        if (
            !InventoryAuditJson.TryReadRequiredGuid(el, "waterProfileId", out var waterProfileId)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(el, "name", out var name)
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "caPpm",
                0m,
                false,
                maxIonPpm,
                out var caPpm
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "mgPpm",
                0m,
                false,
                maxIonPpm,
                out var mgPpm
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "naPpm",
                0m,
                false,
                maxIonPpm,
                out var naPpm
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "clPpm",
                0m,
                false,
                maxIonPpm,
                out var clPpm
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "so4Ppm",
                0m,
                false,
                maxIonPpm,
                out var so4Ppm
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "hco3Ppm",
                0m,
                false,
                maxIonPpm,
                out var hco3Ppm
            )
            || !InventoryAuditJson.TryReadNullableDecimal(el, "ph", 0m, false, maxPh, out var ph)
            || !InventoryAuditJson.TryReadNullableGuid(
                el,
                "sourceDocumentVersionId",
                out var sourceDocumentVersionId
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(el, "notes", out var notes)
            || !InventoryAuditJson.TryReadRequiredDateTimeOffset(el, "createdAt", out var createdAt)
            || !InventoryAuditJson.TryReadRequiredDateTimeOffset(el, "updatedAt", out var updatedAt)
            || !TryReadRequiredInt64(el, "concurrencyVersion", 1L, out var concurrencyVersion)
            || !TryReadNullableDateTimeOffset(el, "archivedAt", out var archivedAt)
        )
        {
            return false;
        }

        var (chemistryStatus, knownIons, unknownIons, isPhKnown) =
            WaterProfileChemistryEvaluator.Evaluate(
                caPpm,
                mgPpm,
                naPpm,
                clPpm,
                so4Ppm,
                hco3Ppm,
                ph
            );

        details = new WaterProfileDetails(
            waterProfileId,
            name,
            caPpm,
            mgPpm,
            naPpm,
            clPpm,
            so4Ppm,
            hco3Ppm,
            ph,
            chemistryStatus,
            knownIons,
            unknownIons,
            isPhKnown,
            sourceDocumentVersionId,
            notes,
            createdAt,
            updatedAt,
            concurrencyVersion,
            archivedAt
        );
        return true;
    }

    public static JsonDocument CreateArchiveAudit(
        Guid waterProfileId,
        string name,
        DateTimeOffset archivedAt,
        long concurrencyVersion,
        string? reason
    )
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteString("waterProfileId", waterProfileId.ToString("D"));
            writer.WriteString("name", name);
            WriteDateTimeOffset(writer, "archivedAt", archivedAt);
            writer.WriteNumber("concurrencyVersion", concurrencyVersion);
            WriteNullableString(writer, "reason", reason);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseArchiveAudit(
        JsonDocument? document,
        out ArchiveWaterProfileAuditSnapshot? snapshot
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
            || !InventoryAuditJson.TryReadRequiredGuid(
                root,
                "waterProfileId",
                out var waterProfileId
            )
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(root, "name", out var name)
            || !InventoryAuditJson.TryReadRequiredDateTimeOffset(
                root,
                "archivedAt",
                out var archivedAt
            )
            || !TryReadRequiredInt64(root, "concurrencyVersion", 1L, out var concurrencyVersion)
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                root,
                "reason",
                out var reason
            )
        )
        {
            return false;
        }

        snapshot = new ArchiveWaterProfileAuditSnapshot(
            waterProfileId,
            name,
            archivedAt,
            concurrencyVersion,
            reason
        );
        return true;
    }

    private static void WriteWaterProfileDetails(Utf8JsonWriter writer, WaterProfileDetails d)
    {
        writer.WriteStartObject();
        writer.WriteString("waterProfileId", d.WaterProfileId.ToString("D"));
        writer.WriteString("name", d.Name);
        WriteNullableDecimal(writer, "caPpm", d.CaPpm);
        WriteNullableDecimal(writer, "mgPpm", d.MgPpm);
        WriteNullableDecimal(writer, "naPpm", d.NaPpm);
        WriteNullableDecimal(writer, "clPpm", d.ClPpm);
        WriteNullableDecimal(writer, "so4Ppm", d.So4Ppm);
        WriteNullableDecimal(writer, "hco3Ppm", d.Hco3Ppm);
        WriteNullableDecimal(writer, "ph", d.Ph);
        WriteNullableGuid(writer, "sourceDocumentVersionId", d.SourceDocumentVersionId);
        WriteNullableString(writer, "notes", d.Notes);
        WriteDateTimeOffset(writer, "createdAt", d.CreatedAt);
        WriteDateTimeOffset(writer, "updatedAt", d.UpdatedAt);
        writer.WriteNumber("concurrencyVersion", d.ConcurrencyVersion);
        WriteNullableDateTimeOffset(writer, "archivedAt", d.ArchivedAt);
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

    private static void WriteNullableGuid(Utf8JsonWriter writer, string name, Guid? value)
    {
        if (!value.HasValue)
        {
            writer.WriteNull(name);
        }
        else
        {
            writer.WriteString(name, value.Value.ToString("D"));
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

    internal sealed record ArchiveWaterProfileAuditSnapshot(
        Guid WaterProfileId,
        string Name,
        DateTimeOffset ArchivedAt,
        long ConcurrencyVersion,
        string? Reason
    );
}
