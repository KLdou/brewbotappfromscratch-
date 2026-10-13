namespace BrewBotApp.Application.Recipes.Models.Results;

public sealed record RecipeTargets(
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
