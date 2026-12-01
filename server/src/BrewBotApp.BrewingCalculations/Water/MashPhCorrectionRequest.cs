using System.Collections.Generic;

namespace BrewBotApp.BrewingCalculations.Water;

public sealed record MashPhCorrectionRequest(
    decimal? MeasuredMashPhRoomTemp,
    decimal? TargetMashPhRoomTemp,
    decimal MashVolumeMl,
    decimal? TotalGrainBufferingMeqPerPh = null,
    IReadOnlyList<MashGrainPhInput>? Grains = null,
    decimal? DefaultBufferingCapacityMeqPerKgPerPh = null,
    AcidType? AcidType = null,
    decimal? AcidConcentrationPercent = null,
    SaltType? AlkalineSaltType = null,
    AcidConcentrationBasis? AcidConcentrationBasis = null,
    decimal? AcidDensityGPerMl = null
);
