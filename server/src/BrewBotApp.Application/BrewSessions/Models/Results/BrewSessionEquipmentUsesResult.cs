namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionEquipmentUsesResult(
    Guid BrewSessionId,
    string SessionStatus,
    long SessionConcurrencyVersion,
    IReadOnlyList<BrewSessionEquipmentUseSummary> Uses,
    int ActiveCount,
    int TotalCount
);
