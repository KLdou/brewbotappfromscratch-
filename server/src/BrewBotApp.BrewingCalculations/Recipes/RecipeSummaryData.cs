namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record RecipeSummaryData(
    OriginalGravityData? OriginalGravity,
    BitternessData? Bitterness,
    ColorData? Color,
    FermentationAndAlcoholData? FermentationAndAlcohol
);
