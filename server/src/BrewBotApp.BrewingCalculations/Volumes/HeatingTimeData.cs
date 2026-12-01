using System;
using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Volumes;

public sealed record HeatingTimeData(
    CalculatedMetric<decimal> RequiredEnergyKilojoules,
    CalculatedMetric<decimal> TheoreticalMinimumSeconds,
    TimeSpan? TheoreticalMinimumDuration,
    CalculatedMetric<decimal> EstimatedHeatingSeconds,
    TimeSpan? EstimatedHeatingDuration
);
