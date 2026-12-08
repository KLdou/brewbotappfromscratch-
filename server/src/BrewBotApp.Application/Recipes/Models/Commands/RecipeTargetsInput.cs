namespace BrewBotApp.Application.Recipes.Models.Commands;

public sealed record RecipeTargetsInput(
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
