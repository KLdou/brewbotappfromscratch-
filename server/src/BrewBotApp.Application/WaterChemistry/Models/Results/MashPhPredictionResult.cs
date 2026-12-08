using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Water;

namespace BrewBotApp.Application.WaterChemistry.Models.Results;

public sealed record MashPhPredictionResult(
    Guid? BrewPlanId,
    Guid? PlanRevisionId,
    Guid? WaterProfileId,
    string? WaterProfileName,
    decimal? ResolvedMashVolumeMl,
    CalculationResult<MashPhPredictionData> Calculation
);
