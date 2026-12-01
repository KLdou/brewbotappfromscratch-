using System.Collections.Generic;
using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Water;

public sealed record WaterStyleEvaluationData(
    WaterSourceStatus SourceStatus,
    IReadOnlyList<IonEvaluationItem> Ions,
    CalculatedMetric<decimal> SulfateToChlorideRatio,
    ChlorideSulfatePreference? TargetPreference,
    ChlorideSulfateBalanceStatus BalanceStatus,
    bool AllTargetedIonsInRange
);
