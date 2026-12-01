using System.Collections.Generic;
using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Volumes;

public sealed record EquipmentPerformanceEstimateData(
    int AppliedSampleWindowSize,
    CalculatedMetric<decimal> SuggestedHeatingRateCPerSecond,
    int UsedHeatingObservationCount,
    int IgnoredHeatingObservationCount,
    CalculatedMetric<decimal> SuggestedBoilOffMlPerHour,
    int UsedBoilOffObservationCount,
    int IgnoredBoilOffObservationCount,
    IReadOnlyList<string> IgnoredObservationIds
);
