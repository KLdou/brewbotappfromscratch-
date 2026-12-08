namespace BrewBotApp.Application.Recipes.Models.Results;

public sealed record RecipeStyleComparison(
    RecipeStyleMetricComparison OgBrix,
    RecipeStyleMetricComparison FgBrix,
    RecipeStyleMetricComparison AbvPercent,
    RecipeStyleMetricComparison Ibu,
    RecipeStyleMetricComparison ColorEbc
);
