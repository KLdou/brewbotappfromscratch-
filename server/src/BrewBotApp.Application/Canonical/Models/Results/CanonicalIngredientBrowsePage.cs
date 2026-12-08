using BrewBotApp.Application.Canonical.Models.Queries;

namespace BrewBotApp.Application.Canonical.Models.Results;

public sealed record CanonicalIngredientBrowsePage(
    CanonicalIngredientBrowseQuery Query,
    IReadOnlyList<CanonicalIngredientBrowseItem> Items,
    int TotalRows,
    bool HasMore
);
