using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Water;

public sealed record MashPhCorrectionData(
    MashPhCorrectionDirection Direction,
    CalculatedMetric<decimal> RequiredPhShift,
    CalculatedMetric<decimal> TotalGrainBufferingMeqPerPh,
    CalculatedMetric<decimal> RequiredMilliequivalents,
    CalculatedMetric<decimal> RequiredAcidVolumeMl,
    CalculatedMetric<decimal> RequiredAcidMassG,
    CalculatedMetric<decimal> RequiredSaltMassG,
    CalculatedMetric<decimal> AddedCaPpm,
    CalculatedMetric<decimal> AddedNaPpm,
    CalculatedMetric<decimal> AddedClPpm,
    CalculatedMetric<decimal> AddedSo4Ppm
);
