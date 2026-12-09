namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanAdaptedStepPreview(
    Guid SourceStepId,
    Guid? ParentSourceStepId,
    Guid? SourceIngredientId,
    string Kind,
    int Position,
    string Name,
    string? Description,
    int? DurationSeconds,
    int? RelativeOffsetSeconds,
    decimal? TemperatureMinC,
    decimal? TemperatureMaxC,
    decimal? PhMin,
    decimal? PhMax,
    string? ExpectedMeasurement
);
