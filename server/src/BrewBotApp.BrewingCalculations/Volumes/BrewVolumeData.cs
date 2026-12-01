using System.Collections.Generic;
using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Volumes;

public sealed record BrewVolumeData(
    CalculatedMetric<decimal> TotalWaterMl,
    CalculatedMetric<decimal> MashWaterMl,
    CalculatedMetric<decimal> SpargeWaterMl,
    CalculatedMetric<decimal> MashTotalVolumeWithGrainMl,
    CalculatedMetric<decimal> GrainAbsorptionMl,
    CalculatedMetric<decimal> BoilOffMl,
    CalculatedMetric<decimal> PreBoilMl,
    CalculatedMetric<decimal> PostBoilHotMl,
    CalculatedMetric<decimal> PostBoilMl,
    CalculatedMetric<decimal> IntoFermenterMl,
    CalculatedMetric<decimal> PackagedMl,
    IReadOnlyList<EquipmentConstraintViolation> EquipmentViolations,
    HeatingTimeData? HeatingEstimate
);
