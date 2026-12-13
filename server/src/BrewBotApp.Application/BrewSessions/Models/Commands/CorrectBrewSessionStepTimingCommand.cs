namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record CorrectBrewSessionStepTimingCommand(
    string IdempotencyKey,
    Guid BrewSessionId,
    Guid StepId,
    long ExpectedSessionConcurrencyVersion,
    long? ExpectedStepConcurrencyVersion = null,
    BrewSessionFieldPatch<DateTimeOffset> ActualStartAt = default,
    BrewSessionFieldPatch<DateTimeOffset> ActualEndAt = default,
    string? Reason = null
);
