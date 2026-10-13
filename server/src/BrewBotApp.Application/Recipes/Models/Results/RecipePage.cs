using BrewBotApp.Application.Recipes.Models.Queries;

namespace BrewBotApp.Application.Recipes.Models.Results;

public sealed record RecipePage(
    IReadOnlyList<RecipeSummary> Items,
    RecipeListQuery Query,
    int TotalRows,
    bool HasMore
);
