namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record BrewPlanWaterAdditionInput(
    string? IngredientClientKey = null,
    string? OriginalName = null,
    decimal? Amount = null,
    string? Unit = null,
    Guid? CanonicalIngredientId = null,
    Guid? UnmappedPackageId = null,
    Guid? IngredientReferenceId = null,
    string? PropertyBasis = null,
    string? StockMode = null,
    string? ManufacturerName = null,
    string? CountryOfOrigin = null,
    string? Form = null,
    decimal? ConcentrationPercent = null,
    string? ConcentrationBasis = null,
    decimal? DensityGPerMl = null
);
