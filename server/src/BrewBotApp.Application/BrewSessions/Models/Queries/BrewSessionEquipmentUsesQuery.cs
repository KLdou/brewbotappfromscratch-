namespace BrewBotApp.Application.BrewSessions.Models.Queries;

public sealed record BrewSessionEquipmentUsesQuery(
    Guid BrewSessionId,
    bool ActiveOnly = false,
    bool IncludeArchivedSession = false
);
