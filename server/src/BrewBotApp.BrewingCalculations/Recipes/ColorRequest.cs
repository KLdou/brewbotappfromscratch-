using System.Collections.Generic;

namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record ColorRequest(
    decimal BatchVolumeMl,
    IReadOnlyList<FermentableInput> Fermentables
);
