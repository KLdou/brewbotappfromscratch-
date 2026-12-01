using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record FermentableSubstitutionData(
    decimal OriginalMassG,
    CalculatedMetric<decimal> ReplacementMassG,
    CalculatedMetric<decimal> MassRatio,
    CalculatedMetric<decimal> PreservedExtractG
);
