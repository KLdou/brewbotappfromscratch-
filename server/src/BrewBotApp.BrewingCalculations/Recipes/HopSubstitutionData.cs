using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record HopSubstitutionData(
    decimal OriginalMassG,
    CalculatedMetric<decimal> ReplacementMassG,
    CalculatedMetric<decimal> MassRatio,
    CalculatedMetric<decimal> TargetIbu
);
