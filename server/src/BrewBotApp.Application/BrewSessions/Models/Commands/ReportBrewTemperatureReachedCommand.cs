namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record ReportBrewTemperatureReachedCommand(
    string IdempotencyKey,
    Guid BrewSessionId,
    Guid StepId,
    long ExpectedSessionConcurrencyVersion,
    long? ExpectedStepConcurrencyVersion = null,
    DateTimeOffset? ReachedAt = null,
    decimal? ReportedTemperatureC = null,
    bool AutoStartNextStep = true,
    string? Notes = null
);
