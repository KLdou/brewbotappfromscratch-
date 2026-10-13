namespace BrewBotApp.Application.Recipes.Models.Queries;

public sealed record RecipeVersionQuery(
    Guid RecipeId,
    Guid? VersionId = null,
    bool IncludeArchived = false
);
