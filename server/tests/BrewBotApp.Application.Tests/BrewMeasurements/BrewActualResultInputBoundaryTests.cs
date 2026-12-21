using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using static BrewBotApp.Application.Tests.BrewMeasurements.BrewActualResultTestData;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewActualResultInputBoundaryTests
{
    [Fact]
    public void Og_with_null_offset_and_incompatible_unit_blocks_og_fg_abv_rejects_previous_candidates_and_keeps_independent_ibu()
    {
        var calc = CreateRealCalculator();
        var ogRevId = DeterministicGuid("8c-inputs-og-bad-unit-rev");
        var fgRevId = DeterministicGuid("8c-inputs-fg-dep-rev");
        var prevOgCorrId = DeterministicGuid("8c-inputs-prev-og-corr");
        var prevFgCorrId = DeterministicGuid("8c-inputs-prev-fg-corr");

        var prevOgCandidate = new BrewMeasurementCorrection(
            prevOgCorrId,
            ogRevId,
            "refractometer_wcf",
            "1.0.0",
            "Calculated",
            12.500m,
            "Brix",
            null,
            null,
            null,
            BoilStartUtc
        );
        var prevFgCandidate = new BrewMeasurementCorrection(
            prevFgCorrId,
            fgRevId,
            "refractometer_terrill_cubic",
            "1.0.0",
            "Calculated",
            1.01117m,
            "SG",
            ogRevId,
            12.500m,
            null,
            BoilStartUtc
        );

        var ogCandidates = new List<BrewMeasurementCorrection> { prevOgCandidate };
        var fgCandidates = new List<BrewMeasurementCorrection> { prevFgCandidate };

        var ogBase = RefractometerSelection(
            "OG",
            13.00m,
            "PostBoil",
            "BeforeAlcohol",
            1.04m,
            revisionId: ogRevId,
            candidates: ogCandidates,
            prevCorrId: prevOgCorrId
        );
        var defectiveOg = ogBase with
        {
            CurrentRevision = ogBase.CurrentRevision with
            {
                InstrumentOffset = null,
                InstrumentOffsetUnit = "SG",
            },
        };
        var dependentFg = RefractometerSelection(
            "FG",
            6.24m,
            "Fermentation",
            "AlcoholPresent",
            1.04m,
            revisionId: fgRevId,
            candidates: fgCandidates,
            prevCorrId: prevFgCorrId
        );
        var hop = HopUsage("Magnum", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30));

        var facts = new BrewActualResultFacts(
            UserId,
            SessionId,
            [
                defectiveOg,
                dependentFg,
                HydrometerSelection("PreBoilGravity", 1.050m, "PreBoil", "BeforeAlcohol"),
                VolumeSelection("PostBoilVolume", 20000m, "ml", "PostBoil"),
            ],
            CompletedBoilStep(),
            [hop]
        );

        var res = calc.Calculate(facts);

        Assert.True(res.IsSuccess);
        var snap = res.Value!;
        Assert.Null(snap.OgBrix);
        Assert.Null(snap.FgBrix);
        Assert.Null(snap.AbvPercent);
        Assert.Null(snap.AbvMethod);
        Assert.Null(snap.AbvFormulaVersion);

        var ogInput = snap.MeasurementInputs.Single(i => i.Role == "OG");
        Assert.Equal(defectiveOg.MeasurementId, ogInput.MeasurementId);
        Assert.Equal(ogRevId, ogInput.MeasurementRevisionId);
        Assert.Null(ogInput.CorrectionId);
        Assert.Equal("Unavailable", ogInput.CorrectionOutcome.State);
        Assert.Equal("refractometer_wcf", ogInput.CorrectionOutcome.FormulaKey);
        Assert.Equal("1.0.0", ogInput.CorrectionOutcome.FormulaVersion);
        Assert.Equal(
            "UnsupportedInstrumentOffsetUnit",
            ogInput.CorrectionOutcome.UnavailableReason
        );
        Assert.Null(ogInput.CorrectionOutcome.CorrectedValue);
        Assert.Null(ogInput.CorrectionOutcome.CorrectedUnit);
        Assert.Null(ogInput.CorrectionOutcome.DerivedExtractBrix);

        var fgInput = snap.MeasurementInputs.Single(i => i.Role == "FG");
        Assert.Equal(dependentFg.MeasurementId, fgInput.MeasurementId);
        Assert.Equal(fgRevId, fgInput.MeasurementRevisionId);
        Assert.Null(fgInput.CorrectionId);
        Assert.Equal("Unavailable", fgInput.CorrectionOutcome.State);
        Assert.Equal("refractometer_terrill_cubic", fgInput.CorrectionOutcome.FormulaKey);
        Assert.Equal("1.0.0", fgInput.CorrectionOutcome.FormulaVersion);
        Assert.Equal("UnavailableOriginalGravity", fgInput.CorrectionOutcome.UnavailableReason);
        Assert.Equal(ogRevId, fgInput.CorrectionOutcome.OriginalExtractRevisionId);
        Assert.Null(fgInput.CorrectionOutcome.OriginalExtractBrix);
        Assert.Null(fgInput.CorrectionOutcome.CorrectedValue);
        Assert.Null(fgInput.CorrectionOutcome.CorrectedUnit);
        Assert.Null(fgInput.CorrectionOutcome.DerivedExtractBrix);

        Assert.Contains("OG_CORRECTION_UNAVAILABLE", snap.MissingInputCodes);
        Assert.Contains("FG_CORRECTION_UNAVAILABLE", snap.MissingInputCodes);

        // Input candidates and raw values remain untouched
        Assert.Single(ogCandidates);
        Assert.Equal(prevOgCandidate, ogCandidates[0]);
        Assert.Single(fgCandidates);
        Assert.Equal(prevFgCandidate, fgCandidates[0]);
        Assert.Equal(13.00m, defectiveOg.CurrentRevision.RawValue);
        Assert.Equal("Brix", defectiveOg.CurrentRevision.RawUnit);
        Assert.Equal("SG", defectiveOg.CurrentRevision.InstrumentOffsetUnit);

        // Independent valid IBU still calculates 41.52
        Assert.Equal(41.52m, snap.Ibu);
        Assert.Equal("tinseth_ibu", snap.IbuMethod);
        Assert.Equal("1.0.0", snap.IbuFormulaVersion);

        // Control: valid OG (null offset with valid Brix unit) + same FG yields 12.500 Brix and 1.01117 SG
        var validOg = ogBase with
        {
            CurrentRevision = ogBase.CurrentRevision with
            {
                InstrumentOffset = null,
                InstrumentOffsetUnit = "Brix",
            },
        };
        var controlRes = calc.Calculate(
            new BrewActualResultFacts(UserId, SessionId, [validOg, dependentFg], null, [])
        );
        Assert.True(controlRes.IsSuccess);
        var controlSnap = controlRes.Value!;
        Assert.Equal(12.500m, controlSnap.OgBrix);
        var controlOg = controlSnap.MeasurementInputs.Single(i => i.Role == "OG");
        Assert.Equal("Calculated", controlOg.CorrectionOutcome.State);
        Assert.Equal(12.500m, controlOg.CorrectionOutcome.CorrectedValue);
        Assert.Equal("Brix", controlOg.CorrectionOutcome.CorrectedUnit);
        Assert.Equal(prevOgCorrId, controlOg.CorrectionId);

        var controlFg = controlSnap.MeasurementInputs.Single(i => i.Role == "FG");
        Assert.Equal("Calculated", controlFg.CorrectionOutcome.State);
        Assert.Equal(1.01117m, controlFg.CorrectionOutcome.CorrectedValue);
        Assert.Equal("SG", controlFg.CorrectionOutcome.CorrectedUnit);
        Assert.Equal(ogRevId, controlFg.CorrectionOutcome.OriginalExtractRevisionId);
        Assert.Equal(12.500m, controlFg.CorrectionOutcome.OriginalExtractBrix);
        Assert.Equal(prevFgCorrId, controlFg.CorrectionId);
    }

    [Fact]
    public void PreBoilGravity_with_null_offset_and_unknown_unit_blocks_ibu_without_calling_tinseth_while_preserving_abv()
    {
        var (calc, recorder) = CreateRecordingCalculator();
        var preBoilRevId = DeterministicGuid("8c-inputs-preboil-bad-unit-rev");
        var prevPreBoilCorrId = DeterministicGuid("8c-inputs-prev-preboil-corr");
        var prevPreBoilCandidate = new BrewMeasurementCorrection(
            prevPreBoilCorrId,
            preBoilRevId,
            "hydrometer_temp_lyons",
            "1.0.0",
            "Calculated",
            1.05000m,
            "SG",
            null,
            null,
            null,
            BoilStartUtc
        );

        var preBoilBase = HydrometerSelection(
            "PreBoilGravity",
            1.050m,
            "PreBoil",
            "BeforeAlcohol",
            revisionId: preBoilRevId,
            candidates: [prevPreBoilCandidate],
            prevCorrId: prevPreBoilCorrId
        );
        var defectivePreBoil = preBoilBase with
        {
            CurrentRevision = preBoilBase.CurrentRevision with
            {
                InstrumentOffset = null,
                InstrumentOffsetUnit = "ml",
            },
        };
        var hop = HopUsage("Magnum", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30));

        var res = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection("OG", 1.050m, "PostBoil", "BeforeAlcohol"),
                    HydrometerSelection("FG", 1.010m, "Fermentation", "AlcoholPresent"),
                    defectivePreBoil,
                    VolumeSelection("PostBoilVolume", 20000m, "ml", "PostBoil"),
                ],
                CompletedBoilStep(),
                [hop]
            )
        );

        Assert.True(res.IsSuccess);
        var snap = res.Value!;
        Assert.Equal(5.32m, snap.AbvPercent);
        Assert.Equal("asbc_balling_abv", snap.AbvMethod);
        Assert.Equal("1.0.0", snap.AbvFormulaVersion);
        Assert.Null(snap.Ibu);
        Assert.Null(snap.IbuMethod);
        Assert.Null(snap.IbuFormulaVersion);
        Assert.Empty(recorder.BitternessRequests);

        var preBoilInput = snap.MeasurementInputs.Single(i => i.Role == "PreBoilGravity");
        Assert.Equal(defectivePreBoil.MeasurementId, preBoilInput.MeasurementId);
        Assert.Equal(preBoilRevId, preBoilInput.MeasurementRevisionId);
        Assert.Null(preBoilInput.CorrectionId);
        Assert.Equal("Unavailable", preBoilInput.CorrectionOutcome.State);
        Assert.Equal("hydrometer_temp_lyons", preBoilInput.CorrectionOutcome.FormulaKey);
        Assert.Equal("1.0.0", preBoilInput.CorrectionOutcome.FormulaVersion);
        Assert.Equal(
            "UnsupportedInstrumentOffsetUnit",
            preBoilInput.CorrectionOutcome.UnavailableReason
        );
        Assert.Null(preBoilInput.CorrectionOutcome.CorrectedValue);
        Assert.Null(preBoilInput.CorrectionOutcome.CorrectedUnit);
        Assert.Null(preBoilInput.CorrectionOutcome.DerivedExtractBrix);
        Assert.Contains("PRE_BOIL_GRAVITY_CORRECTION_UNAVAILABLE", snap.MissingInputCodes);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(null, true)]
    [InlineData("UnrecognizedKind", false)]
    [InlineData("UnrecognizedKind", true)]
    public void Unknown_active_ingredient_kind_always_blocks_ibu_even_outside_interval_while_void_is_excluded(
        string? unknownKind,
        bool outsideByOneMicrosecond
    )
    {
        var (calc, recorder) = CreateRecordingCalculator();
        var hop1 = HopUsage("Magnum1", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30));
        var occurredAt = outsideByOneMicrosecond
            ? BoilEndUtc.AddTicks(10)
            : BoilStartUtc.AddMinutes(30);
        var unknownUsage = HopUsage(
            "UnknownAddition",
            30m,
            "g",
            "WholeLeaf",
            12m,
            occurredAt,
            usageId: DeterministicGuid($"unknown-kind:{unknownKind}:{outsideByOneMicrosecond}"),
            revisionId: DeterministicGuid(
                $"unknown-kind-rev:{unknownKind}:{outsideByOneMicrosecond}"
            ),
            eventStepId: null,
            isVoid: false,
            ingredientKind: unknownKind
        );

        var activeRes = calc.Calculate(BaseFactsWithUsages(hop1, unknownUsage));

        Assert.True(activeRes.IsSuccess);
        var snap = activeRes.Value!;
        Assert.Equal(5.32m, snap.AbvPercent);
        Assert.Null(snap.Ibu);
        Assert.Null(snap.IbuMethod);
        Assert.Null(snap.IbuFormulaVersion);
        Assert.Empty(recorder.BitternessRequests);
        Assert.Contains(
            $"USAGE_INGREDIENT_KIND_UNKNOWN:{unknownUsage.UsageId:D}",
            snap.MissingInputCodes
        );
        Assert.Equal(2, snap.UsageInputs.Count);
        Assert.Contains(
            snap.UsageInputs,
            u => u.UsageId == hop1.UsageId && u.UsageRevisionId == hop1.RevisionId
        );
        Assert.Contains(
            snap.UsageInputs,
            u => u.UsageId == unknownUsage.UsageId && u.UsageRevisionId == unknownUsage.RevisionId
        );

        // Same usage when void is excluded cleanly
        var voidUsage = unknownUsage with
        {
            IsVoid = true,
        };
        var voidRes = calc.Calculate(BaseFactsWithUsages(hop1, voidUsage));
        Assert.True(voidRes.IsSuccess);
        Assert.Equal(41.52m, voidRes.Value!.Ibu);
        Assert.Equal("tinseth_ibu", voidRes.Value.IbuMethod);
        Assert.Equal("1.0.0", voidRes.Value.IbuFormulaVersion);
        var onlyInput = Assert.Single(voidRes.Value.UsageInputs);
        Assert.Equal(hop1.UsageId, onlyInput.UsageId);
    }

    [Fact]
    public void Known_hop_step_conflict_inside_blocks_while_outside_hop_without_conflict_and_known_other_do_not()
    {
        var (calc, recorder) = CreateRecordingCalculator();
        var hop1 = HopUsage("Magnum1", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30));

        // Known Hop inside interval with different StepId -> USAGE_BOIL_STEP_CONFLICT and both references
        var hopInsideOtherStep = HopUsage(
            "ConflictHop",
            20m,
            "g",
            "WholeLeaf",
            10m,
            BoilStartUtc.AddMinutes(45),
            usageId: DeterministicGuid("hop-inside-other-step"),
            revisionId: DeterministicGuid("hop-inside-other-step-rev"),
            eventStepId: OtherStepId,
            ingredientKind: "Hop"
        );
        var conflictRes = calc.Calculate(BaseFactsWithUsages(hop1, hopInsideOtherStep));
        Assert.True(conflictRes.IsSuccess);
        Assert.Equal(5.32m, conflictRes.Value!.AbvPercent);
        Assert.Null(conflictRes.Value.Ibu);
        Assert.Null(conflictRes.Value.IbuMethod);
        Assert.Null(conflictRes.Value.IbuFormulaVersion);
        Assert.Empty(recorder.BitternessRequests);
        Assert.Contains(
            $"USAGE_BOIL_STEP_CONFLICT:{hopInsideOtherStep.UsageId:D}",
            conflictRes.Value.MissingInputCodes
        );
        Assert.Equal(2, conflictRes.Value.UsageInputs.Count);

        // Known Hop outside interval (+1 us) without conflict -> excluded cleanly
        var hopOutsideNoConflict = HopUsage(
            "DryHop",
            30m,
            "g",
            "WholeLeaf",
            12m,
            BoilEndUtc.AddTicks(10),
            usageId: DeterministicGuid("hop-outside-no-conflict"),
            revisionId: DeterministicGuid("hop-outside-no-conflict-rev"),
            eventStepId: null,
            ingredientKind: "Hop"
        );
        var outsideRes = calc.Calculate(BaseFactsWithUsages(hop1, hopOutsideNoConflict));
        Assert.True(outsideRes.IsSuccess);
        Assert.Equal(41.52m, outsideRes.Value!.Ibu);
        Assert.Equal(hop1.UsageId, Assert.Single(outsideRes.Value.UsageInputs).UsageId);

        // Known Other inside interval does not block
        var otherInside = HopUsage(
            "IrishMoss",
            5m,
            "g",
            null,
            null,
            BoilStartUtc.AddMinutes(75),
            usageId: DeterministicGuid("other-inside"),
            revisionId: DeterministicGuid("other-inside-rev"),
            eventStepId: null,
            ingredientKind: "Other"
        );
        var otherRes = calc.Calculate(BaseFactsWithUsages(hop1, otherInside));
        Assert.True(otherRes.IsSuccess);
        Assert.Equal(41.52m, otherRes.Value!.Ibu);
        Assert.Equal(hop1.UsageId, Assert.Single(otherRes.Value.UsageInputs).UsageId);
    }

    [Fact]
    public void Two_same_time_hop_additions_match_by_usage_id_yield_48_44_ibu_and_preserve_alpha_acid_boundaries()
    {
        var (calc, recorder) = CreateRecordingCalculator();
        var usageIdA = DeterministicGuid("tinseth-ctrl-A");
        var revIdA = DeterministicGuid("tinseth-ctrl-A-rev");
        var usageIdB = DeterministicGuid("tinseth-ctrl-B");
        var revIdB = DeterministicGuid("tinseth-ctrl-B-rev");

        var hopA = HopUsage(
            "HopA",
            30m,
            "g",
            "WholeLeaf",
            12m,
            BoilStartUtc.AddMinutes(30),
            usageId: usageIdA,
            revisionId: revIdA
        );
        var hopB = HopUsage(
            "HopB",
            10m,
            "g",
            "WholeLeaf",
            6m,
            BoilStartUtc.AddMinutes(30),
            usageId: usageIdB,
            revisionId: revIdB
        );

        var res = calc.Calculate(BaseFactsWithUsages(hopA, hopB));

        Assert.True(res.IsSuccess);
        var snap = res.Value!;
        Assert.Equal(48.44m, snap.Ibu);
        Assert.Equal("tinseth_ibu", snap.IbuMethod);
        Assert.Equal("1.0.0", snap.IbuFormulaVersion);

        var req = Assert.Single(recorder.BitternessRequests);
        Assert.Equal(20000m, req.BatchVolumeMl);
        Assert.Equal(1.050m, req.BoilGravitySg);
        Assert.Null(req.BoilGravityBrix);
        Assert.Equal(IbuMethod.Tinseth, req.IbuMethod);
        Assert.Equal(2, req.HopAdditions.Count);

        var reqA = req.HopAdditions.Single(h => h.Id == usageIdA.ToString("D"));
        Assert.Equal(30m, reqA.MassG);
        Assert.Equal(12m, reqA.AlphaAcidPercent);
        Assert.Equal(HopForm.WholeLeaf, reqA.HopForm);
        Assert.Equal(TimeSpan.FromMinutes(60), reqA.BoilTime);

        var reqB = req.HopAdditions.Single(h => h.Id == usageIdB.ToString("D"));
        Assert.Equal(10m, reqB.MassG);
        Assert.Equal(6m, reqB.AlphaAcidPercent);
        Assert.Equal(HopForm.WholeLeaf, reqB.HopForm);
        Assert.Equal(TimeSpan.FromMinutes(60), reqB.BoilTime);

        Assert.Equal(2, snap.UsageInputs.Count);
        var outA = snap.UsageInputs.Single(u => u.UsageId == usageIdA);
        Assert.Equal(revIdA, outA.UsageRevisionId);
        Assert.Equal(12m, outA.EffectiveAlphaAcidPercent);
        Assert.Equal("Snapshot", outA.EffectiveAlphaAcidPercentSource);

        var outB = snap.UsageInputs.Single(u => u.UsageId == usageIdB);
        Assert.Equal(revIdB, outB.UsageRevisionId);
        Assert.Equal(6m, outB.EffectiveAlphaAcidPercent);
        Assert.Equal("Snapshot", outB.EffectiveAlphaAcidPercentSource);

        // Separately A with 12.0000000m -> 41.52 IBU and 12 / Snapshot
        var hopATrailingZeros = hopA with
        {
            AlphaAcidPercent = 12.0000000m,
        };
        var resTrailing = calc.Calculate(BaseFactsWithUsages(hopATrailingZeros));
        Assert.True(resTrailing.IsSuccess);
        Assert.Equal(41.52m, resTrailing.Value!.Ibu);
        var outTrailing = Assert.Single(resTrailing.Value.UsageInputs);
        Assert.Equal(12m, outTrailing.EffectiveAlphaAcidPercent);
        Assert.Equal("Snapshot", outTrailing.EffectiveAlphaAcidPercentSource);

        // 12.0000001m -> unrepresentable in numeric(18,6) -> blocks IBU, Unknown
        recorder.BitternessRequests.Clear();
        var hopASeventhNonZero = hopA with { AlphaAcidPercent = 12.0000001m };
        var resSeventh = calc.Calculate(BaseFactsWithUsages(hopASeventhNonZero));
        Assert.True(resSeventh.IsSuccess);
        Assert.Null(resSeventh.Value!.Ibu);
        Assert.Empty(recorder.BitternessRequests);
        Assert.Contains(
            $"USAGE_ALPHA_ACID_MISSING:{usageIdA:D}",
            resSeventh.Value.MissingInputCodes
        );
        var outSeventh = Assert.Single(resSeventh.Value.UsageInputs);
        Assert.Null(outSeventh.EffectiveAlphaAcidPercent);
        Assert.Equal("Unknown", outSeventh.EffectiveAlphaAcidPercentSource);

        // Explicit 0m AA -> 0 IBU, 0 / Snapshot
        var hopAZero = hopA with
        {
            AlphaAcidPercent = 0m,
        };
        var resZero = calc.Calculate(BaseFactsWithUsages(hopAZero));
        Assert.True(resZero.IsSuccess);
        Assert.Equal(0m, resZero.Value!.Ibu);
        Assert.Equal("tinseth_ibu", resZero.Value.IbuMethod);
        var outZero = Assert.Single(resZero.Value.UsageInputs);
        Assert.Equal(0m, outZero.EffectiveAlphaAcidPercent);
        Assert.Equal("Snapshot", outZero.EffectiveAlphaAcidPercentSource);

        // Null AA -> blocks IBU, Unknown
        recorder.BitternessRequests.Clear();
        var hopANull = hopA with { AlphaAcidPercent = null };
        var resNull = calc.Calculate(BaseFactsWithUsages(hopANull));
        Assert.True(resNull.IsSuccess);
        Assert.Null(resNull.Value!.Ibu);
        Assert.Empty(recorder.BitternessRequests);
        Assert.Contains($"USAGE_ALPHA_ACID_MISSING:{usageIdA:D}", resNull.Value.MissingInputCodes);
        var outNull = Assert.Single(resNull.Value.UsageInputs);
        Assert.Null(outNull.EffectiveAlphaAcidPercent);
        Assert.Equal("Unknown", outNull.EffectiveAlphaAcidPercentSource);
    }

    private static (
        BrewActualResultCalculator Calc,
        RecordingRecipeCalculator Recorder
    ) CreateRecordingCalculator()
    {
        var measCalc = new MeasurementCorrectionCalculator();
        var corrSvc = new BrewMeasurementCorrectionService(
            measCalc,
            new UnitConversionCalculator()
        );
        var recorder = new RecordingRecipeCalculator(new BrewRecipeAndBatchCalculator());
        return (new BrewActualResultCalculator(corrSvc, measCalc, recorder), recorder);
    }

    private static BrewActualResultFacts BaseFactsWithUsages(
        params BrewActualResultUsage[] usages
    ) =>
        new(
            UserId,
            SessionId,
            [
                HydrometerSelection("OG", 1.050m, "PostBoil", "BeforeAlcohol"),
                HydrometerSelection("FG", 1.010m, "Fermentation", "AlcoholPresent"),
                HydrometerSelection("PreBoilGravity", 1.050m, "PreBoil", "BeforeAlcohol"),
                VolumeSelection("PostBoilVolume", 20000m, "ml", "PostBoil"),
            ],
            CompletedBoilStep(),
            usages
        );
}
