using System.Collections.Generic;
using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record BatchRecalculationData(
    CalculatedMetric<decimal> TargetOgSg,
    CalculatedMetric<decimal> TargetOgBrix,
    CalculatedMetric<decimal> TotalExtractG,
    CalculatedMetric<decimal> PredictedIntoFermenterMl,
    CalculatedMetric<decimal> PredictedPostBoilMl,
    CalculatedMetric<decimal> VolumeDeltaMl,
    CalculatedMetric<decimal> OgAtOriginalVolumeSg,
    CalculatedMetric<decimal> OgAtOriginalVolumeBrix,
    IReadOnlyList<string> ExcludedFermentableIds
);
