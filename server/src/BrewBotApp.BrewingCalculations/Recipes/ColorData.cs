using System.Collections.Generic;
using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record ColorData(
    CalculatedMetric<decimal> Mcu,
    CalculatedMetric<decimal> Srm,
    CalculatedMetric<decimal> Ebc,
    IReadOnlyList<string> ExcludedFermentableIds
);
