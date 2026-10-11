using BrewBotApp.Application.Common.Models.Ingredients;

namespace BrewBotApp.Application.Canonical.Models.Results;

public sealed record CanonicalIngredientCandidate(
    IngredientIdentity Ingredient,
    string Name,
    IngredientIdentity? ParentIngredient,
    string? ParentName,
    bool IsActive
);
