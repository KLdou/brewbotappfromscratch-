namespace BrewBotApp.Application.Canonical.Models.Results;

public sealed record CanonicalIngredientHierarchyNodeSummary(
    Guid CanonicalIngredientId,
    string CanonicalKey,
    string Kind,
    string Name,
    bool IsActive
);
