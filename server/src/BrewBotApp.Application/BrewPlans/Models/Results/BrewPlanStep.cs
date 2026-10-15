namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanStep(
    Guid StepId,
    Guid? ParentStepId,
    Guid? IngredientId,
    Guid SourceRecipeVersionId,
    Guid? SourceStepId,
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
