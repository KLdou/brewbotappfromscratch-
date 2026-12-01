using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record ScaledAdditionResult(
    string Id,
    string Name,
    decimal OriginalQuantity,
    CalculatedMetric<decimal> ScaledQuantity,
    string Unit
);
