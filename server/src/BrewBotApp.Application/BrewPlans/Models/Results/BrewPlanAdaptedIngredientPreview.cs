using BrewBotApp.Application.Common.Models.Ingredients;

namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanAdaptedIngredientPreview(
    int Position,
    Guid SourceIngredientId,
    IngredientIdentity Identity,
    string? DeclaredIngredientKind,
    string? CanonicalName,
    string OriginalName,
    decimal OriginalAmount,
    decimal AdaptedAmount,
    string Unit,
    string Stage,
    decimal ScaleFactor,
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
