namespace BrewBotApp.Application.Recipes.Models.Commands;

public sealed record PreparedCreateRecipe(
    string IdempotencyKey,
    string RequestHash,
    string Name,
    string Visibility,
    Guid? BeerStyleId,
    PreparedRecipeTargets Targets,
    Guid? CalculationPolicyId,
    PreparedRecipeSource Source,
    IReadOnlyList<PreparedRecipeIngredient> Ingredients,
    IReadOnlyList<PreparedRecipeStep> Steps,
    string? InternalNotes,
    string? PublicNotes
);
