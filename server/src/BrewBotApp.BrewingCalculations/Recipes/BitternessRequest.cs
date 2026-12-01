using System.Collections.Generic;

namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record BitternessRequest(
    decimal BatchVolumeMl,
    IReadOnlyList<HopAdditionInput> HopAdditions,
    decimal? BoilGravitySg = null,
    decimal? BoilGravityBrix = null,
    IbuMethod IbuMethod = IbuMethod.Tinseth
);
