namespace BrewBotApp.Application.BrewSessions.Models.Queries;

public sealed record BrewSessionPackagingQuery(
    Guid BrewSessionId,
    bool IncludeArchivedSession = false
);
