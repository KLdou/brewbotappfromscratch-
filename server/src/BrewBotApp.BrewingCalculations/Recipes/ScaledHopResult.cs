using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record ScaledHopResult(
    string Id,
    string Name,
    decimal OriginalMassG,
    CalculatedMetric<decimal> ScaledMassG,
    bool IsIbuCompensated,
    CalculatedMetric<decimal> PreservedIbu
);
