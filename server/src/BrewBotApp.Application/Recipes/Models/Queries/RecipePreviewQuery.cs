using BrewBotApp.Application.Recipes.Models.Commands;
using BrewBotApp.BrewingCalculations.Recipes;

namespace BrewBotApp.Application.Recipes.Models.Queries;

public sealed record RecipePreviewQuery(
    IReadOnlyList<RecipeIngredientInput> Ingredients,
    string? Name = null,
    Guid? BeerStyleId = null,
    bool IncludeInactiveStyle = false,
    RecipeTargetsInput? Targets = null,
    Guid? CalculationPolicyId = null,
    IReadOnlyList<RecipeStepInput>? Steps = null,
    decimal? KettleLossMl = null,
    decimal? PreBoilVolumeMl = null,
    decimal? BoilGravitySg = null,
    decimal? BoilGravityBrix = null,
    decimal? YeastApparentAttenuationPercent = null,
    IbuMethod IbuMethod = IbuMethod.Tinseth
);
