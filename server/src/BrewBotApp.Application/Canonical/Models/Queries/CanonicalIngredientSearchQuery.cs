using BrewBotApp.Application.Common.Models.Ingredients;

namespace BrewBotApp.Application.Canonical.Models.Queries;

public sealed record CanonicalIngredientSearchQuery(
    string Text,
    IReadOnlyList<IngredientIdentity>? Ingredients = null,
    bool IncludeInactive = false,
    int Offset = 0,
    int Limit = 50
);
