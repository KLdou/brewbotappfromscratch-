namespace BrewBotApp.Application.Common.Models.Ingredients;

public sealed record IngredientIdentity(
    string? IngredientKind = null,
    Guid? CanonicalIngredientId = null
);
