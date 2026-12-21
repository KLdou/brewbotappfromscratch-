namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionBoilStepSnapshot(
    Guid StepId,
    long ConcurrencyVersion,
    string Kind,
    string NameSnapshot,
    string Status,
    DateTimeOffset? ActualStartAt,
    DateTimeOffset? ActualEndAt
);
