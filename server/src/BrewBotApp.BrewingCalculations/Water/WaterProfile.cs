namespace BrewBotApp.BrewingCalculations.Water;

public sealed record WaterProfile(
    decimal? CaPpm = null,
    decimal? MgPpm = null,
    decimal? NaPpm = null,
    decimal? ClPpm = null,
    decimal? So4Ppm = null,
    decimal? Hco3Ppm = null,
    decimal? Ph = null
);
