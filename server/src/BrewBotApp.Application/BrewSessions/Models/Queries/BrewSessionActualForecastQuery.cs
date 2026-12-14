namespace BrewBotApp.Application.BrewSessions.Models.Queries;

public sealed record BrewSessionActualForecastQuery(
    Guid BrewSessionId,
    decimal? EfficiencyPercentOverride = null,
    string? EfficiencyBasisOverride = null,
    decimal? KettleLossMlOverride = null,
    string? IbuMethod = null,
    bool IncludeArchived = false
);
