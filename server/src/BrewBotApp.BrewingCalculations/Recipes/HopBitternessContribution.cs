using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record HopBitternessContribution(
    string HopId,
    string Name,
    CalculatedMetric<decimal> Ibu,
    CalculatedMetric<decimal> Utilization,
    decimal? AppliedFormMultiplier
);
