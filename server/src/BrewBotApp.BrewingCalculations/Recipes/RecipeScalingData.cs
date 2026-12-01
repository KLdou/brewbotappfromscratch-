using System.Collections.Generic;
using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record RecipeScalingData(
    CalculatedMetric<decimal> VolumeScaleFactor,
    CalculatedMetric<decimal> MashEfficiencyScaleFactor,
    IReadOnlyList<ScaledFermentableResult> Fermentables,
    IReadOnlyList<ScaledHopResult> HopAdditions,
    IReadOnlyList<ScaledAdditionResult> OtherAdditions
);
