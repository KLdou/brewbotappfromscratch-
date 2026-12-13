namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionEventSummary(
    Guid EventId,
    Guid OperationId,
    string Kind,
    DateTimeOffset? OccurredAt,
    string Description,
    Guid? StepId,
    DateTimeOffset CreatedAt
);
