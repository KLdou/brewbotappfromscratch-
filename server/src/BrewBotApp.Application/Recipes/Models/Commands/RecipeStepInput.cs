namespace BrewBotApp.Application.Recipes.Models.Commands;

public sealed record RecipeStepInput(
    string Kind,
    int Position,
    string Name,
    string? ClientKey = null,
    string? ParentStepClientKey = null,
    string? IngredientClientKey = null,
    string? Description = null,
    int? DurationSeconds = null,
    int? RelativeOffsetSeconds = null,
    decimal? TemperatureMinC = null,
    decimal? TemperatureMaxC = null,
    decimal? PhMin = null,
    decimal? PhMax = null,
    string? ExpectedMeasurement = null
);
