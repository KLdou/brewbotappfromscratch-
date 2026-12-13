namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record PreparedCompleteBrewSessionStep(
    string IdempotencyKey,
    string RequestHash,
    Guid BrewSessionId,
    Guid StepId,
    long ExpectedSessionConcurrencyVersion,
    long? ExpectedStepConcurrencyVersion,
    DateTimeOffset? OccurredAt,
    DateTimeOffset? ActualStartAt,
    string? Notes
);
