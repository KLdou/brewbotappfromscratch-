using System.Collections.Generic;

namespace BrewBotApp.BrewingCalculations.Water;

public sealed record MashPhPredictionRequest(
    WaterProfile? SourceProfile,
    decimal MashVolumeMl,
    IReadOnlyList<MashGrainPhInput> Grains,
    IReadOnlyList<SaltAdditionInput>? MashSalts = null,
    IReadOnlyList<AcidAdditionInput>? MashAcids = null,
    decimal? DefaultBufferingCapacityMeqPerKgPerPh = null
);
