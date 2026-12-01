namespace BrewBotApp.BrewingCalculations.Yeast;

public sealed record YeastStarterRequest(
    decimal TargetCellsBillion,
    decimal InitialViableCellsBillion,
    decimal StarterVolumeMl,
    decimal? StarterGravitySg = null,
    decimal? StarterGravityBrix = null,
    YeastAerationMethod? AerationMethod = null,
    decimal? DmeExtractPercent = null
);
