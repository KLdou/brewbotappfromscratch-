namespace BrewBotApp.Application.BrewSessions.Models.Queries;

public sealed record BrewSessionDetailsQuery(Guid BrewSessionId, bool IncludeArchived = false);
