using System.Globalization;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using static BrewBotApp.Application.Tests.BrewMeasurements.BrewActualResultTestData;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewActualResultCalculatorTests
{
    [Fact]
    public void Empty_facts_succeed_with_empty_metrics_unknown_efficiency_and_expected_missing_codes()
    {
        var calc = CreateRealCalculator();
        var facts = new BrewActualResultFacts(UserId, SessionId, [], null, []);

        var result = calc.Calculate(facts);

        Assert.True(result.IsSuccess);
        var snap = Assert.IsType<BrewActualResultSnapshot>(result.Value);
        Assert.Equal("1.0.0", snap.EngineVersion);
        Assert.Null(snap.EffectiveEfficiencyPercent);
        Assert.Null(snap.EffectiveEfficiencyBasis);
        Assert.Equal("Unknown", snap.EfficiencySource);
        Assert.Null(snap.PredictedIntoFermenterMl);
        Assert.Null(snap.ColorEbc);
        Assert.Null(snap.PreBoilMl);
        Assert.Null(snap.PostBoilMl);
        Assert.Null(snap.IntoFermenterMl);
        Assert.Null(snap.PackagedMl);
        Assert.Null(snap.OgBrix);
        Assert.Null(snap.FgBrix);
        Assert.Null(snap.AbvPercent);
        Assert.Null(snap.AbvMethod);
        Assert.Null(snap.AbvFormulaVersion);
        Assert.Null(snap.Ibu);
        Assert.Null(snap.IbuMethod);
        Assert.Null(snap.IbuFormulaVersion);
        Assert.Null(snap.BoilStepId);
        Assert.Null(snap.BoilStepVersion);
        Assert.Null(snap.BoilStepStatus);
        Assert.Null(snap.BoilStartedAt);
        Assert.Null(snap.BoilEndedAt);
        Assert.Empty(snap.MeasurementInputs);
        Assert.Empty(snap.UsageInputs);

        Assert.Equal(
            [
                "BOIL_STEP_MISSING",
                "FG_MISSING",
                "INTO_FERMENTER_VOLUME_MISSING",
                "OG_MISSING",
                "PACKAGED_VOLUME_MISSING",
                "POST_BOIL_VOLUME_MISSING",
                "PRE_BOIL_GRAVITY_MISSING",
                "PRE_BOIL_VOLUME_MISSING",
            ],
            snap.MissingInputCodes
        );
    }

    [Fact]
    public void Complete_facts_produce_zero_missing_codes_and_are_invariant_to_input_order_repetition_mutation_and_culture()
    {
        var calc = CreateRealCalculator();
        var selections = new List<BrewActualResultSelection>
        {
            HydrometerSelection("OG", 1.050m, "PostBoil", "BeforeAlcohol"),
            HydrometerSelection("FG", 1.010m, "Fermentation", "AlcoholPresent"),
            HydrometerSelection("PreBoilGravity", 1.050m, "PreBoil", "BeforeAlcohol"),
            VolumeSelection("PreBoilVolume", 25000m, "ml", "PreBoil"),
            VolumeSelection("PostBoilVolume", 20000m, "ml", "PostBoil"),
            VolumeSelection("IntoFermenterVolume", 19000m, "ml", "IntoFermenter"),
            VolumeSelection("PackagedVolume", 18000m, "ml", "Packaging"),
        };
        var usages = new List<BrewActualResultUsage>
        {
            HopUsage("Magnum", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30)),
        };

        var factsA = new BrewActualResultFacts(
            UserId,
            SessionId,
            selections,
            CompletedBoilStep(),
            usages
        );
        var resA1 = calc.Calculate(factsA);
        var resA2 = calc.Calculate(factsA);

        Assert.True(resA1.IsSuccess);
        Assert.True(resA2.IsSuccess);
        var snap1 = resA1.Value!;
        var snap2 = resA2.Value!;

        Assert.Empty(snap1.MissingInputCodes);
        Assert.Equal(5.32m, snap1.AbvPercent);
        Assert.Equal("asbc_balling_abv", snap1.AbvMethod);
        Assert.Equal("1.0.0", snap1.AbvFormulaVersion);
        Assert.Equal(41.52m, snap1.Ibu);
        Assert.Equal("tinseth_ibu", snap1.IbuMethod);
        Assert.Equal("1.0.0", snap1.IbuFormulaVersion);

        // Reversed input collections and different culture produce identical snapshot
        var reversedFacts = new BrewActualResultFacts(
            UserId,
            SessionId,
            selections.AsEnumerable().Reverse().ToList(),
            CompletedBoilStep(),
            usages.AsEnumerable().Reverse().ToList()
        );
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            var resReversed = calc.Calculate(reversedFacts);
            Assert.True(resReversed.IsSuccess);
            var snapRev = resReversed.Value!;

            Assert.Equal(snap1.AbvPercent, snapRev.AbvPercent);
            Assert.Equal(snap1.Ibu, snapRev.Ibu);
            Assert.Equal(snap1.MissingInputCodes, snapRev.MissingInputCodes);
            Assert.Equal(snap1.MeasurementInputs, snapRev.MeasurementInputs);
            Assert.Equal(snap1.UsageInputs, snapRev.UsageInputs);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }

        // Mutating caller input collections after Calculate does not affect returned snapshot
        selections.Clear();
        usages.Clear();
        Assert.Equal(7, snap1.MeasurementInputs.Count);
        Assert.Single(snap1.UsageInputs);
        Assert.Equal(snap1.MeasurementInputs, snap2.MeasurementInputs);
    }

    [Fact]
    public void Abv_and_ibu_are_evaluated_independently()
    {
        var calc = CreateRealCalculator();

        // Valid ABV without boil step / IBU
        var abvOnlyFacts = new BrewActualResultFacts(
            UserId,
            SessionId,
            [
                HydrometerSelection("OG", 1.050m, "PostBoil", "BeforeAlcohol"),
                HydrometerSelection("FG", 1.010m, "Fermentation", "AlcoholPresent"),
            ],
            null,
            []
        );
        var abvOnly = calc.Calculate(abvOnlyFacts);
        Assert.True(abvOnly.IsSuccess);
        Assert.Equal(5.32m, abvOnly.Value!.AbvPercent);
        Assert.Null(abvOnly.Value.Ibu);
        Assert.Null(abvOnly.Value.IbuMethod);
        Assert.Null(abvOnly.Value.IbuFormulaVersion);

        // Valid IBU without OG / FG / ABV
        var ibuOnlyFacts = new BrewActualResultFacts(
            UserId,
            SessionId,
            [
                HydrometerSelection("PreBoilGravity", 1.050m, "PreBoil", "BeforeAlcohol"),
                VolumeSelection("PostBoilVolume", 20000m, "ml", "PostBoil"),
            ],
            CompletedBoilStep(),
            [HopUsage("Magnum", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30))]
        );
        var ibuOnly = calc.Calculate(ibuOnlyFacts);
        Assert.True(ibuOnly.IsSuccess);
        Assert.Equal(41.52m, ibuOnly.Value!.Ibu);
        Assert.Null(ibuOnly.Value.AbvPercent);
        Assert.Null(ibuOnly.Value.AbvMethod);
        Assert.Null(ibuOnly.Value.AbvFormulaVersion);
    }
}
