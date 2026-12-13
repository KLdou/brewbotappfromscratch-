namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record CompleteBrewSessionStepCommand(
    string IdempotencyKey,
    Guid BrewSessionId,
    Guid StepId,
    long ExpectedSessionConcurrencyVersion,
    long? ExpectedStepConcurrencyVersion = null,
    DateTimeOffset? OccurredAt = null,
    DateTimeOffset? ActualStartAt = null,
    string? Notes = null
);
