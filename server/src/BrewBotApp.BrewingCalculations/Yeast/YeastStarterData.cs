using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Yeast;

public sealed record YeastStarterData(
    CalculatedMetric<decimal> StarterExtractMassG,
    CalculatedMetric<decimal> RequiredDmeMassG,
    CalculatedMetric<decimal> InoculationRateBillionCellsPerGramExtract,
    CalculatedMetric<decimal> GrowthFactor,
    CalculatedMetric<decimal> NewCellsGrownBillion,
    CalculatedMetric<decimal> FinalCellsBillion,
    CalculatedMetric<decimal> SurplusOrDeficitCellsBillion,
    bool MeetsTarget
);
