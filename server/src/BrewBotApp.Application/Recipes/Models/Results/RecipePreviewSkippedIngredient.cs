namespace BrewBotApp.Application.Recipes.Models.Results;

public sealed record RecipePreviewSkippedIngredient(
    int Position,
    string? ClientKey,
    string OriginalName,
    string Reason
);
