using BrewBotApp.Application.Common.Models.Ingredients;

namespace BrewBotApp.Application.Recipes.Models.Results;

public sealed record RecipeIngredient(
    Guid IngredientId,
    IngredientIdentity Identity,
    string? DeclaredIngredientKind,
    string? CanonicalName,
    string OriginalName,
    decimal Amount,
    string Unit,
    int Position,
    string Stage,
    string? Notes,
    string? ManufacturerName,
    string? CountryOfOrigin,
    string? Form,
    int? CropYear,
    decimal? AlphaAcidPercent,
    decimal? ColorEbc,
    decimal? ExtractPercent,
    decimal? MoisturePercent,
    decimal? ConcentrationPercent,
    decimal? DensityGPerMl,
    string? ExtractBasis,
    string? ConcentrationBasis,
    string? GrainState
);
