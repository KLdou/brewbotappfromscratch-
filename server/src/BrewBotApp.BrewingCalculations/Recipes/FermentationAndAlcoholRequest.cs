namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record FermentationAndAlcoholRequest(
    decimal? OriginalGravitySg = null,
    decimal? OriginalGravityBrix = null,
    decimal? MeasuredFinalGravitySg = null,
    decimal? MeasuredFinalGravityBrix = null,
    decimal? YeastApparentAttenuationPercent = null
);
