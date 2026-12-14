namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionPlannedTargetsSummary(
    decimal? TargetVolumeMl,
    string? TargetVolumeBasis,
    decimal? TargetOgBrix,
    decimal? TargetFgBrix,
    decimal? TargetIbu,
    decimal? TargetColorEbc,
    decimal? TargetAbvPercent,
    decimal? EfficiencyPercent,
    string? EfficiencyBasis
);
