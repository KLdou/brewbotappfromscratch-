namespace BrewBotApp.BrewingCalculations.MashAndBoil;

public sealed record WortGravityAdjustmentRequest(
    decimal CurrentVolumeMl,
    decimal? CurrentGravitySg = null,
    decimal? CurrentGravityBrix = null,
    decimal? TargetGravitySg = null,
    decimal? TargetGravityBrix = null,
    decimal? NewVolumeMl = null,
    decimal? AddedWaterMl = null,
    decimal? BoilOffVolumeMl = null,
    decimal? BoilOffMlPerHour = null,
    decimal? ExtractAdditionYieldPercent = null
);
