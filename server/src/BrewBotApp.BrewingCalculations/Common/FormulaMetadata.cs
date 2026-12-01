namespace BrewBotApp.BrewingCalculations.Common;

public sealed record FormulaMetadata(
    string FormulaKey,
    string FormulaVersion,
    string ReferenceSource,
    string? ScopeDescription = null
);
