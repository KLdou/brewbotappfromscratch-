namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionPackagingSummary(
    Guid BrewSessionId,
    string SessionStatus,
    long SessionConcurrencyVersion,
    IReadOnlyList<BrewSessionPackagingEntrySummary> Entries,
    decimal TotalPackagedVolumeMl,
    long TotalFilledContainers
);
