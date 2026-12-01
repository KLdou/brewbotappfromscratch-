using System;

namespace BrewBotApp.BrewingCalculations.Volumes;

public sealed record HeatingRateObservation(
    string? ObservationId = null,
    decimal? HeatingRateCPerSecond = null,
    decimal? StartTempC = null,
    decimal? TargetTempC = null,
    TimeSpan? Duration = null,
    bool IsValid = true
);
