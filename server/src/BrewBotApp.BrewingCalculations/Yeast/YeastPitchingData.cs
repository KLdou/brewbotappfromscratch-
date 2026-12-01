using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Yeast;

public sealed record YeastPitchingData(
    CalculatedMetric<decimal> AppliedPitchRateMillionCellsPerMlPerPlato,
    CalculatedMetric<decimal> RequiredCellsBillion,
    CalculatedMetric<decimal> RequiredDryYeastG,
    CalculatedMetric<decimal> RequiredDryPacks,
    CalculatedMetric<decimal> LiquidYeastViabilityPercent,
    CalculatedMetric<decimal> ViableCellsPerLiquidPackBillion,
    CalculatedMetric<decimal> RequiredLiquidPacksWithoutStarter
);
