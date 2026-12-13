namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionProgress(
    Guid BrewSessionId,
    Guid BrewPlanId,
    Guid PlanRevisionId,
    string? SessionName,
    string FrozenPlanNameSnapshot,
    string Status,
    long SessionConcurrencyVersion,
    DateTimeOffset StartedAt,
    DateTimeOffset AsOf,
    int TotalStepCount,
    int CompletedStepCount,
    int ActiveStepCount,
    int PendingStepCount,
    int SkippedStepCount,
    int CancelledStepCount,
    IReadOnlyList<BrewSessionStepProgressItem> CurrentSteps,
    IReadOnlyList<BrewSessionStepProgressItem> NextSteps,
    IReadOnlyList<BrewSessionStepProgressItem> Steps
);
