using System.Collections.Generic;

namespace BrewBotApp.BrewingCalculations.Common;

public sealed record CalculationResult<TData>(
    CalculationStatus Status,
    TData? Data,
    IReadOnlyList<FormulaMetadata> FormulasUsed,
    IReadOnlyList<CalculationAssumption> Assumptions,
    IReadOnlyList<CalculationDiagnostic> Errors,
    IReadOnlyList<CalculationDiagnostic> MissingInputs,
    IReadOnlyList<CalculationDiagnostic> Warnings
);
