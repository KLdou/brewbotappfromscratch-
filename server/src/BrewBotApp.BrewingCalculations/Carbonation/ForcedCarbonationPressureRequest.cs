namespace BrewBotApp.BrewingCalculations.Carbonation;

public sealed record ForcedCarbonationPressureRequest(
    decimal TargetCo2Volumes,
    decimal BeerTempC,
    decimal? AltitudeMeters = null
);
