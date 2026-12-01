namespace BrewBotApp.BrewingCalculations.Carbonation;

public sealed record Co2FromPressureRequest(
    decimal? PressureBar = null,
    decimal? PressurePsi = null,
    decimal? BeerTempC = null,
    decimal? AltitudeMeters = null
);
