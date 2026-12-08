using BrewBotApp.Application.Canonical.Models.Queries;

namespace BrewBotApp.Application.Canonical.Models.Results;

public sealed record BeerStylePage(
    BeerStyleSearchQuery Query,
    IReadOnlyList<BeerStyleSummary> Items,
    int TotalRows,
    bool HasMore
);
