using System.Collections.Generic;

namespace BrewBotApp.BrewingCalculations.Water;

public sealed record SaltDosageSolverData(
    WaterSourceStatus SourceStatus,
    IReadOnlyList<RecommendedSaltDose> RecommendedDoses,
    WaterStageResult? ResultingStage,
    bool AllTargetsSatisfied,
    IReadOnlyList<SaltType>? SaltsAtInventoryLimit = null
);
