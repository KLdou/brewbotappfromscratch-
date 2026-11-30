namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanWaterGroup(
    Guid WaterGroupId,
    string Kind,
    Guid? WaterProfileId,
    string? SourceName,
    decimal? VolumeMl,
    BrewPlanWaterSource Source,
    BrewPlanWaterTarget Target,
    BrewPlanWaterIons Predicted,
    string TreatmentState,
    string? CalculationMethod,
    string? Notes,
    DateTimeOffset CreatedAt,
    IReadOnlyList<BrewPlanWaterAddition> Additions
);
