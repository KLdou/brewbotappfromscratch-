using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Units;

public sealed record PressureConversionData(
    decimal RawValue,
    PressureUnit RawUnit,
    CalculatedMetric<decimal> Bar,
    CalculatedMetric<decimal> Psi,
    CalculatedMetric<decimal> Kilopascals
);
