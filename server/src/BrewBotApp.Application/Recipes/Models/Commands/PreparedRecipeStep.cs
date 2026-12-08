namespace BrewBotApp.Application.Recipes.Models.Commands;

public sealed record PreparedRecipeStep(
    string? ClientKey,
    int? ParentStepIndex,
    int? IngredientIndex,
    int Depth,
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
