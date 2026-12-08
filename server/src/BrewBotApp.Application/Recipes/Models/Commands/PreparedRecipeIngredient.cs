namespace BrewBotApp.Application.Recipes.Models.Commands;

public sealed record PreparedRecipeIngredient(
    string? ClientKey,
    Guid? CanonicalIngredientId,
    string OriginalName,
    decimal Amount,
    string Unit,
    string? IngredientKind,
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
    string? ExtractBasis,
    decimal? MoisturePercent,
    decimal? ConcentrationPercent,
    string? ConcentrationBasis,
    decimal? DensityGPerMl,
    string? GrainState
);
