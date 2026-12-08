using BrewBotApp.BrewingCalculations.Water;

namespace BrewBotApp.Application.WaterChemistry.Models.Queries;

public sealed record WaterStyleComparisonQuery(
    Guid? WaterProfileId = null,
    bool IncludeArchivedProfile = false,
    WaterProfile? SourceProfile = null,
    Guid? BeerStyleId = null,
    bool IncludeInactiveStyle = false,
    TargetWaterProfileRanges? TargetRanges = null,
    decimal? WaterVolumeMl = null,
    IReadOnlyList<SaltAdditionInput>? SaltAdditions = null,
    IReadOnlyList<AcidAdditionInput>? AcidAdditions = null
);
