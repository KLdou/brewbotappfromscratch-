namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionSummary(
    Guid BrewSessionId,
    Guid BrewPlanId,
    Guid PlanRevisionId,
    string? Name,
    string Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? CancelledAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ArchivedAt
);
