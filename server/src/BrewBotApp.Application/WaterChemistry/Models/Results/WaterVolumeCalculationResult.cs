using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Volumes;

namespace BrewBotApp.Application.WaterChemistry.Models.Results;

public sealed record WaterVolumeCalculationResult(
    Guid? BrewPlanId,
    Guid? PlanRevisionId,
    Guid? EquipmentId,
    VolumeCheckpoint ResolvedTargetCheckpoint,
    decimal? ResolvedTargetVolumeMl,
    decimal? ResolvedGrainMassG,
    IReadOnlyList<string> SkippedNonMassGrainNames,
    CalculationResult<BrewVolumeData> Calculation
);
