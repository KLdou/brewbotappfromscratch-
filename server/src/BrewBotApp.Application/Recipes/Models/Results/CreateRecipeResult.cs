namespace BrewBotApp.Application.Recipes.Models.Results;

public sealed record CreateRecipeResult(
    Guid OperationId,
    RecipeDetails Recipe,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
