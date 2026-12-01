using System.Collections.Generic;
using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record RecipeSummaryRequest(
    decimal TargetVolumeMl,
    IReadOnlyList<FermentableInput> Fermentables,
    IReadOnlyList<HopAdditionInput> HopAdditions,
    decimal? EfficiencyPercent = null,
    EfficiencyBasis EfficiencyBasis = EfficiencyBasis.IntoFermenter,
    AssumptionSource EfficiencySource = AssumptionSource.ExplicitInput,
    decimal? KettleLossMl = null,
    decimal? BoilGravitySg = null,
    decimal? BoilGravityBrix = null,
    decimal? PreBoilVolumeMl = null,
    decimal? YeastApparentAttenuationPercent = null,
    decimal? MeasuredFinalGravitySg = null,
    decimal? MeasuredFinalGravityBrix = null,
    IbuMethod IbuMethod = IbuMethod.Tinseth
);
