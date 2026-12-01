namespace BrewBotApp.BrewingCalculations.Water;

public sealed record IonEvaluationItem(
    string IonName,
    decimal? ActualPpm,
    IonRange? TargetRange,
    IonRangeStatus Status,
    decimal? DeltaFromRangePpm
);
