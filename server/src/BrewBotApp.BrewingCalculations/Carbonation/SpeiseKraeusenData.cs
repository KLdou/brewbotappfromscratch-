using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Carbonation;

public sealed record SpeiseKraeusenData(
    SpeiseKraeusenMode Mode,
    CalculatedMetric<decimal> ResidualCo2Volumes,
    CalculatedMetric<decimal> Co2YieldGPerLiterOfAddition,
    CalculatedMetric<decimal> RequiredAdditionVolumeMl,
    CalculatedMetric<decimal> ResultingTotalVolumeMl
);
