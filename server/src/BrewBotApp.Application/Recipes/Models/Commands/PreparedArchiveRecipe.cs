namespace BrewBotApp.Application.Recipes.Models.Commands;

public sealed record PreparedArchiveRecipe(
    string IdempotencyKey,
    string RequestHash,
    Guid RecipeId,
    long ExpectedConcurrencyVersion
);
