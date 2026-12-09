namespace BrewBotApp.Application.BrewPlans.Commands;

internal static class BrewPlanApplySubstitutionRequestHash
{
    public static string Compute(
        Guid brewPlanId,
        long expectedConcurrencyVersion,
        Guid targetPlanIngredientId,
        string originalName,
        decimal amount,
        string unit,
        string propertyBasis,
        string stockMode,
        Guid? canonicalIngredientId,
        Guid? unmappedPackageId,
        Guid? ingredientReferenceId,
        string? ingredientKind,
        string? stage,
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
        string? revisionName
    )
    {
        var writer = new BrewPlanRequestHashWriter();
        writer.WriteString("ApplyBrewPlanSubstitution:v1");
        writer.WriteGuid(brewPlanId);
        writer.WriteInt64(expectedConcurrencyVersion);
        writer.WriteGuid(targetPlanIngredientId);
        writer.WriteString(originalName);
        writer.WriteDecimal(amount);
        writer.WriteString(unit);
        writer.WriteString(propertyBasis);
        writer.WriteString(stockMode);
        writer.WriteNullableGuid(canonicalIngredientId);
        writer.WriteNullableGuid(unmappedPackageId);
        writer.WriteNullableGuid(ingredientReferenceId);
        writer.WriteNullableString(ingredientKind);
        writer.WriteNullableString(stage);
        writer.WriteNullableString(manufacturerName);
        writer.WriteNullableString(countryOfOrigin);
        writer.WriteNullableString(form);
        writer.WriteNullableInt32(cropYear);
        writer.WriteNullableDecimal(alphaAcidPercent);
        writer.WriteNullableDecimal(colorEbc);
        writer.WriteNullableDecimal(extractPercent);
        writer.WriteNullableString(extractBasis);
        writer.WriteNullableDecimal(moisturePercent);
        writer.WriteNullableDecimal(concentrationPercent);
        writer.WriteNullableString(concentrationBasis);
        writer.WriteNullableDecimal(densityGPerMl);
        writer.WriteNullableString(grainState);
        writer.WriteNullableString(revisionName);
        return writer.ComputeHexDigest();
    }
}
