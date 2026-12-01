namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionFrozenPlanReference(
    Guid BrewPlanId,
    Guid PlanRevisionId,
    int RevisionNumber,
    string NameSnapshot
);
