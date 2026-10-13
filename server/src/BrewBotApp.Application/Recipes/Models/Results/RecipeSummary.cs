namespace BrewBotApp.Application.Recipes.Models.Results;

public sealed record RecipeSummary(
    Guid RecipeId,
    string Name,
    string Visibility,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ArchivedAt,
    RecipeVersionSummary CurrentVersion
);
