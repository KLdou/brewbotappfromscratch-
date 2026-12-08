namespace BrewBotApp.Application.Recipes.Models.Commands;

public sealed record PreparedUpdateRecipeMetadata(
    string IdempotencyKey,
    string RequestHash,
    Guid RecipeId,
    long ExpectedConcurrencyVersion,
    RecipeFieldPatch<string> Name,
    RecipeFieldPatch<string> Visibility,
    RecipeFieldPatch<string?> InternalNotes,
    RecipeFieldPatch<string?> PublicNotes,
    RecipeFieldPatch<Guid?> BeerStyleId,
    RecipeFieldPatch<PreparedRecipeSource> Source
);
