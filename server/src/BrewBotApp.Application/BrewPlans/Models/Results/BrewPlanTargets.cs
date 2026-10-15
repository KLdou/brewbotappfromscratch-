namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanTargets(
    decimal? TargetVolumeMl,
    string? TargetVolumeBasis,
    decimal? TargetOgBrix,
    decimal? TargetFgBrix,
    decimal? TargetAbvPercent,
    decimal? TargetIbu,
    decimal? TargetColorEbc,
    decimal? EfficiencyPercent,
    string? EfficiencyBasis
);
