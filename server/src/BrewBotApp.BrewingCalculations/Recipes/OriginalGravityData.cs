using System.Collections.Generic;
using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record OriginalGravityData(
    CalculatedMetric<decimal> OriginalGravitySg,
    CalculatedMetric<decimal> OriginalGravityBrix,
    CalculatedMetric<decimal> OriginalGravityPlato,
    CalculatedMetric<decimal> TotalExtractG,
    EfficiencyBasis EfficiencyBasis,
    AssumptionSource EfficiencySource,
    IReadOnlyList<string> ExcludedFermentableIds
);
