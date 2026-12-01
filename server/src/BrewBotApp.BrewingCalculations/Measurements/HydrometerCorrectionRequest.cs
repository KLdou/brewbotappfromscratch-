namespace BrewBotApp.BrewingCalculations.Measurements;

public sealed record HydrometerCorrectionRequest(
    decimal RawValue,
    GravityUnit RawUnit,
    decimal? SampleTempC,
    decimal? CalibrationTempC,
    decimal? CalibrationOffset = null,
    GravityUnit? CalibrationOffsetUnit = null
);
