using System.Collections.Generic;

namespace BrewBotApp.BrewingCalculations.Volumes;

public sealed record EquipmentPerformanceEstimateRequest(
    IReadOnlyList<HeatingRateObservation>? HeatingObservations = null,
    IReadOnlyList<BoilOffObservation>? BoilOffObservations = null,
    int SampleWindowSize = 5
);
