namespace BrewBotApp.Application.BrewPlans.Models.Results;

public enum BrewPlanStyleMetricStatus
{
    Unknown,
    InRange,
    BelowRange,
    AboveRange,
}

public sealed record BrewPlanStyleMetricComparison(
    decimal? CalculatedValue,
    decimal? StyleMin,
    decimal? StyleMax,
    string Unit,
    BrewPlanStyleMetricStatus Status
);

public sealed record BrewPlanStyleComparison(
    BrewPlanStyleMetricComparison OgBrix,
    BrewPlanStyleMetricComparison FgBrix,
    BrewPlanStyleMetricComparison AbvPercent,
    BrewPlanStyleMetricComparison Ibu,
    BrewPlanStyleMetricComparison ColorEbc
);
