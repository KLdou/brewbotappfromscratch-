namespace BrewBotApp.Application.Recipes.Models.Results;

public sealed record RecipeDetails(
    RecipeMetadata Recipe,
    Guid CurrentVersionId,
    bool IsCurrent,
    RecipeVersionSummary Version,
    RecipeSource Source,
    IReadOnlyList<RecipeIngredient> Ingredients,
    IReadOnlyList<RecipeStep> Steps
);
