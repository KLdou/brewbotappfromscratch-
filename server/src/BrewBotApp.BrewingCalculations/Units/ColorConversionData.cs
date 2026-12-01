using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Units;

public sealed record ColorConversionData(
    decimal RawValue,
    ColorUnit RawUnit,
    CalculatedMetric<decimal> Ebc,
    CalculatedMetric<decimal> Srm
);
