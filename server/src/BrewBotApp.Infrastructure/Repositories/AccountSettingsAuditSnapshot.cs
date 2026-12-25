using System.Globalization;
using System.Text.Json;
using BrewBotApp.Application.Account.Models.Results;

namespace BrewBotApp.Infrastructure.Repositories;

internal sealed record AccountSettingsAuditSnapshot(
    AccountSettingsDetails Settings,
    bool WasCreated
)
{
    private const int currentSchemaVersion = 1;

    public static JsonDocument CreateAuditDetails(AccountSettingsDetails settings, bool wasCreated)
    {
        var createdAt = InventoryAuditJson.TruncateToUtcMicroseconds(settings.CreatedAt);
        var updatedAt = InventoryAuditJson.TruncateToUtcMicroseconds(settings.UpdatedAt);

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteBoolean("wasCreated", wasCreated);
            writer.WriteStartObject("settings");
            writer.WriteString("id", settings.Id);
            writer.WriteString("timeZone", settings.TimeZone);
            writer.WriteString("language", settings.Language);
            writer.WriteString("unitSystem", settings.UnitSystem);
            writer.WriteString("densityUnit", settings.DensityUnit);
            WriteNullableString(writer, "densityMethod", settings.DensityMethod);
            WriteNullableGuid(writer, "defaultDensityDeviceId", settings.DefaultDensityDeviceId);

            if (settings.DefaultDensityDevice is null)
            {
                writer.WriteNull("defaultDensityDevice");
            }
            else
            {
                var device = settings.DefaultDensityDevice;
                writer.WriteStartObject("defaultDensityDevice");
                writer.WriteString("deviceId", device.DeviceId);
                writer.WriteString("equipmentId", device.EquipmentId);
                writer.WriteString("equipmentName", device.EquipmentName);
                writer.WriteString("deviceKind", device.DeviceKind);
                writer.WriteBoolean("isArchived", device.IsArchived);
                writer.WriteEndObject();
            }

            writer.WriteBoolean("remindersEnabled", settings.RemindersEnabled);
            writer.WriteNumber("repeatSeconds", settings.RepeatSeconds);
            writer.WriteString("createdAt", createdAt.ToString("O", CultureInfo.InvariantCulture));
            writer.WriteString("updatedAt", updatedAt.ToString("O", CultureInfo.InvariantCulture));
            writer.WriteNumber("concurrencyVersion", settings.ConcurrencyVersion);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParse(JsonDocument? details, out AccountSettingsAuditSnapshot? snapshot)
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
            !root.TryGetProperty("wasCreated", out var wasCreatedElement)
            || (
                wasCreatedElement.ValueKind != JsonValueKind.True
                && wasCreatedElement.ValueKind != JsonValueKind.False
            )
            || !root.TryGetProperty("settings", out var settingsElement)
            || settingsElement.ValueKind != JsonValueKind.Object
        )
        {
            return false;
        }

        if (
            !InventoryAuditJson.TryReadRequiredGuid(settingsElement, "id", out var settingsId)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                settingsElement,
                "timeZone",
                out var timeZone
            )
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                settingsElement,
                "language",
                out var language
            )
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                settingsElement,
                "unitSystem",
                out var unitSystem
            )
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                settingsElement,
                "densityUnit",
                out var densityUnit
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                settingsElement,
                "densityMethod",
                out var densityMethod
            )
            || !InventoryAuditJson.TryReadNullableGuid(
                settingsElement,
                "defaultDensityDeviceId",
                out var defaultDensityDeviceId
            )
            || !TryReadOptionalDevice(settingsElement, out var defaultDensityDevice)
            || !settingsElement.TryGetProperty("remindersEnabled", out var remindersElement)
            || (
                remindersElement.ValueKind != JsonValueKind.True
                && remindersElement.ValueKind != JsonValueKind.False
            )
            || !settingsElement.TryGetProperty("repeatSeconds", out var repeatSecondsElement)
            || repeatSecondsElement.ValueKind != JsonValueKind.Number
            || !repeatSecondsElement.TryGetInt32(out var repeatSeconds)
            || repeatSeconds < 1
            || repeatSeconds > 86400
            || !InventoryAuditJson.TryReadRequiredDateTimeOffset(
                settingsElement,
                "createdAt",
                out var createdAt
            )
            || !InventoryAuditJson.TryReadRequiredDateTimeOffset(
                settingsElement,
                "updatedAt",
                out var updatedAt
            )
            || !settingsElement.TryGetProperty("concurrencyVersion", out var versionElement)
            || versionElement.ValueKind != JsonValueKind.Number
            || !versionElement.TryGetInt64(out var concurrencyVersion)
            || concurrencyVersion < 1L
        )
        {
            return false;
        }

        var detailsModel = new AccountSettingsDetails(
            settingsId,
            timeZone,
            language,
            unitSystem,
            densityUnit,
            densityMethod,
            defaultDensityDeviceId,
            defaultDensityDevice,
            remindersElement.GetBoolean(),
            repeatSeconds,
            createdAt,
            updatedAt,
            concurrencyVersion
        );
        snapshot = new AccountSettingsAuditSnapshot(detailsModel, wasCreatedElement.GetBoolean());
        return true;
    }

    private static bool TryReadOptionalDevice(
        JsonElement settingsElement,
        out AccountDensityDeviceSummary? device
    )
    {
        device = null;
        if (!settingsElement.TryGetProperty("defaultDensityDevice", out var deviceElement))
        {
            return false;
        }

        if (deviceElement.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (deviceElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (
            !InventoryAuditJson.TryReadRequiredGuid(deviceElement, "deviceId", out var deviceId)
            || !InventoryAuditJson.TryReadRequiredGuid(
                deviceElement,
                "equipmentId",
                out var equipmentId
            )
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                deviceElement,
                "equipmentName",
                out var equipmentName
            )
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                deviceElement,
                "deviceKind",
                out var deviceKind
            )
            || !deviceElement.TryGetProperty("isArchived", out var archivedElement)
            || (
                archivedElement.ValueKind != JsonValueKind.True
                && archivedElement.ValueKind != JsonValueKind.False
            )
        )
        {
            return false;
        }

        device = new AccountDensityDeviceSummary(
            deviceId,
            equipmentId,
            equipmentName,
            deviceKind,
            archivedElement.GetBoolean()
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

        writer.WriteString(name, value.Value);
    }
}
