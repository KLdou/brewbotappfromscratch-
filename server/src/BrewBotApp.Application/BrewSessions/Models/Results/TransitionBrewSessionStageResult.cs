namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record TransitionBrewSessionStageResult(
    Guid OperationId,
    Guid BrewSessionId,
    string PreviousStatus,
    string SessionStatus,
    long SessionConcurrencyVersion,
    BrewSessionActualStep? CompletedStep,
    BrewSessionActualStep? StartedStep,
    BrewSessionEquipmentUseSummary? FilledEquipmentUse,
    IReadOnlyList<BrewSessionPostBrewWarning> Warnings,
    BrewSessionEventSummary RecordedEvent,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
