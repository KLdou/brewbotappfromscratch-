using System;
using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.MashAndBoil;

public sealed record WortGravityAdjustmentData(
    WortAdjustmentAction Action,
    CalculatedMetric<decimal> CurrentExtractMassG,
    CalculatedMetric<decimal> ResultingVolumeMl,
    CalculatedMetric<decimal> ResultingVolumeAfterBoilOffMl,
    CalculatedMetric<decimal> ResultingVolumeAfterExtractAdditionMl,
    CalculatedMetric<decimal> ResultingGravitySg,
    CalculatedMetric<decimal> ResultingGravityBrix,
    CalculatedMetric<decimal> ResultingGravityPlato,
    CalculatedMetric<decimal> RequiredDilutionWaterMl,
    CalculatedMetric<decimal> RequiredBoilOffMl,
    CalculatedMetric<decimal> RequiredBoilSeconds,
    TimeSpan? RequiredBoilDuration,
    CalculatedMetric<decimal> RequiredExtractAdditionG
);
