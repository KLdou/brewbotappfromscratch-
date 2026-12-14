namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionForecastAssumption(
    string Key,
    string Value,
    string Source,
    string? Notes = null
);
