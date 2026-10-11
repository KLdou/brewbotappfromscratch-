using BrewBotApp.Application.Canonical.Models.Queries;

namespace BrewBotApp.Application.Canonical.Models.Results;

public sealed record CanonicalIngredientSearchPage(
    IReadOnlyList<CanonicalIngredientCandidate> Items,
    CanonicalIngredientSearchQuery Query,
    int TotalRows,
    bool HasMore,
    CanonicalIngredientMatchStatus MatchStatus
);
