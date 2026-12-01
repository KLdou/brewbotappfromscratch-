using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.MashAndBoil;

public sealed record StepInfusionData(
    CalculatedMetric<decimal> InfusionWaterVolumeMl,
    CalculatedMetric<decimal> NewTotalMashWaterMl,
    CalculatedMetric<decimal> NewWaterToGrainRatioMlPerG,
    CalculatedMetric<decimal> NewMashTotalVolumeWithGrainMl
);
