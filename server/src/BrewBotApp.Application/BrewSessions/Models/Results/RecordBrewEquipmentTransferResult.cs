namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record RecordBrewEquipmentTransferResult(
    Guid OperationId,
    Guid BrewSessionId,
    string SessionStatus,
    long SessionConcurrencyVersion,
    string TransferKind,
    BrewSessionEquipmentUseSummary? EndedEquipmentUse,
    BrewSessionEquipmentUseSummary? StartedEquipmentUse,
    IReadOnlyList<BrewSessionPostBrewWarning> Warnings,
    BrewSessionEventSummary RecordedEvent,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
