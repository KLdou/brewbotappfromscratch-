namespace BrewBotApp.Application.BrewSessions.Models.Queries;

public sealed record BrewSessionTimelineQuery(
    Guid BrewSessionId,
    IReadOnlyList<string>? EventKinds = null,
    Guid? UsageId = null,
    Guid? StepId = null,
    bool IncludeVoidedUsages = true,
    bool IncludeArchived = false,
    int Offset = 0,
    int Limit = 50
);
