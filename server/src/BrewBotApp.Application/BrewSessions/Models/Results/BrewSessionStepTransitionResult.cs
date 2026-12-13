namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionStepTransitionResult(
    Guid OperationId,
    Guid BrewSessionId,
    string SessionStatus,
    long SessionConcurrencyVersion,
    BrewSessionStepProgressItem UpdatedStep,
    BrewSessionStepProgressItem? StartedNextStep,
    IReadOnlyList<BrewSessionStepProgressItem> Steps,
    IReadOnlyList<BrewSessionEventSummary> Events,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
