using BrewBotApp.BrewingCalculations.Water;

namespace BrewBotApp.Application.WaterChemistry.Models.Queries;

public sealed record MashPhPredictionQuery(
    Guid? BrewPlanId = null,
    Guid? WaterProfileId = null,
    bool IncludeArchivedProfile = false,
    WaterProfile? SourceProfile = null,
    decimal? MashVolumeMl = null,
    IReadOnlyList<MashGrainPhInput>? Grains = null,
    IReadOnlyList<SaltAdditionInput>? MashSalts = null,
    IReadOnlyList<AcidAdditionInput>? MashAcids = null,
    decimal? DefaultBufferingCapacityMeqPerKgPerPh = null
);
