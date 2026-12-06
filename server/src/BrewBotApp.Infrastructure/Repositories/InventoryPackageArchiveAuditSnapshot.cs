using System.Text.Json;
using System.Text.Json.Serialization;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class InventoryPackageArchiveAuditSnapshot
{
    private const int auditPayloadSchemaVersion = 1;

    public static JsonDocument Serialize(DateTimeOffset archivedAt, string? reason)
    {
        var payload = new ArchiveAuditPayload(auditPayloadSchemaVersion, archivedAt, reason);
        return JsonSerializer.SerializeToDocument(payload);
    }

    public static bool TryParse(
        JsonDocument? document,
        string? expectedReason,
        out DateTimeOffset archivedAt
    )
    {
        archivedAt = default;
        if (document is null)
        {
            return false;
        }

        var root = document.RootElement;
        if (
            !InventoryAuditJson.TryReadSchemaVersion(root, auditPayloadSchemaVersion)
            || !InventoryAuditJson.TryReadRequiredDateTimeOffset(root, "archivedAt", out archivedAt)
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                root,
                "reason",
                out var reason
            )
            || !string.Equals(reason, expectedReason, StringComparison.Ordinal)
        )
        {
            return false;
        }

        return true;
    }

    private sealed record ArchiveAuditPayload(
        [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
        [property: JsonPropertyName("archivedAt")] DateTimeOffset ArchivedAt,
        [property: JsonPropertyName("reason")] string? Reason
    );
}
