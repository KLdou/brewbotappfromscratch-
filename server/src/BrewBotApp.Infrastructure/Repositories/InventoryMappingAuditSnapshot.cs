using System.Text.Json;
using System.Text.Json.Serialization;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class InventoryMappingAuditSnapshot
{
    private const int auditPayloadSchemaVersion = 1;

    public static JsonDocument Serialize(
        Guid mappingEventId,
        Guid? previousCanonicalIngredientId,
        string? previousCanonicalName,
        Guid newCanonicalIngredientId,
        string newCanonicalName,
        string? previousIngredientKind,
        string resolvedIngredientKind,
        int updatedUsageCount,
        IReadOnlyList<AffectedInventoryReservation> affectedReservations
    )
    {
        var payload = new MappingAuditPayload(
            auditPayloadSchemaVersion,
            mappingEventId,
            previousCanonicalIngredientId,
            previousCanonicalName,
            newCanonicalIngredientId,
            newCanonicalName,
            previousIngredientKind,
            resolvedIngredientKind,
            updatedUsageCount,
            affectedReservations
                .Select(r => new AffectedReservationAuditPayload(
                    r.ReservationId,
                    r.BrewPlanId,
                    r.PlanIngredientId,
                    r.CanonicalIngredientId,
                    r.RequiredAmount,
                    r.FulfilledAmount,
                    r.ReservedAmount,
                    r.Unit
                ))
                .ToArray()
        );

        return JsonSerializer.SerializeToDocument(payload);
    }

    public static bool TryParse(
        JsonDocument? document,
        Guid expectedMappingEventId,
        Guid? expectedOldCanonicalId,
        Guid expectedNewCanonicalId,
        out ParsedMappingAudit? parsed
    )
    {
        parsed = null;
        if (document is null)
        {
            return false;
        }

        var root = document.RootElement;
        if (
            !InventoryAuditJson.TryReadSchemaVersion(root, auditPayloadSchemaVersion)
            || !InventoryAuditJson.TryReadRequiredGuid(
                root,
                "mappingEventId",
                out var mappingEventId
            )
            || mappingEventId != expectedMappingEventId
            || !InventoryAuditJson.TryReadNullableGuid(
                root,
                "previousCanonicalIngredientId",
                out var previousCanonicalId
            )
            || previousCanonicalId != expectedOldCanonicalId
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                root,
                "previousCanonicalName",
                out var previousCanonicalName
            )
            || (
                previousCanonicalId is null
                    ? previousCanonicalName is not null
                    : previousCanonicalName is null
            )
            || !InventoryAuditJson.TryReadRequiredGuid(
                root,
                "newCanonicalIngredientId",
                out var newCanonicalId
            )
            || newCanonicalId != expectedNewCanonicalId
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                root,
                "newCanonicalName",
                out var newCanonicalName
            )
            || !InventoryAuditJson.TryReadNullableEnum(
                root,
                "previousIngredientKind",
                InventoryAuditJson.AllowedIngredientKinds,
                out var previousIngredientKind
            )
            || !InventoryAuditJson.TryReadRequiredEnum(
                root,
                "resolvedIngredientKind",
                InventoryAuditJson.AllowedIngredientKinds,
                out var resolvedIngredientKind
            )
            || !root.TryGetProperty("updatedUsageCount", out var usageCountEl)
            || usageCountEl.ValueKind != JsonValueKind.Number
            || !usageCountEl.TryGetInt32(out var updatedUsageCount)
            || updatedUsageCount < 0
            || !root.TryGetProperty("affectedReservations", out var reservationsEl)
            || !TryParseReservations(reservationsEl, out var affectedReservations)
        )
        {
            return false;
        }

        parsed = new ParsedMappingAudit(
            mappingEventId,
            previousCanonicalId,
            previousCanonicalName,
            newCanonicalId,
            newCanonicalName,
            previousIngredientKind,
            resolvedIngredientKind,
            updatedUsageCount,
            affectedReservations
        );
        return true;
    }

    private static bool TryParseReservations(
        JsonElement arrayEl,
        out IReadOnlyList<AffectedInventoryReservation> reservations
    )
    {
        reservations = [];
        if (arrayEl.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var list = new List<AffectedInventoryReservation>(arrayEl.GetArrayLength());
        var seenIds = new HashSet<Guid>();

        foreach (var item in arrayEl.EnumerateArray())
        {
            if (
                item.ValueKind != JsonValueKind.Object
                || !InventoryAuditJson.TryReadRequiredGuid(
                    item,
                    "reservationId",
                    out var reservationId
                )
                || !seenIds.Add(reservationId)
                || !InventoryAuditJson.TryReadRequiredGuid(item, "brewPlanId", out var brewPlanId)
                || !InventoryAuditJson.TryReadRequiredGuid(
                    item,
                    "planIngredientId",
                    out var planIngredientId
                )
                || !InventoryAuditJson.TryReadNullableGuid(
                    item,
                    "canonicalIngredientId",
                    out var canonicalId
                )
                || !InventoryAuditJson.TryReadRequiredEnum(
                    item,
                    "unit",
                    InventoryAuditJson.AllowedUnits,
                    out var unit
                )
                || !InventoryAuditJson.TryReadRequiredDecimal(
                    item,
                    "requiredAmount",
                    0m,
                    strictMin: true,
                    InventoryAuditJson.MaxNumeric18Scale6,
                    out var requiredAmount
                )
                || !InventoryAuditJson.TryReadRequiredDecimal(
                    item,
                    "fulfilledAmount",
                    0m,
                    strictMin: false,
                    InventoryAuditJson.MaxNumeric18Scale6,
                    out var fulfilledAmount
                )
                || !InventoryAuditJson.TryReadRequiredDecimal(
                    item,
                    "reservedAmount",
                    0m,
                    strictMin: false,
                    InventoryAuditJson.MaxNumeric18Scale6,
                    out var reservedAmount
                )
                || (
                    string.Equals(unit, "each", StringComparison.Ordinal)
                    && (
                        decimal.Truncate(requiredAmount) != requiredAmount
                        || decimal.Truncate(fulfilledAmount) != fulfilledAmount
                        || decimal.Truncate(reservedAmount) != reservedAmount
                    )
                )
            )
            {
                return false;
            }

            try
            {
                if (checked(fulfilledAmount + reservedAmount) > requiredAmount)
                {
                    return false;
                }
            }
            catch (OverflowException)
            {
                return false;
            }

            list.Add(
                new AffectedInventoryReservation(
                    reservationId,
                    brewPlanId,
                    planIngredientId,
                    canonicalId,
                    requiredAmount,
                    fulfilledAmount,
                    reservedAmount,
                    unit
                )
            );
        }

        reservations = list;
        return true;
    }

    internal sealed record ParsedMappingAudit(
        Guid MappingEventId,
        Guid? PreviousCanonicalIngredientId,
        string? PreviousCanonicalName,
        Guid NewCanonicalIngredientId,
        string NewCanonicalName,
        string? PreviousIngredientKind,
        string ResolvedIngredientKind,
        int UpdatedUsageCount,
        IReadOnlyList<AffectedInventoryReservation> AffectedReservations
    );

    private sealed record MappingAuditPayload(
        [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
        [property: JsonPropertyName("mappingEventId")] Guid MappingEventId,
        [property: JsonPropertyName("previousCanonicalIngredientId")]
            Guid? PreviousCanonicalIngredientId,
        [property: JsonPropertyName("previousCanonicalName")] string? PreviousCanonicalName,
        [property: JsonPropertyName("newCanonicalIngredientId")] Guid NewCanonicalIngredientId,
        [property: JsonPropertyName("newCanonicalName")] string NewCanonicalName,
        [property: JsonPropertyName("previousIngredientKind")] string? PreviousIngredientKind,
        [property: JsonPropertyName("resolvedIngredientKind")] string ResolvedIngredientKind,
        [property: JsonPropertyName("updatedUsageCount")] int UpdatedUsageCount,
        [property: JsonPropertyName("affectedReservations")]
            IReadOnlyList<AffectedReservationAuditPayload> AffectedReservations
    );

    private sealed record AffectedReservationAuditPayload(
        [property: JsonPropertyName("reservationId")] Guid ReservationId,
        [property: JsonPropertyName("brewPlanId")] Guid BrewPlanId,
        [property: JsonPropertyName("planIngredientId")] Guid PlanIngredientId,
        [property: JsonPropertyName("canonicalIngredientId")] Guid? CanonicalIngredientId,
        [property: JsonPropertyName("requiredAmount")] decimal RequiredAmount,
        [property: JsonPropertyName("fulfilledAmount")] decimal FulfilledAmount,
        [property: JsonPropertyName("reservedAmount")] decimal ReservedAmount,
        [property: JsonPropertyName("unit")] string Unit
    );
}
