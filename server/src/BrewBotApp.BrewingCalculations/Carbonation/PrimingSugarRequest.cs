namespace BrewBotApp.BrewingCalculations.Carbonation;

public sealed record PrimingSugarRequest(
    decimal BeerVolumeMl,
    decimal TargetCo2Volumes,
    PrimerType PrimerType,
    decimal? MaxFermentationTempC = null,
    decimal? ResidualCo2Volumes = null,
    decimal? CustomCo2YieldGPerG = null
);
