using BrewBotApp.Application.Common.Models.Ingredients;

namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanIngredient(
    Guid IngredientId,
    IngredientIdentity Identity,
    string? DeclaredIngredientKind,
    string? CanonicalName,
    Guid SourceRecipeVersionId,
    Guid? SourceIngredientId,
    Guid? UnmappedPackageId,
    Guid? IngredientReferenceId,
    string OriginalName,
    decimal Amount,
    string Unit,
    int Position,
    string Stage,
    string PropertyBasis,
    string StockMode,
    string? ManufacturerName,
    string? CountryOfOrigin,
    string? Form,
    int? CropYear,
    decimal? AlphaAcidPercent,
    decimal? ColorEbc,
    decimal? ExtractPercent,
    string? ExtractBasis,
    decimal? MoisturePercent,
    decimal? ConcentrationPercent,
    string? ConcentrationBasis,
    decimal? DensityGPerMl,
    string? GrainState
);
