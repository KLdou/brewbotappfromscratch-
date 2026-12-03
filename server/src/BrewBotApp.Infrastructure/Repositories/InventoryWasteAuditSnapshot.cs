using System.Text.Json;
using System.Text.Json.Serialization;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class InventoryWasteAuditSnapshot
{
    private const int auditPayloadSchemaVersion = 1;

    public static JsonDocument Serialize(
        decimal previousAmount,
        decimal remainingAmount,
        IReadOnlyList<InventoryBalanceShortfall> shortfalls
    )
    {
        var payload = new WasteAuditPayload(
            auditPayloadSchemaVersion,
            previousAmount,
            remainingAmount,
            InventoryShortfallAuditJson.ToPayloads(shortfalls)
        );

        return JsonSerializer.SerializeToDocument(payload);
    }

    public static bool TryParse(
        JsonDocument? document,
        out decimal previousAmount,
        out decimal remainingAmount,
        out IReadOnlyList<InventoryBalanceShortfall> shortfalls
    )
    {
        previousAmount = 0m;
        remainingAmount = 0m;
        shortfalls = [];

        if (document is null)
        {
            return false;
        }

        var root = document.RootElement;
        if (
            !InventoryShortfallAuditJson.TryReadSchemaVersion(root, auditPayloadSchemaVersion)
            || !root.TryGetProperty("previousAmount", out var previousElement)
            || previousElement.ValueKind != JsonValueKind.Number
            || !previousElement.TryGetDecimal(out previousAmount)
            || !root.TryGetProperty("remainingAmount", out var remainingElement)
            || remainingElement.ValueKind != JsonValueKind.Number
            || !remainingElement.TryGetDecimal(out remainingAmount)
            || !root.TryGetProperty("shortfalls", out var shortfallsElement)
            || !InventoryShortfallAuditJson.TryParseArray(shortfallsElement, out shortfalls)
        )
        {
            return false;
        }

        return true;
    }

    private sealed record WasteAuditPayload(
        [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
        [property: JsonPropertyName("previousAmount")] decimal PreviousAmount,
        [property: JsonPropertyName("remainingAmount")] decimal RemainingAmount,
        [property: JsonPropertyName("shortfalls")]
            IReadOnlyList<InventoryShortfallAuditJson.AuditShortfallPayload> Shortfalls
    );
}
