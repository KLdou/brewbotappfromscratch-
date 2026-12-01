using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record FermentationAndAlcoholData(
    CalculatedMetric<decimal> OriginalGravitySg,
    CalculatedMetric<decimal> OriginalGravityBrix,
    CalculatedMetric<decimal> OriginalGravityPlato,
    CalculatedMetric<decimal> PredictedFinalGravitySg,
    CalculatedMetric<decimal> PredictedFinalGravityBrix,
    CalculatedMetric<decimal> PredictedFinalGravityPlato,
    CalculatedMetric<decimal> MeasuredFinalGravitySg,
    CalculatedMetric<decimal> MeasuredFinalGravityBrix,
    CalculatedMetric<decimal> MeasuredFinalGravityPlato,
    CalculatedMetric<decimal> ApparentAttenuationPercent,
    CalculatedMetric<decimal> RealExtractPlato,
    CalculatedMetric<decimal> RealAttenuationPercent,
    CalculatedMetric<decimal> AbwPercent,
    CalculatedMetric<decimal> AbvPercent,
    bool IsAlcoholFromMeasuredFg,
    CalculatedMetric<decimal> CaloriesKcalPer100Ml,
    CalculatedMetric<decimal> CaloriesKcalPer500Ml,
    CalculatedMetric<decimal> CarbohydratesGPer100Ml
);
