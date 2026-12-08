namespace BrewBotApp.Application.Recipes.Models.Commands;

public sealed record PreparedCreateRecipeRevision(
    string IdempotencyKey,
    string RequestHash,
    Guid RecipeId,
    long ExpectedConcurrencyVersion,
    string? NameSnapshot,
    RecipeFieldPatch<Guid?> BeerStyleId,
    PreparedRecipeTargets Targets,
    RecipeFieldPatch<Guid?> CalculationPolicyId,
    RecipeFieldPatch<PreparedRecipeSource> Source,
    IReadOnlyList<PreparedRecipeIngredient> Ingredients,
    IReadOnlyList<PreparedRecipeStep> Steps
);
