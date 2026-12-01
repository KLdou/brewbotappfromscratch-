using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Measurements;

public sealed record HydrometerCorrectionData(
    decimal RawValue,
    GravityUnit RawUnit,
    CalculatedMetric<decimal> CorrectedSg,
    CalculatedMetric<decimal> CorrectedBrix,
    CalculatedMetric<decimal> CorrectedPlato,
    CalculatedMetric<decimal> TemperatureCorrectionSg,
    CalculatedMetric<decimal> OffsetCorrectionSg
);
