using System.Collections.Generic;
using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record BitternessData(
    CalculatedMetric<decimal> TotalIbu,
    IReadOnlyList<HopBitternessContribution> Additions,
    IReadOnlyList<string> ExcludedHopIds
);
