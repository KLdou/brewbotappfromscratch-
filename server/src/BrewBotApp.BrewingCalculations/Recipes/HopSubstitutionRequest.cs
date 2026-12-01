using System;

namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record HopSubstitutionRequest(
    decimal OriginalMassG,
    decimal? OriginalAlphaAcidPercent,
    decimal? ReplacementAlphaAcidPercent,
    TimeSpan? OriginalBoilTime = null,
    TimeSpan? ReplacementBoilTime = null,
    HopForm? OriginalHopForm = null,
    HopForm? ReplacementHopForm = null,
    decimal? OriginalCustomUtilizationMultiplier = null,
    decimal? ReplacementCustomUtilizationMultiplier = null,
    decimal? BatchVolumeMl = null,
    decimal? BoilGravitySg = null
);
