namespace BrewBotApp.BrewingCalculations.Common;

public sealed record CalculationAssumption(
    string ParameterName,
    string ValueDescription,
    AssumptionSource Source,
    string? Basis = null
);
