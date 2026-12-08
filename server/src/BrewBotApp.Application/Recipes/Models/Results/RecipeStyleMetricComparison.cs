using BrewBotApp.Application.Canonical.Models.Results;

namespace BrewBotApp.Application.Recipes.Models.Results;

public sealed record RecipeStyleMetricComparison(
    decimal? CalculatedValue,
    string Unit,
    BeerStyleRange StyleRange,
    RecipeStyleMetricStatus Status
);
