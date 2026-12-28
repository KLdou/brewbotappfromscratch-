namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record CancelBrewSessionResult(
    bool Cancelled,
    bool RequiresUsageReviewConfirmation,
    Guid? OperationId,
    Guid BrewSessionId,
    Guid BrewPlanId,
    string PreviousStatus,
    string SessionStatus,
    long SessionConcurrencyVersion,
    string PlanStatus,
    long? PlanConcurrencyVersion,
    DateTimeOffset? CancelledAt,
    IReadOnlyList<BrewSessionCancellationUsageItem> RecordedActualUsages,
    IReadOnlyList<BrewSessionReleasedReservationSummary> ReleasedReservations,
    IReadOnlyList<BrewSessionEquipmentUseSummary> RemainingOccupiedEquipmentUses,
    IReadOnlyList<BrewSessionPostBrewWarning> Warnings,
    BrewSessionEventSummary? RecordedEvent,
    DateTimeOffset? CommittedAt,
    bool WasReplayed,
    BrewSessionCancellationPreview? CancellationPreview = null
);
