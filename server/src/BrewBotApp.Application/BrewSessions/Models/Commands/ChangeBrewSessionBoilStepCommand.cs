namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record ChangeBrewSessionBoilStepCommand(
    string IdempotencyKey,
    Guid BrewSessionId,
    long ExpectedSessionConcurrencyVersion,
    string Action,
    Guid StepId,
    long ExpectedStepConcurrencyVersion,
    string? ConfirmedPreviewHash = null
);
