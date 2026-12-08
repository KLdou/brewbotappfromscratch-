namespace BrewBotApp.Application.Canonical.Models.Results;

public sealed record CanonicalIngredientBrowseItem(
    Guid CanonicalIngredientId,
    string CanonicalKey,
    string Kind,
    string Name,
    IReadOnlyList<string> Aliases,
    Guid? ParentId,
    string? ParentName,
    bool IsActive,
    string DefaultStockMode
);
