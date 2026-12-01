using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Units;

public sealed record MassConversionData(
    decimal RawValue,
    MassUnit RawUnit,
    CalculatedMetric<decimal> Grams,
    CalculatedMetric<decimal> Kilograms,
    CalculatedMetric<decimal> Ounces,
    CalculatedMetric<decimal> Pounds
);
