using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Water;

namespace BrewBotApp.Application.WaterChemistry.Models.Results;

public sealed record WaterStyleComparisonResult(
    Guid? WaterProfileId,
    string? WaterProfileName,
    Guid? BeerStyleId,
    string? BeerStyleCode,
    string? BeerStyleName,
    WaterProfile? EvaluatedSourceProfile,
    TargetWaterProfileRanges ResolvedTargetRanges,
    CalculationResult<WaterAdjustmentData>? TreatmentPreview,
    CalculationResult<WaterStyleEvaluationData> Evaluation
);
