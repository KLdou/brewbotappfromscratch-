namespace BrewBotApp.Application.Canonical.Models.Queries;

public sealed record CanonicalIngredientDetailsQuery(
    Guid CanonicalIngredientId,
    bool IncludeInactive = false
);
