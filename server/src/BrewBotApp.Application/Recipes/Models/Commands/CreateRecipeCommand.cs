namespace BrewBotApp.Application.Recipes.Models.Commands;

public sealed record CreateRecipeCommand(
    string IdempotencyKey,
    string Name,
    IReadOnlyList<RecipeIngredientInput> Ingredients,
    string Visibility = "Private",
    Guid? BeerStyleId = null,
    RecipeTargetsInput? Targets = null,
    Guid? CalculationPolicyId = null,
    RecipeSourceInput? Source = null,
    IReadOnlyList<RecipeStepInput>? Steps = null,
    string? InternalNotes = null,
    string? PublicNotes = null
);
