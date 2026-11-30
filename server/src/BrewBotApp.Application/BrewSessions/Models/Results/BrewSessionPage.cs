using BrewBotApp.Application.BrewSessions.Models.Queries;

namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionPage(
    BrewSessionListQuery Query,
    IReadOnlyList<BrewSessionSummary> Items,
    int TotalRows,
    bool HasMore
);
