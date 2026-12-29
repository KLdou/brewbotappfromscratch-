namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record RecordBrewPackagingResult(
    Guid OperationId,
    Guid BrewSessionId,
    string PreviousStatus,
    string SessionStatus,
    long SessionConcurrencyVersion,
    IReadOnlyList<BrewSessionPackagingEntrySummary> AddedEntries,
    IReadOnlyList<BrewSessionEquipmentUseSummary> ReleasedEquipmentUses,
    decimal TotalPackagedVolumeMl,
    long TotalFilledContainers,
    BrewSessionEventSummary RecordedEvent,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
