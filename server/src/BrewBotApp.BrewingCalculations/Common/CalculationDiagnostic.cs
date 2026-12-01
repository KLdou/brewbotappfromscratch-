using System.Collections.Generic;

namespace BrewBotApp.BrewingCalculations.Common;

public sealed record CalculationDiagnostic(
    string Code,
    DiagnosticSeverity Severity,
    string Field,
    string Message,
    string? TargetId = null,
    string? ClarificationHint = null,
    IReadOnlyList<string>? AllowedValues = null,
    string? RecommendedQuestion = null
);
