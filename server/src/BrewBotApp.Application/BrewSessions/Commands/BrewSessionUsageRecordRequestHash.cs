using BrewBotApp.Application.BrewSessions.Models.Commands;

namespace BrewBotApp.Application.BrewSessions.Commands;

internal static class BrewSessionUsageRecordRequestHash
{
    public static string Compute(
        Guid brewSessionId,
        long expectedSessionConcurrencyVersion,
        string stockMode,
        Guid? inventoryItemId,
        long? expectedPackageConcurrencyVersion,
        Guid? canonicalIngredientId,
        string? originalName,
        Guid? planIngredientId,
        decimal amount,
        string unit,
        string? ingredientKind,
        string? manufacturerName,
        string? countryOfOrigin,
        string? form,
        int? cropYear,
        decimal? alphaAcidPercent,
        decimal? colorEbc,
        decimal? extractPercent,
        string? extractBasis,
        decimal? moisturePercent,
        decimal? concentrationPercent,
        string? concentrationBasis,
        decimal? densityGPerMl,
        string? grainState,
        DateTimeOffset? occurredAt,
        string? notes,
        bool confirmCrossPlanReservationImpact,
        Guid? targetAffectedPlanId,
        bool confirmTerminalSessionMutation,
        bool outsidePlan = false
    )
    {
        var writer = new BrewSessionRequestHashWriter();
        writer.WriteString(
            outsidePlan ? "RecordBrewIngredientUsage:v2" : "RecordBrewIngredientUsage:v1"
        );
        writer.WriteGuid(brewSessionId);
        writer.WriteInt64(expectedSessionConcurrencyVersion);
        writer.WriteString(stockMode);
        writer.WriteNullableString(inventoryItemId?.ToString("D"));
        writer.WriteNullableInt64(expectedPackageConcurrencyVersion);
        writer.WriteNullableString(canonicalIngredientId?.ToString("D"));
        writer.WriteNullableString(originalName);
        writer.WriteNullableString(planIngredientId?.ToString("D"));
        writer.WriteNullableDecimal(amount);
        writer.WriteString(unit);
        writer.WriteNullableString(ingredientKind);
        writer.WriteNullableString(manufacturerName);
        writer.WriteNullableString(countryOfOrigin);
        writer.WriteNullableString(form);
        writer.WriteNullableInt64(cropYear);
        writer.WriteNullableDecimal(alphaAcidPercent);
        writer.WriteNullableDecimal(colorEbc);
        writer.WriteNullableDecimal(extractPercent);
        writer.WriteNullableString(extractBasis);
        writer.WriteNullableDecimal(moisturePercent);
        writer.WriteNullableDecimal(concentrationPercent);
        writer.WriteNullableString(concentrationBasis);
        writer.WriteNullableDecimal(densityGPerMl);
        writer.WriteNullableString(grainState);
        writer.WriteNullableUtcDateTimeOffset(occurredAt);
        writer.WriteNullableString(notes);
        writer.WriteBool(confirmCrossPlanReservationImpact);
        writer.WriteNullableString(targetAffectedPlanId?.ToString("D"));
        writer.WriteBool(confirmTerminalSessionMutation);
        if (outsidePlan)
        {
            writer.WriteBool(true);
        }

        return writer.ComputeHexHash();
    }
}
