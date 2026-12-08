namespace BrewBotApp.Application.Recipes.Models.Commands;

public sealed record CreateRecipeRevisionCommand(
    string IdempotencyKey,
    Guid RecipeId,
    long ExpectedConcurrencyVersion,
    IReadOnlyList<RecipeIngredientInput> Ingredients,
    string? NameSnapshot = null,
    RecipeFieldPatch<Guid?> BeerStyleId = default,
    RecipeTargetsInput? Targets = null,
    RecipeFieldPatch<Guid?> CalculationPolicyId = default,
    RecipeFieldPatch<RecipeSourceInput> Source = default,
    IReadOnlyList<RecipeStepInput>? Steps = null
);
