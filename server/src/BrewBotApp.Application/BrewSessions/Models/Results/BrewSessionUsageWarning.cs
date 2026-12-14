namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionUsageWarning(string Code, string Message, Guid? EntityId = null);
