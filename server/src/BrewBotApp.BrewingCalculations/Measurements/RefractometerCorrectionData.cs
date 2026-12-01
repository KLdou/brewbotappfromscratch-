using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Measurements;

public sealed record RefractometerCorrectionData(
    decimal RawValue,
    GravityUnit RawUnit,
    FermentationStage Stage,
    CalculatedMetric<decimal> CorrectedSg,
    CalculatedMetric<decimal> CorrectedBrix,
    CalculatedMetric<decimal> CorrectedPlato,
    CalculatedMetric<decimal> RealExtractPlato,
    CalculatedMetric<decimal> EstimatedAbvPercent
);
