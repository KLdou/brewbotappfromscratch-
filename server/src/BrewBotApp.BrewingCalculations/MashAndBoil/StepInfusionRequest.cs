namespace BrewBotApp.BrewingCalculations.MashAndBoil;

public sealed record StepInfusionRequest(
    decimal GrainMassG,
    decimal CurrentMashWaterMl,
    decimal CurrentMashTempC,
    decimal TargetMashTempC,
    decimal InfusionWaterTempC,
    decimal? MashTunThermalMassGWaterEquivalent = null
);
