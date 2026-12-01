using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Carbonation;

public sealed record Co2FromPressureData(
    CalculatedMetric<decimal> EquilibriumCo2Volumes,
    CalculatedMetric<decimal> EquilibriumCo2GPerLiter,
    CalculatedMetric<decimal> EffectiveSeaLevelPressureBar
);
