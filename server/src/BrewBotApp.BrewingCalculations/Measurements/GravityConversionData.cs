using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Measurements;

public sealed record GravityConversionData(
    decimal RawValue,
    GravityUnit RawUnit,
    CalculatedMetric<decimal> Sg,
    CalculatedMetric<decimal> Brix,
    CalculatedMetric<decimal> Plato
);
