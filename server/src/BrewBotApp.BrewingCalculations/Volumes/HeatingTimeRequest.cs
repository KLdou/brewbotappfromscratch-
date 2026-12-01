namespace BrewBotApp.BrewingCalculations.Volumes;

public sealed record HeatingTimeRequest(
    decimal VolumeMl,
    decimal StartTempC,
    decimal TargetTempC,
    decimal? HeatingPowerWatts,
    decimal? ThermalEfficiencyPercent = null,
    decimal? SpecificGravity = null,
    decimal? HistoricalHeatingRateCPerSecond = null
);
