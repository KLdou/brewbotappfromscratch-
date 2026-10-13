namespace BrewBotApp.Application.Recipes.Models.Queries;

public sealed record RecipeListQuery(
    string? Text = null,
    bool IncludeArchived = false,
    int Offset = 0,
    int Limit = 50
);
