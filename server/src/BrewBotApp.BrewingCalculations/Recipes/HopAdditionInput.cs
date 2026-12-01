using System;

namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record HopAdditionInput(
    string Id,
    string Name,
    decimal MassG,
    decimal? AlphaAcidPercent,
    TimeSpan BoilTime,
    HopForm? HopForm = null,
    decimal? CustomUtilizationMultiplier = null,
    TimeSpan? WhirlpoolTime = null,
    decimal? WhirlpoolTemperatureC = null
);
