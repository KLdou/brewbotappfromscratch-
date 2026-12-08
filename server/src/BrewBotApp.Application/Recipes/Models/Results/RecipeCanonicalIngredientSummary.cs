namespace BrewBotApp.Application.Recipes.Models.Results;

public sealed record RecipeCanonicalIngredientSummary(
    Guid CanonicalIngredientId,
    string Kind,
    string Name,
    bool IsActive
);
