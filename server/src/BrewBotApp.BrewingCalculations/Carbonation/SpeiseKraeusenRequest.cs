namespace BrewBotApp.BrewingCalculations.Carbonation;

public sealed record SpeiseKraeusenRequest(
    decimal BeerVolumeMl,
    decimal TargetCo2Volumes,
    SpeiseKraeusenMode Mode,
    decimal? MaxFermentationTempC = null,
    decimal? ResidualCo2Volumes = null,
    decimal? OriginalGravitySg = null,
    decimal? OriginalGravityBrix = null,
    decimal? FinalGravitySg = null,
    decimal? FinalGravityBrix = null,
    decimal? KraeusenCurrentGravitySg = null,
    decimal? KraeusenCurrentGravityBrix = null,
    decimal? KraeusenResidualCo2Volumes = null
);
