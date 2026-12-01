using System.Collections.Generic;
using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Water;

public sealed record MashPhPredictionData(
    WaterSourceStatus SourceStatus,
    WaterStageResult? MashWater,
    CalculatedMetric<decimal> DistilledWaterMashPh,
    CalculatedMetric<decimal> WaterAlkalinityShiftPh,
    CalculatedMetric<decimal> PredictedMashPhRoomTemp,
    CalculatedMetric<decimal> TotalGrainBufferingMeqPerPh,
    IReadOnlyList<string> ExcludedGrainIds
);
