namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionTimelinePage(
    Guid BrewSessionId,
    string Status,
    int TotalEvents,
    bool HasMoreEvents,
    IReadOnlyList<BrewSessionTimelineEvent> Events,
    IReadOnlyList<BrewSessionUsageHistoryItem> UsageHistory
);
