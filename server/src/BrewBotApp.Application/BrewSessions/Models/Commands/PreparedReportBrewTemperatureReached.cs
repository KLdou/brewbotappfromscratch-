namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record PreparedReportBrewTemperatureReached(
    string IdempotencyKey,
    string RequestHash,
    Guid BrewSessionId,
    Guid StepId,
    long ExpectedSessionConcurrencyVersion,
    long? ExpectedStepConcurrencyVersion,
    DateTimeOffset? ReachedAt,
    decimal? ReportedTemperatureC,
    bool AutoStartNextStep,
    string? Notes
);
