using System;

namespace BrewBotApp.BrewingCalculations.Volumes;

public sealed record BoilOffObservation(
    string? ObservationId = null,
    decimal? BoilOffMlPerHour = null,
    decimal? PreBoilMl = null,
    decimal? PostBoilHotMl = null,
    TimeSpan? BoilDuration = null,
    bool IsValid = true
);
