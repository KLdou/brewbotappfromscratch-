namespace BrewBotApp.BrewingCalculations.Water;

public sealed record TargetWaterProfileRanges(
    IonRange? CaPpm = null,
    IonRange? MgPpm = null,
    IonRange? NaPpm = null,
    IonRange? ClPpm = null,
    IonRange? So4Ppm = null,
    IonRange? Hco3Ppm = null,
    ChlorideSulfatePreference? ChlorideSulfatePreference = null
);
