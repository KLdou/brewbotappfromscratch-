namespace BrewBotApp.BrewingCalculations.Water;

public sealed record WaterAdjustmentData(
    WaterSourceStatus SourceStatus,
    WaterStageResult? Mash,
    WaterStageResult? Sparge,
    WaterStageResult? Combined
);
