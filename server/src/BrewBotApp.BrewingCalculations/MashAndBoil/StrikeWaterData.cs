using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.MashAndBoil;

public sealed record StrikeWaterData(
    CalculatedMetric<decimal> StrikeWaterTempC,
    CalculatedMetric<decimal> WaterToGrainRatioMlPerG,
    CalculatedMetric<decimal> MashTotalVolumeWithGrainMl
);
