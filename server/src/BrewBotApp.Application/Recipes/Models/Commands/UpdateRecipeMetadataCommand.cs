namespace BrewBotApp.Application.Recipes.Models.Commands;

public sealed record UpdateRecipeMetadataCommand(
    string IdempotencyKey,
    Guid RecipeId,
    long ExpectedConcurrencyVersion,
    RecipeFieldPatch<string> Name = default,
    RecipeFieldPatch<string> Visibility = default,
    RecipeFieldPatch<string?> InternalNotes = default,
    RecipeFieldPatch<string?> PublicNotes = default,
    RecipeFieldPatch<Guid?> BeerStyleId = default,
    RecipeFieldPatch<RecipeSourceInput> Source = default
);
