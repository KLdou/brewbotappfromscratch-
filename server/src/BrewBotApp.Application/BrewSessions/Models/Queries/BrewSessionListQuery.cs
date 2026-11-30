namespace BrewBotApp.Application.BrewSessions.Models.Queries;

public sealed record BrewSessionListQuery(
    Guid? BrewPlanId = null,
    IReadOnlyList<string>? Statuses = null,
    bool IncludeArchived = false,
    int Offset = 0,
    int Limit = 50
);
