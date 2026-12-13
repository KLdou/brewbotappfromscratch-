namespace BrewBotApp.Application.BrewSessions.Models.Queries;

public sealed record BrewSessionProgressQuery(
    Guid BrewSessionId,
    DateTimeOffset? AsOf = null,
    bool IncludeArchived = false
);
