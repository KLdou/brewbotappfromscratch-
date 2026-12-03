using System.Text.Json;
using System.Text.Json.Serialization;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class InventoryShortfallAuditJson
{
    public static IReadOnlyList<AuditShortfallPayload> ToPayloads(
        IReadOnlyList<InventoryBalanceShortfall> shortfalls
    ) =>
        shortfalls
            .Select(s => new AuditShortfallPayload(
                s.Scope.ToString(),
                s.MissingAmount,
                [.. s.BrewPlanIds]
            ))
            .ToArray();

    public static bool TryReadSchemaVersion(JsonElement root, int expectedVersion) =>
        root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty("schemaVersion", out var versionElement)
        && versionElement.ValueKind == JsonValueKind.Number
        && versionElement.TryGetInt32(out var schemaVersion)
        && schemaVersion == expectedVersion;

    public static bool TryParseArray(
        JsonElement shortfallsElement,
        out IReadOnlyList<InventoryBalanceShortfall> shortfalls
    )
    {
        shortfalls = [];
        if (
            shortfallsElement.ValueKind != JsonValueKind.Array
            || shortfallsElement.GetArrayLength() > 2
        )
        {
            return false;
        }

        var parsed = new List<InventoryBalanceShortfall>();
        var seenPackage = false;
        var seenCanonicalPool = false;

        foreach (var item in shortfallsElement.EnumerateArray())
        {
            if (
                item.ValueKind != JsonValueKind.Object
                || !item.TryGetProperty("scope", out var scopeElement)
                || scopeElement.ValueKind != JsonValueKind.String
            )
            {
                return false;
            }

            InventoryBalanceShortfallScope scope;
            var scopeText = scopeElement.GetString();
            if (
                string.Equals(
                    scopeText,
                    nameof(InventoryBalanceShortfallScope.Package),
                    StringComparison.Ordinal
                )
            )
            {
                if (seenPackage || seenCanonicalPool)
                {
                    return false;
                }

                seenPackage = true;
                scope = InventoryBalanceShortfallScope.Package;
            }
            else if (
                string.Equals(
                    scopeText,
                    nameof(InventoryBalanceShortfallScope.CanonicalPool),
                    StringComparison.Ordinal
                )
            )
            {
                if (seenCanonicalPool)
                {
                    return false;
                }

                seenCanonicalPool = true;
                scope = InventoryBalanceShortfallScope.CanonicalPool;
            }
            else
            {
                return false;
            }

            if (
                !item.TryGetProperty("missingAmount", out var missingElement)
                || missingElement.ValueKind != JsonValueKind.Number
                || !missingElement.TryGetDecimal(out var missingAmount)
                || missingAmount <= 0m
                || !item.TryGetProperty("brewPlanIds", out var plansElement)
                || plansElement.ValueKind != JsonValueKind.Array
                || plansElement.GetArrayLength() == 0
            )
            {
                return false;
            }

            var planIds = new List<Guid>(plansElement.GetArrayLength());
            var seenPlans = new HashSet<Guid>();
            foreach (var planElement in plansElement.EnumerateArray())
            {
                if (
                    planElement.ValueKind != JsonValueKind.String
                    || !Guid.TryParse(planElement.GetString(), out var planId)
                    || planId == Guid.Empty
                    || !seenPlans.Add(planId)
                )
                {
                    return false;
                }

                planIds.Add(planId);
            }

            planIds.Sort();
            parsed.Add(new InventoryBalanceShortfall(scope, missingAmount, planIds));
        }

        shortfalls = parsed;
        return true;
    }

    internal sealed record AuditShortfallPayload(
        [property: JsonPropertyName("scope")] string Scope,
        [property: JsonPropertyName("missingAmount")] decimal MissingAmount,
        [property: JsonPropertyName("brewPlanIds")] IReadOnlyList<Guid> BrewPlanIds
    );
}
