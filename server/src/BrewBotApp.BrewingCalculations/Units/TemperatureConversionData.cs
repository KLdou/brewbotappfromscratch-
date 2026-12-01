using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Units;

public sealed record TemperatureConversionData(
    decimal RawValue,
    TemperatureUnit RawUnit,
    CalculatedMetric<decimal> Celsius,
    CalculatedMetric<decimal> Fahrenheit,
    CalculatedMetric<decimal> Kelvin
);
