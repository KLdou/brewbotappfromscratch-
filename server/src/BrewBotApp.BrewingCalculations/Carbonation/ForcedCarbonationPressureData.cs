using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Carbonation;

public sealed record ForcedCarbonationPressureData(
    CalculatedMetric<decimal> PressureBar,
    CalculatedMetric<decimal> PressurePsi,
    CalculatedMetric<decimal> PressureKpa,
    CalculatedMetric<decimal> AltitudeCompensationBar
);
