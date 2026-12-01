using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Units;

public sealed record VolumeConversionData(
    decimal RawValue,
    VolumeUnit RawUnit,
    CalculatedMetric<decimal> Milliliters,
    CalculatedMetric<decimal> Liters,
    CalculatedMetric<decimal> UsFluidOunces,
    CalculatedMetric<decimal> UsQuarts,
    CalculatedMetric<decimal> UsGallons
);
