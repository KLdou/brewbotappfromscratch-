using System.Globalization;
using System.Text.Json;

namespace BrewBotApp.Infrastructure.Repositories;

internal sealed record AccountProfileAuditSnapshot(
    Guid UserId,
    string? DisplayName,
    long ProfileConcurrencyVersion,
    DateTimeOffset UpdatedAt
)
{
    private const int currentSchemaVersion = 1;

    public static JsonDocument CreateAuditDetails(
        Guid userId,
        string? displayName,
        long profileConcurrencyVersion,
        DateTimeOffset updatedAt
    )
    {
        var normalizedUpdatedAt = InventoryAuditJson.TruncateToUtcMicroseconds(updatedAt);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteString("userId", userId);
            if (displayName is null)
            {
                writer.WriteNull("displayName");
            }
            else
            {
                writer.WriteString("displayName", displayName);
            }

            writer.WriteNumber("profileConcurrencyVersion", profileConcurrencyVersion);
            writer.WriteString(
                "updatedAt",
                normalizedUpdatedAt.ToString("O", CultureInfo.InvariantCulture)
            );
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParse(JsonDocument? details, out AccountProfileAuditSnapshot? snapshot)
    {
        snapshot = null;
        if (details is null || details.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var root = details.RootElement;
        if (!InventoryAuditJson.TryReadSchemaVersion(root, currentSchemaVersion))
        {
            return false;
        }

        if (
            !InventoryAuditJson.TryReadRequiredGuid(root, "userId", out var userId)
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                root,
                "displayName",
                out var displayName
            )
            || !root.TryGetProperty("profileConcurrencyVersion", out var versionElement)
            || versionElement.ValueKind != JsonValueKind.Number
            || !versionElement.TryGetInt64(out var profileConcurrencyVersion)
            || profileConcurrencyVersion < 1L
            || !InventoryAuditJson.TryReadRequiredDateTimeOffset(
                root,
                "updatedAt",
                out var updatedAt
            )
        )
        {
            return false;
        }

        snapshot = new AccountProfileAuditSnapshot(
            userId,
            displayName,
            profileConcurrencyVersion,
            updatedAt
        );
        return true;
    }
}
