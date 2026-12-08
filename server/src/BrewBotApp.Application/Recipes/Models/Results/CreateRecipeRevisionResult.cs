namespace BrewBotApp.Application.Recipes.Models.Results;

public sealed record CreateRecipeRevisionResult(
    Guid OperationId,
    RecipeDetails Recipe,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
