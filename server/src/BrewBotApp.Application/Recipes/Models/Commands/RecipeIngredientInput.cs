namespace BrewBotApp.Application.Recipes.Models.Commands;

public sealed record RecipeIngredientInput(
    string OriginalName,
    decimal Amount,
    string Unit,
    int Position,
    string Stage,
    string? ClientKey = null,
    Guid? CanonicalIngredientId = null,
    string? IngredientKind = null,
    string? Notes = null,
    string? ManufacturerName = null,
    string? CountryOfOrigin = null,
    string? Form = null,
    int? CropYear = null,
    decimal? AlphaAcidPercent = null,
    decimal? ColorEbc = null,
    decimal? ExtractPercent = null,
    string? ExtractBasis = null,
    decimal? MoisturePercent = null,
    decimal? ConcentrationPercent = null,
    string? ConcentrationBasis = null,
    decimal? DensityGPerMl = null,
    string? GrainState = null
);
