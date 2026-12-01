namespace BrewBotApp.BrewingCalculations.Common;

public static class CalculatedMetricFactory
{
    public static CalculatedMetric<T> Calculated<T>(
        T value,
        string unit,
        FormulaMetadata? formula = null
    )
        where T : struct
    {
        return new CalculatedMetric<T>(value, MetricStatus.Calculated, unit, formula, null);
    }

    public static CalculatedMetric<T> Partial<T>(
        T value,
        string unit,
        string completenessNote,
        FormulaMetadata? formula = null
    )
        where T : struct
    {
        return new CalculatedMetric<T>(
            value,
            MetricStatus.Partial,
            unit,
            formula,
            completenessNote
        );
    }

    public static CalculatedMetric<T> Unavailable<T>(
        string unit,
        string? completenessNote = null,
        FormulaMetadata? formula = null
    )
        where T : struct
    {
        return new CalculatedMetric<T>(
            null,
            MetricStatus.Unavailable,
            unit,
            formula,
            completenessNote
        );
    }
}
