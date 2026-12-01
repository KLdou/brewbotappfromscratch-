namespace BrewBotApp.BrewingCalculations.Measurements;

public sealed record RefractometerCorrectionRequest(
    decimal RawValue,
    FermentationStage Stage,
    decimal? WortCorrectionFactor,
    GravityUnit RawUnit = GravityUnit.Brix,
    decimal? OriginalExtractBrix = null,
    decimal? OriginalGravitySg = null,
    decimal? CalibrationOffset = null,
    GravityUnit? CalibrationOffsetUnit = null,
    RefractometerAlcoholModel AlcoholModel = RefractometerAlcoholModel.TerrillCubic
);
