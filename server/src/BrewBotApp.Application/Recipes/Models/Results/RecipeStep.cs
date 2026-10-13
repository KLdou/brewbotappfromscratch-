namespace BrewBotApp.Application.Recipes.Models.Results;

public sealed record RecipeStep(
    Guid StepId,
    Guid? ParentStepId,
    Guid? IngredientId,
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
