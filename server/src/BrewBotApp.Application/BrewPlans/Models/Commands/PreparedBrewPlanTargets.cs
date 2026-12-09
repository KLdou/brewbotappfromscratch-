namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record PreparedBrewPlanTargets(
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
