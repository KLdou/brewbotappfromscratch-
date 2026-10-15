namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanSessionReference(
    Guid SessionId,
    string Status,
    Guid PlanRevisionId,
    DateTimeOffset? ArchivedAt
);
