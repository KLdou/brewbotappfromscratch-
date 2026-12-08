namespace BrewBotApp.Application.Recipes.Models.Commands;

public sealed record ArchiveRecipeCommand(
    string IdempotencyKey,
    Guid RecipeId,
    long ExpectedConcurrencyVersion
);
