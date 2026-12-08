namespace BrewBotApp.Application.Recipes.Models.Results;

public sealed record RecipePreviewIngredientResolution(
    int Position,
    string? ClientKey,
    string OriginalName,
    string? EffectiveKind,
    Guid? CanonicalIngredientId,
    string? CanonicalName,
    bool RequiresCanonicalMapping
);
