using System.Collections.Generic;

namespace BrewBotApp.BrewingCalculations.Water;

public sealed record SaltDosageSolverRequest(
    decimal WaterVolumeMl,
    WaterProfile? SourceProfile,
    TargetWaterProfileRanges TargetRanges,
    IReadOnlyList<SaltType> AllowedSalts,
    WaterStage Stage = WaterStage.Mash,
    IReadOnlyDictionary<SaltType, decimal>? MaxSaltMassesG = null
);
