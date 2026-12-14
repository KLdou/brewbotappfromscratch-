namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record CompleteBrewSessionResult(
    Guid OperationId,
    Guid BrewSessionId,
    Guid BrewPlanId,
    string PreviousStatus,
    string SessionStatus,
    long SessionConcurrencyVersion,
    string PlanStatus,
    long PlanConcurrencyVersion,
    DateTimeOffset CompletedAt,
    IReadOnlyList<BrewSessionEquipmentUseSummary> ReleasedEquipmentUses,
    IReadOnlyList<BrewSessionEquipmentUseSummary> RemainingOccupiedEquipmentUses,
    IReadOnlyList<BrewSessionReleasedReservationSummary> ReleasedReservations,
    IReadOnlyList<BrewSessionPostBrewWarning> Warnings,
    BrewSessionEventSummary RecordedEvent,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
