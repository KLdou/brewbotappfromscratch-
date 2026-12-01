using System.Collections.Generic;

namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record RecipeScalingRequest(
    decimal OriginalVolumeMl,
    decimal TargetVolumeMl,
    IReadOnlyList<FermentableInput> Fermentables,
    IReadOnlyList<HopAdditionInput>? HopAdditions = null,
    IReadOnlyList<ScalableAdditionInput>? OtherAdditions = null,
    decimal? OriginalEfficiencyPercent = null,
    decimal? TargetEfficiencyPercent = null,
    EfficiencyBasis EfficiencyBasis = EfficiencyBasis.IntoFermenter,
    decimal? OriginalBoilGravitySg = null,
    decimal? TargetBoilGravitySg = null,
    decimal? OriginalPreBoilVolumeMl = null,
    decimal? TargetPreBoilVolumeMl = null,
    IbuMethod IbuMethod = IbuMethod.Tinseth
);
