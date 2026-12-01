namespace BrewBotApp.BrewingCalculations.MashAndBoil;

public sealed record StrikeWaterRequest(
    decimal GrainMassG,
    decimal MashWaterMl,
    decimal GrainTempC,
    decimal TargetMashTempC,
    decimal? MashTunThermalMassGWaterEquivalent = null,
    decimal? MashTunInitialTempC = null
);
