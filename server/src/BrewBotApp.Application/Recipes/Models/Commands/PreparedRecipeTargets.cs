namespace BrewBotApp.Application.Recipes.Models.Commands;

public sealed record PreparedRecipeTargets(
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
