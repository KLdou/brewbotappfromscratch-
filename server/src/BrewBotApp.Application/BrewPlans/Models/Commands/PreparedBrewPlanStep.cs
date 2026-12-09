namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record PreparedBrewPlanStep(
    string? ClientKey,
    int? ParentStepIndex,
    int? IngredientIndex,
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
