using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using static BrewBotApp.Application.Tests.BrewMeasurements.BrewActualResultTestData;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewActualResultBitternessTests
{
    [Theory]
    [InlineData("WholeLeaf", 41.52)]
    [InlineData("whole", 41.52)]
    [InlineData("cone", 41.52)]
    [InlineData("LEAF", 41.52)]
    [InlineData("Plug", 42.35)]
    [InlineData("Pellet", 45.67)]
    [InlineData("PELLETS", 45.67)]
    public void Tinseth_matches_independent_values_for_all_7b_hop_forms(
        string hopForm,
        double expectedIbu
    )
    {
        var calc = CreateRealCalculator();
        var res = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection("PreBoilGravity", 1.050m, "PreBoil", "BeforeAlcohol"),
                    VolumeSelection("PostBoilVolume", 20000m, "ml", "PostBoil"),
                ],
                CompletedBoilStep(),
                [HopUsage("Magnum", 30m, "g", hopForm, 12m, BoilStartUtc.AddMinutes(30))]
            )
        );

        Assert.True(res.IsSuccess);
        Assert.Equal((decimal)expectedIbu, res.Value!.Ibu);
        Assert.Equal("tinseth_ibu", res.Value.IbuMethod);
        Assert.Equal("1.0.0", res.Value.IbuFormulaVersion);
    }

    [Fact]
    public void Four_whole_leaf_additions_sum_without_premature_rounding_to_111_08_and_handle_boil_end_change()
    {
        var calc = CreateRealCalculator();
        var usages = new[]
        {
            HopUsage("H1", 30m, "g", "WholeLeaf", 12m, BoilStartUtc), // 90 min
            HopUsage("H2", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30)), // 60 min
            HopUsage("H3", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(70)), // 20 min
            HopUsage("H4", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(90)), // 0 min
        };

        var res = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection("PreBoilGravity", 1.050m, "PreBoil", "BeforeAlcohol"),
                    VolumeSelection("PostBoilVolume", 20000m, "ml", "PostBoil"),
                ],
                CompletedBoilStep(),
                usages
            )
        );

        Assert.True(res.IsSuccess);
        Assert.Equal(111.08m, res.Value!.Ibu);
        Assert.Equal(4, res.Value.UsageInputs.Count);

        // Moving boil end from 11:30 to 11:40 turns 20 min addition into 30 min on recalculation while old snapshot stays immutable
        var single20 = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection("PreBoilGravity", 1.050m, "PreBoil", "BeforeAlcohol"),
                    VolumeSelection("PostBoilVolume", 20000m, "ml", "PostBoil"),
                ],
                CompletedBoilStep(BoilStartUtc, BoilEndUtc),
                [HopUsage("H3", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(70))]
            )
        );
        var single30 = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection("PreBoilGravity", 1.050m, "PreBoil", "BeforeAlcohol"),
                    VolumeSelection("PostBoilVolume", 20000m, "ml", "PostBoil"),
                ],
                CompletedBoilStep(BoilStartUtc, BoilEndUtc.AddMinutes(10)),
                [HopUsage("H3", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(70))]
            )
        );
        Assert.True(single20.IsSuccess);
        Assert.True(single30.IsSuccess);
        Assert.True(single30.Value!.Ibu > single20.Value!.Ibu);
    }

    [Fact]
    public void Distinct_pre_boil_refractometer_gravity_is_passed_as_brix_only_and_independent_of_og()
    {
        var measCalc = new MeasurementCorrectionCalculator();
        var corrSvc = new BrewMeasurementCorrectionService(
            measCalc,
            new UnitConversionCalculator()
        );
        var recorder = new RecordingRecipeCalculator(new BrewRecipeAndBatchCalculator());
        var calc = new BrewActualResultCalculator(corrSvc, measCalc, recorder);

        var res = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection("OG", 1.050m, "PostBoil", "BeforeAlcohol"),
                    HydrometerSelection("FG", 1.010m, "Fermentation", "AlcoholPresent"),
                    RefractometerSelection(
                        "PreBoilGravity",
                        13.00m,
                        "PreBoil",
                        "BeforeAlcohol",
                        1.04m
                    ),
                    VolumeSelection("PostBoilVolume", 20000m, "ml", "PostBoil"),
                ],
                CompletedBoilStep(),
                [HopUsage("Magnum", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30))]
            )
        );

        Assert.True(res.IsSuccess);
        Assert.Equal(5.32m, res.Value!.AbvPercent);
        Assert.Equal(41.34m, res.Value.Ibu);

        var req = Assert.Single(recorder.BitternessRequests);
        Assert.Equal(12.500m, req.BoilGravityBrix);
        Assert.Null(req.BoilGravitySg);
        Assert.Equal(20000m, req.BatchVolumeMl);

        // Changing OG leaves IBU and PreBoilGravity correction unchanged
        var changedOg = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection("OG", 1.070m, "PostBoil", "BeforeAlcohol"),
                    HydrometerSelection("FG", 1.010m, "Fermentation", "AlcoholPresent"),
                    RefractometerSelection(
                        "PreBoilGravity",
                        13.00m,
                        "PreBoil",
                        "BeforeAlcohol",
                        1.04m
                    ),
                    VolumeSelection("PostBoilVolume", 20000m, "ml", "PostBoil"),
                ],
                CompletedBoilStep(),
                [HopUsage("Magnum", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30))]
            )
        );
        Assert.True(changedOg.IsSuccess);
        Assert.Equal(41.34m, changedOg.Value!.Ibu);
        Assert.NotEqual(5.32m, changedOg.Value.AbvPercent);

        // Clearing PreBoilGravity removes IBU while preserving ABV
        var noPreBoil = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection("OG", 1.050m, "PostBoil", "BeforeAlcohol"),
                    HydrometerSelection("FG", 1.010m, "Fermentation", "AlcoholPresent"),
                    VolumeSelection("PostBoilVolume", 20000m, "ml", "PostBoil"),
                ],
                CompletedBoilStep(),
                [HopUsage("Magnum", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30))]
            )
        );
        Assert.True(noPreBoil.IsSuccess);
        Assert.Null(noPreBoil.Value!.Ibu);
        Assert.Equal(5.32m, noPreBoil.Value.AbvPercent);
        Assert.Contains("PRE_BOIL_GRAVITY_MISSING", noPreBoil.Value.MissingInputCodes);
    }

    [Fact]
    public void Zero_minute_and_zero_aa_yield_zero_ibu_only_when_all_mandatory_inputs_are_known()
    {
        var calc = CreateRealCalculator();

        // Valid 0 min flameout with known AA, form, PreBoilGravity, PostBoilVolume > 0 -> 0 IBU
        var validZeroMin = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection("PreBoilGravity", 1.050m, "PreBoil", "BeforeAlcohol"),
                    VolumeSelection("PostBoilVolume", 20000m, "ml", "PostBoil"),
                ],
                CompletedBoilStep(),
                [HopUsage("Flameout", 30m, "g", "WholeLeaf", 12m, BoilEndUtc)]
            )
        );
        Assert.True(validZeroMin.IsSuccess);
        Assert.Equal(0m, validZeroMin.Value!.Ibu);

        // Valid 0% AA at 60 min -> 0 IBU
        var validZeroAa = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection("PreBoilGravity", 1.050m, "PreBoil", "BeforeAlcohol"),
                    VolumeSelection("PostBoilVolume", 20000m, "ml", "PostBoil"),
                ],
                CompletedBoilStep(),
                [HopUsage("ZeroAa", 30m, "g", "WholeLeaf", 0m, BoilStartUtc.AddMinutes(30))]
            )
        );
        Assert.True(validZeroAa.IsSuccess);
        Assert.Equal(0m, validZeroAa.Value!.Ibu);

        // Flameout (0 min) with unknown AA -> MUST be null (blocked before library call!)
        var flameoutUnknownAa = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection("PreBoilGravity", 1.050m, "PreBoil", "BeforeAlcohol"),
                    VolumeSelection("PostBoilVolume", 20000m, "ml", "PostBoil"),
                ],
                CompletedBoilStep(),
                [HopUsage("FlameoutNoAa", 30m, "g", "WholeLeaf", null, BoilEndUtc)]
            )
        );
        Assert.True(flameoutUnknownAa.IsSuccess);
        Assert.Null(flameoutUnknownAa.Value!.Ibu);

        // Flameout (0 min) with unknown form -> MUST be null
        var flameoutUnknownForm = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection("PreBoilGravity", 1.050m, "PreBoil", "BeforeAlcohol"),
                    VolumeSelection("PostBoilVolume", 20000m, "ml", "PostBoil"),
                ],
                CompletedBoilStep(),
                [HopUsage("FlameoutNoForm", 30m, "g", "MysteryExtract", 12m, BoilEndUtc)]
            )
        );
        Assert.True(flameoutUnknownForm.IsSuccess);
        Assert.Null(flameoutUnknownForm.Value!.Ibu);

        // Flameout (0 min) with missing PreBoilGravity -> MUST be null
        var flameoutNoGravity = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [VolumeSelection("PostBoilVolume", 20000m, "ml", "PostBoil")],
                CompletedBoilStep(),
                [HopUsage("Flameout", 30m, "g", "WholeLeaf", 12m, BoilEndUtc)]
            )
        );
        Assert.True(flameoutNoGravity.IsSuccess);
        Assert.Null(flameoutNoGravity.Value!.Ibu);

        // Flameout (0 min) with 0 PostBoilVolume -> MUST be null
        var flameoutZeroVol = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection("PreBoilGravity", 1.050m, "PreBoil", "BeforeAlcohol"),
                    VolumeSelection("PostBoilVolume", 0m, "ml", "PostBoil"),
                ],
                CompletedBoilStep(),
                [HopUsage("Flameout", 30m, "g", "WholeLeaf", 12m, BoilEndUtc)]
            )
        );
        Assert.True(flameoutZeroVol.IsSuccess);
        Assert.Null(flameoutZeroVol.Value!.Ibu);
        Assert.Equal(0m, flameoutZeroVol.Value.PostBoilMl);
        Assert.Contains("POST_BOIL_VOLUME_NOT_POSITIVE", flameoutZeroVol.Value.MissingInputCodes);
    }

    [Fact]
    public void Boundaries_microsecond_offsets_conflicts_void_non_hop_and_provenance_are_handled_strictly()
    {
        var calc = CreateRealCalculator();
        var canonicalId = DeterministicGuid("canon-hop");
        var outsideBefore = HopUsage(
            "Before",
            30m,
            "g",
            "WholeLeaf",
            12m,
            BoilStartUtc.AddTicks(-10)
        ); // -1 µs
        var outsideAfter = HopUsage("After", 30m, "g", "WholeLeaf", 12m, BoilEndUtc.AddTicks(10)); // +1 µs
        var insideTz = HopUsage(
            "InsideTz",
            30m,
            "g",
            "WholeLeaf",
            12m,
            BoilStartUtc.AddMinutes(30).ToOffset(TimeSpan.FromHours(3)),
            canonicalAtUseId: canonicalId
        );
        var voidHop = HopUsage(
            "VoidHop",
            30m,
            "g",
            "WholeLeaf",
            12m,
            BoilStartUtc.AddMinutes(30),
            isVoid: true
        );
        var malt = HopUsage(
            "Pilsner",
            5000m,
            "g",
            null,
            null,
            BoilStartUtc.AddMinutes(10),
            ingredientKind: "Malt"
        );

        var res = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection("PreBoilGravity", 1.050m, "PreBoil", "BeforeAlcohol"),
                    VolumeSelection("PostBoilVolume", 20000m, "ml", "PostBoil"),
                ],
                CompletedBoilStep(),
                [outsideBefore, outsideAfter, insideTz, voidHop, malt]
            )
        );

        Assert.True(res.IsSuccess);
        Assert.Equal(41.52m, res.Value!.Ibu);
        var usageInput = Assert.Single(res.Value.UsageInputs);
        Assert.Equal(insideTz.UsageId, usageInput.UsageId);
        Assert.Equal(insideTz.RevisionId, usageInput.UsageRevisionId);
        Assert.Equal(canonicalId, usageInput.CanonicalAtCalculationId);
        Assert.Null(usageInput.IngredientReferenceId);
        Assert.Null(usageInput.EffectiveExtractAsIsPercent);
        Assert.Equal("Unknown", usageInput.EffectiveExtractAsIsPercentSource);
        Assert.Equal(12m, usageInput.EffectiveAlphaAcidPercent);
        Assert.Equal("Snapshot", usageInput.EffectiveAlphaAcidPercentSource);
        Assert.Null(usageInput.EffectiveColorEbc);
        Assert.Equal("Unknown", usageInput.EffectiveColorEbcSource);

        // Step-time conflict, missing OccurredAt, unknown IngredientKind -> require clarification with UsageId and block IBU
        var conflictHop = HopUsage(
            "Conflict",
            30m,
            "g",
            "WholeLeaf",
            12m,
            BoilStartUtc.AddMinutes(30),
            eventStepId: OtherStepId
        );
        var missingTimeHop = HopUsage("NoTime", 30m, "g", "WholeLeaf", null, null);
        var unknownKindUsage = HopUsage(
            "Mystery",
            30m,
            "g",
            "WholeLeaf",
            10m,
            BoilStartUtc.AddMinutes(30),
            ingredientKind: null
        );

        var ambiguous = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection("PreBoilGravity", 1.050m, "PreBoil", "BeforeAlcohol"),
                    VolumeSelection("PostBoilVolume", 20000m, "ml", "PostBoil"),
                ],
                CompletedBoilStep(),
                [insideTz, conflictHop, missingTimeHop, unknownKindUsage]
            )
        );
        Assert.True(ambiguous.IsSuccess);
        Assert.Null(ambiguous.Value!.Ibu);
        Assert.Contains(
            $"USAGE_BOIL_STEP_CONFLICT:{conflictHop.UsageId:D}",
            ambiguous.Value.MissingInputCodes
        );
        Assert.Contains(
            $"USAGE_OCCURRED_AT_MISSING:{missingTimeHop.UsageId:D}",
            ambiguous.Value.MissingInputCodes
        );
        Assert.Contains(
            $"USAGE_INGREDIENT_KIND_UNKNOWN:{unknownKindUsage.UsageId:D}",
            ambiguous.Value.MissingInputCodes
        );
        Assert.Equal(4, ambiguous.Value.UsageInputs.Count);
        var noTimeInput = ambiguous.Value.UsageInputs.Single(u =>
            u.UsageId == missingTimeHop.UsageId
        );
        Assert.Null(noTimeInput.EffectiveAlphaAcidPercent);
        Assert.Equal("Unknown", noTimeInput.EffectiveAlphaAcidPercentSource);
    }

    [Fact]
    public void Excluded_hops_partial_status_wrong_formula_and_non_completed_boil_steps_suppress_ibu()
    {
        var measCalc = new MeasurementCorrectionCalculator();
        var corrSvc = new BrewMeasurementCorrectionService(
            measCalc,
            new UnitConversionCalculator()
        );
        var realRecipe = new BrewRecipeAndBatchCalculator();
        var recorder = new RecordingRecipeCalculator(realRecipe);
        var calc = new BrewActualResultCalculator(corrSvc, measCalc, recorder);

        var validFacts = new BrewActualResultFacts(
            UserId,
            SessionId,
            [
                HydrometerSelection("PreBoilGravity", 1.050m, "PreBoil", "BeforeAlcohol"),
                VolumeSelection("PostBoilVolume", 20000m, "ml", "PostBoil"),
            ],
            CompletedBoilStep(),
            [HopUsage("Magnum", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30))]
        );

        // ExcludedHopIds non-empty even with numeric TotalIbu -> null IBU
        recorder.BitternessOverride = req =>
        {
            var real = realRecipe.CalculateBitterness(req);
            return real with { Data = real.Data! with { ExcludedHopIds = ["excluded-1"] } };
        };
        var excludedRes = calc.Calculate(validFacts);
        Assert.True(excludedRes.IsSuccess);
        Assert.Null(excludedRes.Value!.Ibu);

        // Partial, Unavailable, InvalidInput status -> null IBU
        foreach (
            var badStatus in new[]
            {
                CalculationStatus.Partial,
                CalculationStatus.Unavailable,
                CalculationStatus.InvalidInput,
            }
        )
        {
            recorder.BitternessOverride = req =>
            {
                var real = realRecipe.CalculateBitterness(req);
                return real with { Status = badStatus };
            };
            var statusRes = calc.Calculate(validFacts);
            Assert.True(statusRes.IsSuccess);
            Assert.Null(statusRes.Value!.Ibu);
        }

        // Foreign formula first in FormulasUsed, valid tinseth_ibu on TotalIbu -> ACCEPTED
        recorder.BitternessOverride = req =>
        {
            var real = realRecipe.CalculateBitterness(req);
            return real with
            {
                FormulasUsed =
                [
                    new FormulaMetadata("foreign_first_ibu", "9.9.9", "Foreign"),
                    .. real.FormulasUsed,
                ],
            };
        };
        var foreignOk = calc.Calculate(validFacts);
        Assert.True(foreignOk.IsSuccess);
        Assert.Equal(41.52m, foreignOk.Value!.Ibu);
        Assert.Equal("tinseth_ibu", foreignOk.Value.IbuMethod);

        // Wrong formula on TotalIbu metric -> REJECTED
        recorder.BitternessOverride = req =>
        {
            var real = realRecipe.CalculateBitterness(req);
            return real with
            {
                Data = real.Data! with
                {
                    TotalIbu = real.Data.TotalIbu with
                    {
                        Formula = new FormulaMetadata("rager_ibu", "1.0.0", "Rager"),
                    },
                },
            };
        };
        var wrongFormulaRes = calc.Calculate(validFacts);
        Assert.True(wrongFormulaRes.IsSuccess);
        Assert.Null(wrongFormulaRes.Value!.Ibu);

        // Boil step statuses Pending, Active, Skipped, Cancelled and equal bounds preserve snapshot without IBU
        recorder.BitternessOverride = null;
        foreach (var status in new[] { "Pending", "Active", "Skipped", "Cancelled" })
        {
            var r = calc.Calculate(
                validFacts with
                {
                    BoilStep = CompletedBoilStep(status: status),
                }
            );
            Assert.True(r.IsSuccess);
            Assert.Equal(status, r.Value!.BoilStepStatus);
            Assert.Null(r.Value.Ibu);
            Assert.Contains("BOIL_STEP_NOT_COMPLETED", r.Value.MissingInputCodes);
        }

        var equalBounds = calc.Calculate(
            validFacts with
            {
                BoilStep = CompletedBoilStep(BoilEndUtc, BoilEndUtc),
            }
        );
        Assert.True(equalBounds.IsSuccess);
        Assert.Equal(BoilEndUtc, equalBounds.Value!.BoilStartedAt);
        Assert.Equal(BoilEndUtc, equalBounds.Value.BoilEndedAt);
        Assert.Null(equalBounds.Value.Ibu);
        Assert.Contains("BOIL_STEP_DURATION_NOT_POSITIVE", equalBounds.Value.MissingInputCodes);
    }
}
