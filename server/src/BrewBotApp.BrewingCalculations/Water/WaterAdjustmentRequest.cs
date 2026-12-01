using System.Collections.Generic;

namespace BrewBotApp.BrewingCalculations.Water;

public sealed record WaterAdjustmentRequest(
    WaterProfile? SourceProfile,
    decimal? MashVolumeMl = null,
    IReadOnlyList<SaltAdditionInput>? MashSalts = null,
    IReadOnlyList<AcidAdditionInput>? MashAcids = null,
    decimal? SpargeVolumeMl = null,
    IReadOnlyList<SaltAdditionInput>? SpargeSalts = null,
    IReadOnlyList<AcidAdditionInput>? SpargeAcids = null,
    WaterProfile? MashSourceProfile = null,
    WaterProfile? SpargeSourceProfile = null
);
