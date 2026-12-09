namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record BrewPlanTargetsInput(
    decimal? TargetVolumeMl = null,
    string? TargetVolumeBasis = null,
    decimal? TargetOgBrix = null,
    decimal? TargetFgBrix = null,
    decimal? TargetAbvPercent = null,
    decimal? TargetIbu = null,
    decimal? TargetColorEbc = null,
    decimal? EfficiencyPercent = null,
    string? EfficiencyBasis = null
);
