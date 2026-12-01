using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Water;

public sealed record WaterStageResult(
    WaterStage Stage,
    decimal VolumeMl,
    CalculatedMetric<decimal> CaPpm,
    CalculatedMetric<decimal> MgPpm,
    CalculatedMetric<decimal> NaPpm,
    CalculatedMetric<decimal> ClPpm,
    CalculatedMetric<decimal> So4Ppm,
    CalculatedMetric<decimal> Hco3Ppm,
    CalculatedMetric<decimal> AlkalinityPpmAsCaCo3,
    CalculatedMetric<decimal> ResidualAlkalinityPpmAsCaCo3,
    CalculatedMetric<decimal> TotalHardnessPpmAsCaCo3,
    CalculatedMetric<decimal> SulfateToChlorideRatio
);
