namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record PreparedStartBrewSessionStep(
    string IdempotencyKey,
    string RequestHash,
    Guid BrewSessionId,
    Guid StepId,
    long ExpectedSessionConcurrencyVersion,
    long? ExpectedStepConcurrencyVersion,
    DateTimeOffset? OccurredAt,
    string? Notes
);
