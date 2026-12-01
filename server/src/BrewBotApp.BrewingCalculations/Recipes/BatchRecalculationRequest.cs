using System.Collections.Generic;
using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record BatchRecalculationRequest(
    IReadOnlyList<FermentableInput> ActualFermentables,
    decimal? TargetOgSg = null,
    decimal? TargetOgBrix = null,
    decimal? OriginalTargetVolumeMl = null,
    decimal? EfficiencyPercent = null,
    EfficiencyBasis EfficiencyBasis = EfficiencyBasis.IntoFermenter,
    AssumptionSource EfficiencySource = AssumptionSource.ExplicitInput,
    decimal? KettleLossMl = null
);
