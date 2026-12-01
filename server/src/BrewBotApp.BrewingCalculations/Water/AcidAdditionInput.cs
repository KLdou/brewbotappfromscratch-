namespace BrewBotApp.BrewingCalculations.Water;

public sealed record AcidAdditionInput(
    AcidType AcidType,
    decimal? VolumeMl = null,
    decimal? MassG = null,
    decimal? ConcentrationPercent = null,
    AcidConcentrationBasis? ConcentrationBasis = null,
    decimal? DensityGPerMl = null
);
