using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record HopAgingData(
    decimal InitialAlphaAcidPercent,
    CalculatedMetric<decimal> RemainingAlphaAcidPercent,
    CalculatedMetric<decimal> RetainedPercent,
    CalculatedMetric<decimal> TemperatureFactor,
    CalculatedMetric<decimal> StorageFactor
);
