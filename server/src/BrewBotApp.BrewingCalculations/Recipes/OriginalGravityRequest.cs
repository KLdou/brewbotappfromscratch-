using System.Collections.Generic;
using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record OriginalGravityRequest(
    decimal TargetVolumeMl,
    IReadOnlyList<FermentableInput> Fermentables,
    decimal? EfficiencyPercent = null,
    EfficiencyBasis EfficiencyBasis = EfficiencyBasis.IntoFermenter,
    AssumptionSource EfficiencySource = AssumptionSource.ExplicitInput,
    decimal? KettleLossMl = null
);
