namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record PreparedCorrectBrewSessionStepTiming(
    string IdempotencyKey,
    string RequestHash,
    Guid BrewSessionId,
    Guid StepId,
    long ExpectedSessionConcurrencyVersion,
    long? ExpectedStepConcurrencyVersion,
    BrewSessionFieldPatch<DateTimeOffset> ActualStartAt,
    BrewSessionFieldPatch<DateTimeOffset> ActualEndAt,
    string? Reason
);
