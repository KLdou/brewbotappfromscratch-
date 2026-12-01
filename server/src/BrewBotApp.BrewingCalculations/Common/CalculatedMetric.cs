namespace BrewBotApp.BrewingCalculations.Common;

public sealed record CalculatedMetric<T>(
    T? Value,
    MetricStatus Status,
    string Unit,
    FormulaMetadata? Formula = null,
    string? CompletenessNote = null
)
    where T : struct;
