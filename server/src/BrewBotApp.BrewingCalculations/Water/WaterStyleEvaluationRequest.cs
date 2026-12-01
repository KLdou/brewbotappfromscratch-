namespace BrewBotApp.BrewingCalculations.Water;

public sealed record WaterStyleEvaluationRequest(
    TargetWaterProfileRanges TargetRanges,
    WaterProfile? Profile = null,
    WaterStageResult? StageResult = null
);
