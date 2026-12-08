namespace BrewBotApp.Application.Canonical.Models.Results;

public sealed record CanonicalIngredientDetails(
    Guid CanonicalIngredientId,
    string CanonicalKey,
    string Kind,
    string Name,
    IReadOnlyList<string> Aliases,
    string? Description,
    bool IsActive,
    string DefaultStockMode,
    CanonicalIngredientHierarchyNodeSummary? Parent,
    IReadOnlyList<CanonicalIngredientHierarchyNodeSummary> Ancestors,
    IReadOnlyList<CanonicalIngredientHierarchyNodeSummary> Children,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    long ConcurrencyVersion
);
