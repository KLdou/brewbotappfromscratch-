namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionTimelineEvent(
    Guid EventId,
    Guid OperationId,
    string Kind,
    DateTimeOffset? OccurredAt,
    string Description,
    Guid? StepId,
    Guid? UsageId,
    Guid? MeasurementId,
    string? MetadataJson,
    DateTimeOffset CreatedAt
);
