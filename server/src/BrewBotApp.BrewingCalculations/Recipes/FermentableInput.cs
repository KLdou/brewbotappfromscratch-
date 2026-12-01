namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record FermentableInput(
    string Id,
    string Name,
    decimal MassG,
    decimal? ExtractPercent = null,
    ExtractBasis? ExtractBasis = null,
    decimal? MoisturePercent = null,
    decimal? ColorEbc = null,
    bool AffectedByMashEfficiency = true
);
