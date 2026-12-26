namespace BrewBotApp.Application.BrewSessions.Models.Queries;

public sealed record BrewSessionActualForecastQuery(
    Guid BrewSessionId,
    decimal? EfficiencyPercentOverride = null,
    string? EfficiencyBasisOverride = null,
    decimal? KettleLossMlOverride = null,
    string? IbuMethod = null,
    bool IncludeArchived = false,
    decimal? PreBoilVolumeMl = null,
    decimal? BoilGravitySg = null,
    decimal? BoilGravityBrix = null,
    decimal? YeastApparentAttenuationPercent = null
);
