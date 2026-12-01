using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Carbonation;

public sealed record PrimingSugarData(
    PrimerType PrimerType,
    CalculatedMetric<decimal> ResidualCo2Volumes,
    CalculatedMetric<decimal> RequiredAdditionalCo2Volumes,
    CalculatedMetric<decimal> RequiredCo2MassG,
    CalculatedMetric<decimal> RequiredPrimerMassG,
    CalculatedMetric<decimal> PrimerDoseGPerLiter
);
