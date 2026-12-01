using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record ScaledFermentableResult(
    string Id,
    string Name,
    decimal OriginalMassG,
    CalculatedMetric<decimal> ScaledMassG,
    bool AffectedByMashEfficiency,
    decimal AppliedScaleFactor
);
