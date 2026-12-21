using System.Globalization;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using static BrewBotApp.Application.Tests.BrewMeasurements.BrewActualResultTestData;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewActualResultBoilInputTests
{
    [Fact]
    public void Missing_hop_occurred_at_even_with_other_step_id_blocks_ibu_and_requires_clarification()
    {
        var (calc, recorder) = CreateRecordingCalculator();
        var hop1 = HopUsage("Magnum1", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30));
        var hop2 = HopUsage(
            "Magnum2",
            30m,
            "g",
            "WholeLeaf",
            12m,
            occurredAt: null,
            usageId: DeterministicGuid("c1-missing-time-other-step"),
            revisionId: DeterministicGuid("c1-missing-time-other-step-rev"),
            eventStepId: OtherStepId
        );

        var res = calc.Calculate(BaseFactsWithUsages(hop1, hop2));

        Assert.True(res.IsSuccess);
        var snap = res.Value!;
        Assert.Equal(5.32m, snap.AbvPercent);
        Assert.Null(snap.Ibu);
        Assert.Null(snap.IbuMethod);
        Assert.Null(snap.IbuFormulaVersion);
        Assert.Empty(recorder.BitternessRequests);
        Assert.Contains($"USAGE_OCCURRED_AT_MISSING:{hop2.UsageId:D}", snap.MissingInputCodes);
        Assert.Equal(2, snap.UsageInputs.Count);
        Assert.Contains(
            snap.UsageInputs,
            u =>
                u.UsageId == hop1.UsageId
                && u.UsageRevisionId == hop1.RevisionId
                && u.EffectiveAlphaAcidPercent == 12m
                && u.EffectiveAlphaAcidPercentSource == "Snapshot"
        );
        Assert.Contains(
            snap.UsageInputs,
            u =>
                u.UsageId == hop2.UsageId
                && u.UsageRevisionId == hop2.RevisionId
                && u.EffectiveAlphaAcidPercent == 12m
                && u.EffectiveAlphaAcidPercentSource == "Snapshot"
        );
    }

    [Fact]
    public void Unrepresentable_alpha_acid_seventh_decimal_blocks_ibu_and_stores_unknown_aa()
    {
        var (calc, recorder) = CreateRecordingCalculator();
        var hop1 = HopUsage("Magnum1", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30));
        var hop2 = HopUsage(
            "Magnum2",
            30m,
            "g",
            "WholeLeaf",
            12.0000001m,
            BoilStartUtc.AddMinutes(30),
            usageId: DeterministicGuid("c1-unrep-aa"),
            revisionId: DeterministicGuid("c1-unrep-aa-rev")
        );

        var res = calc.Calculate(BaseFactsWithUsages(hop1, hop2));

        Assert.True(res.IsSuccess);
        var snap = res.Value!;
        Assert.Equal(5.32m, snap.AbvPercent);
        Assert.Null(snap.Ibu);
        Assert.Null(snap.IbuMethod);
        Assert.Null(snap.IbuFormulaVersion);
        Assert.Empty(recorder.BitternessRequests);
        Assert.Contains($"USAGE_ALPHA_ACID_MISSING:{hop2.UsageId:D}", snap.MissingInputCodes);
        Assert.Equal(2, snap.UsageInputs.Count);
        var secondInput = snap.UsageInputs.Single(u => u.UsageId == hop2.UsageId);
        Assert.Equal(hop2.RevisionId, secondInput.UsageRevisionId);
        Assert.Null(secondInput.EffectiveAlphaAcidPercent);
        Assert.Equal("Unknown", secondInput.EffectiveAlphaAcidPercentSource);
    }

    [Fact]
    public void Unrecognized_ingredient_kind_blocks_ibu_and_requires_clarification()
    {
        var (calc, recorder) = CreateRecordingCalculator();
        var hop1 = HopUsage("Magnum1", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30));
        var unknownUsage = HopUsage(
            "Unrecognized",
            30m,
            "g",
            "WholeLeaf",
            12m,
            BoilStartUtc.AddMinutes(30),
            usageId: DeterministicGuid("c1-unknown-kind"),
            revisionId: DeterministicGuid("c1-unknown-kind-rev"),
            ingredientKind: "Unknown"
        );

        var res = calc.Calculate(BaseFactsWithUsages(hop1, unknownUsage));

        Assert.True(res.IsSuccess);
        var snap = res.Value!;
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
            u =>
                u.UsageId == unknownUsage.UsageId
                && u.UsageRevisionId == unknownUsage.RevisionId
                && u.EffectiveAlphaAcidPercent == 12m
                && u.EffectiveAlphaAcidPercentSource == "Snapshot"
        );
    }

    [Theory]
    [InlineData("Malt")]
    [InlineData("Yeast")]
    [InlineData("WaterAddition")]
    [InlineData("Adjunct")]
    [InlineData("FiningOrProcessingAid")]
    [InlineData("Other")]
    public void Exact_known_non_hop_ingredient_kinds_are_excluded_cleanly(string knownNonHopKind)
    {
        var calc = CreateRealCalculator();
        var hop1 = HopUsage("Magnum1", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30));
        var nonHop = HopUsage(
            knownNonHopKind,
            100m,
            "g",
            null,
            null,
            BoilStartUtc.AddMinutes(30),
            usageId: DeterministicGuid($"known-non-hop:{knownNonHopKind}"),
            revisionId: DeterministicGuid($"known-non-hop-rev:{knownNonHopKind}"),
            ingredientKind: knownNonHopKind
        );

        var res = calc.Calculate(BaseFactsWithUsages(hop1, nonHop));

        Assert.True(res.IsSuccess);
        Assert.Equal(41.52m, res.Value!.Ibu);
        var onlyInput = Assert.Single(res.Value.UsageInputs);
        Assert.Equal(hop1.UsageId, onlyInput.UsageId);
    }

    [Fact]
    public void External_plus_1us_with_other_step_excludes_cleanly_while_same_time_with_boil_step_conflicts()
    {
        var calc = CreateRealCalculator();
        var hop1 = HopUsage("Magnum1", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30));
        var externalOtherStep = HopUsage(
            "DryHop",
            30m,
            "g",
            "WholeLeaf",
            12m,
            BoilEndUtc.AddTicks(10),
            usageId: DeterministicGuid("ext-other-step"),
            revisionId: DeterministicGuid("ext-other-step-rev"),
            eventStepId: OtherStepId
        );

        var ok = calc.Calculate(BaseFactsWithUsages(hop1, externalOtherStep));
        Assert.True(ok.IsSuccess);
        Assert.Equal(41.52m, ok.Value!.Ibu);
        Assert.Single(ok.Value.UsageInputs);

        var externalBoilStepConflict = externalOtherStep with { EventStepId = BoilStepId };
        var conflict = calc.Calculate(BaseFactsWithUsages(hop1, externalBoilStepConflict));
        Assert.True(conflict.IsSuccess);
        Assert.Null(conflict.Value!.Ibu);
        Assert.Contains(
            $"USAGE_BOIL_STEP_CONFLICT:{externalBoilStepConflict.UsageId:D}",
            conflict.Value.MissingInputCodes
        );
        Assert.Equal(2, conflict.Value.UsageInputs.Count);
    }

    [Fact]
    public void Two_complete_hops_at_same_time_sum_to_83_04_and_complete_plus_incomplete_blocks_ibu()
    {
        var calc = CreateRealCalculator();
        var hop1 = HopUsage(
            "Magnum1",
            30m,
            "g",
            "WholeLeaf",
            12m,
            BoilStartUtc.AddMinutes(30),
            usageId: DeterministicGuid("same-time-1"),
            revisionId: DeterministicGuid("same-time-1-rev")
        );
        var hop2 = HopUsage(
            "Magnum2",
            30m,
            "g",
            "WholeLeaf",
            12m,
            BoilStartUtc.AddMinutes(30),
            usageId: DeterministicGuid("same-time-2"),
            revisionId: DeterministicGuid("same-time-2-rev")
        );

        var bothComplete = calc.Calculate(BaseFactsWithUsages(hop1, hop2));
        Assert.True(bothComplete.IsSuccess);
        Assert.Equal(83.04m, bothComplete.Value!.Ibu);
        Assert.Equal(2, bothComplete.Value.UsageInputs.Count);

        // Complete + incomplete (mass unit, unknown form, missing AA)
        var badUnit = hop2 with
        {
            Unit = "ml",
        };
        var rUnit = calc.Calculate(BaseFactsWithUsages(hop1, badUnit));
        Assert.True(rUnit.IsSuccess);
        Assert.Null(rUnit.Value!.Ibu);
        Assert.Contains($"USAGE_MASS_INVALID:{badUnit.UsageId:D}", rUnit.Value.MissingInputCodes);

        var badForm = hop2 with { Form = "UnknownForm" };
        var rForm = calc.Calculate(BaseFactsWithUsages(hop1, badForm));
        Assert.True(rForm.IsSuccess);
        Assert.Null(rForm.Value!.Ibu);
        Assert.Contains(
            $"USAGE_HOP_FORM_UNKNOWN:{badForm.UsageId:D}",
            rForm.Value.MissingInputCodes
        );

        var noAa = hop2 with { AlphaAcidPercent = null };
        var rAa = calc.Calculate(BaseFactsWithUsages(hop1, noAa));
        Assert.True(rAa.IsSuccess);
        Assert.Null(rAa.Value!.Ibu);
        Assert.Contains($"USAGE_ALPHA_ACID_MISSING:{noAa.UsageId:D}", rAa.Value.MissingInputCodes);
    }

    [Fact]
    public void Missing_hops_missing_bounds_and_non_timed_boil_step_preserve_step_metadata_and_report_reasons()
    {
        var calc = CreateRealCalculator();

        // No hops
        var noHops = calc.Calculate(BaseFactsWithUsages());
        Assert.True(noHops.IsSuccess);
        Assert.Null(noHops.Value!.Ibu);
        Assert.Contains("BOIL_HOPS_MISSING", noHops.Value.MissingInputCodes);

        // Missing end bound
        var stepMissingEnd = new BrewActualResultBoilStep(
            UserId,
            SessionId,
            BoilStepId,
            5,
            "Timed",
            "Completed",
            BoilStartUtc,
            null
        );
        var noBound = calc.Calculate(BaseFactsWithUsages() with { BoilStep = stepMissingEnd });
        Assert.True(noBound.IsSuccess);
        Assert.Equal(BoilStepId, noBound.Value!.BoilStepId);
        Assert.Equal(5, noBound.Value.BoilStepVersion);
        Assert.Equal("Completed", noBound.Value.BoilStepStatus);
        Assert.Equal(BoilStartUtc, noBound.Value.BoilStartedAt);
        Assert.Null(noBound.Value.BoilEndedAt);
        Assert.Null(noBound.Value.Ibu);
        Assert.Contains("BOIL_STEP_BOUNDS_MISSING", noBound.Value.MissingInputCodes);

        // Non-Timed step kind
        var manualStep = CompletedBoilStep(version: 7, kind: "Manual", status: "Completed");
        var nonTimed = calc.Calculate(BaseFactsWithUsages() with { BoilStep = manualStep });
        Assert.True(nonTimed.IsSuccess);
        Assert.Equal(7, nonTimed.Value!.BoilStepVersion);
        Assert.Null(nonTimed.Value.Ibu);
        Assert.Contains("BOIL_STEP_NOT_TIMED", nonTimed.Value.MissingInputCodes);
    }

    [Fact]
    public void Recorded_tinseth_request_preserves_exact_boil_times_microseconds_fractional_seconds_offset_and_end_move()
    {
        var (calc, recorder) = CreateRecordingCalculator();
        var usages = new[]
        {
            HopUsage("T90", 30m, "g", "WholeLeaf", 12m, BoilStartUtc),
            HopUsage(
                "T60",
                30m,
                "g",
                "WholeLeaf",
                12m,
                BoilStartUtc.AddMinutes(30).ToOffset(TimeSpan.FromHours(3))
            ),
            HopUsage("T20", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(70)),
            HopUsage("T0", 30m, "g", "WholeLeaf", 12m, BoilEndUtc),
            HopUsage("Plus1Us", 10m, "g", "WholeLeaf", 12m, BoilStartUtc.AddTicks(10)),
            HopUsage("Minus1Us", 10m, "g", "WholeLeaf", 12m, BoilEndUtc.AddTicks(-10)),
            HopUsage("FracSec", 10m, "g", "WholeLeaf", 12m, BoilStartUtc.AddSeconds(30.5)),
        };

        var res = calc.Calculate(BaseFactsWithUsages(usages));
        Assert.True(res.IsSuccess);
        var req = Assert.Single(recorder.BitternessRequests);
        var byName = req.HopAdditions.ToDictionary(h => h.Name, StringComparer.Ordinal);
        Assert.Equal(TimeSpan.FromMinutes(90), byName["T90"].BoilTime);
        Assert.Equal(TimeSpan.FromMinutes(60), byName["T60"].BoilTime);
        Assert.Equal(TimeSpan.FromMinutes(20), byName["T20"].BoilTime);
        Assert.Equal(TimeSpan.Zero, byName["T0"].BoilTime);
        Assert.Equal(TimeSpan.FromMinutes(90) - TimeSpan.FromTicks(10), byName["Plus1Us"].BoilTime);
        Assert.Equal(TimeSpan.FromTicks(10), byName["Minus1Us"].BoilTime);
        Assert.Equal(
            TimeSpan.FromMinutes(90) - TimeSpan.FromSeconds(30.5),
            byName["FracSec"].BoilTime
        );

        // Moving boil end 11:30 -> 11:40 changes exact 20 min -> 30 min while first snapshot stays unchanged
        recorder.BitternessRequests.Clear();
        var h20 = HopUsage("H20", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(70));
        var r20 = calc.Calculate(BaseFactsWithUsages(h20));
        Assert.True(r20.IsSuccess);
        var snap20Ibu = r20.Value!.Ibu;
        Assert.Equal(
            TimeSpan.FromMinutes(20),
            recorder.BitternessRequests[0].HopAdditions[0].BoilTime
        );

        var r30 = calc.Calculate(
            BaseFactsWithUsages(h20) with
            {
                BoilStep = CompletedBoilStep(BoilStartUtc, BoilEndUtc.AddMinutes(10)),
            }
        );
        Assert.True(r30.IsSuccess);
        Assert.Equal(
            TimeSpan.FromMinutes(30),
            recorder.BitternessRequests[1].HopAdditions[0].BoilTime
        );
        Assert.Equal(snap20Ibu, r20.Value.Ibu);
        Assert.True(r30.Value!.Ibu > snap20Ibu);
    }

    [Fact]
    public void Multiple_clarifications_and_usage_inputs_are_order_and_culture_independent()
    {
        var calc = CreateRealCalculator();
        var u1 = HopUsage(
            "A",
            30m,
            "g",
            "UnknownForm",
            null,
            BoilStartUtc.AddMinutes(30),
            usageId: Guid.Parse("00000000-0000-0000-0000-00000000000b"),
            revisionId: Guid.Parse("00000000-0000-0000-0000-00000000010b")
        );
        var u2 = HopUsage(
            "B",
            30m,
            "g",
            "WholeLeaf",
            12m,
            null,
            usageId: Guid.Parse("00000000-0000-0000-0000-00000000000a"),
            revisionId: Guid.Parse("00000000-0000-0000-0000-00000000010a")
        );

        var res1 = calc.Calculate(BaseFactsWithUsages(u1, u2));
        Assert.True(res1.IsSuccess);

        var origCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            var res2 = calc.Calculate(BaseFactsWithUsages(u2, u1));
            Assert.True(res2.IsSuccess);
            Assert.Equal(res1.Value!.MissingInputCodes, res2.Value!.MissingInputCodes);
            Assert.Equal(res1.Value.UsageInputs, res2.Value.UsageInputs);
        }
        finally
        {
            CultureInfo.CurrentCulture = origCulture;
        }
    }

    [Fact]
    public void Boil_step_timestamps_with_non_utc_offset_are_normalized_to_utc_in_snapshot()
    {
        var calc = CreateRealCalculator();
        var step = CompletedBoilStep(
            start: BoilStartUtc.ToOffset(TimeSpan.FromHours(3)),
            end: BoilEndUtc.ToOffset(TimeSpan.FromHours(3))
        );
        var hop = HopUsage("Magnum", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30));

        var res = calc.Calculate(BaseFactsWithUsages(hop) with { BoilStep = step });

        Assert.True(res.IsSuccess);
        var snap = res.Value!;
        Assert.Equal(BoilStartUtc, snap.BoilStartedAt);
        Assert.Equal(TimeSpan.Zero, snap.BoilStartedAt!.Value.Offset);
        Assert.Equal(BoilEndUtc, snap.BoilEndedAt);
        Assert.Equal(TimeSpan.Zero, snap.BoilEndedAt!.Value.Offset);
        Assert.Equal(41.52m, snap.Ibu);
    }

    [Fact]
    public void Active_boil_step_preserves_explicitly_bound_hops_and_flags_missing_occurred_at_without_ibu()
    {
        var (calc, recorder) = CreateRecordingCalculator();
        var canon1 = DeterministicGuid("active-boil-canon-1");
        var canon2 = DeterministicGuid("active-boil-canon-2");

        var boundWithTime = HopUsage(
            "BoundWithTime",
            30m,
            "g",
            "WholeLeaf",
            12m,
            BoilStartUtc.AddMinutes(30),
            usageId: DeterministicGuid("active-bound-time"),
            revisionId: DeterministicGuid("active-bound-time-rev"),
            canonicalAtUseId: canon1,
            eventStepId: BoilStepId
        );
        var boundMissingTime = HopUsage(
            "BoundMissingTime",
            20m,
            "g",
            "Pellet",
            8.5m,
            occurredAt: null,
            usageId: DeterministicGuid("active-bound-notime"),
            revisionId: DeterministicGuid("active-bound-notime-rev"),
            canonicalAtUseId: canon2,
            eventStepId: BoilStepId
        );
        var unboundMissingTime = HopUsage(
            "UnboundMissingTime",
            15m,
            "g",
            "WholeLeaf",
            10m,
            occurredAt: null,
            usageId: DeterministicGuid("active-unbound-notime"),
            revisionId: DeterministicGuid("active-unbound-notime-rev"),
            eventStepId: null
        );
        var otherStepHop = HopUsage(
            "OtherStepHop",
            15m,
            "g",
            "WholeLeaf",
            10m,
            BoilStartUtc.AddMinutes(30),
            usageId: DeterministicGuid("active-other-step"),
            revisionId: DeterministicGuid("active-other-step-rev"),
            eventStepId: OtherStepId
        );
        var voidBoundHop = HopUsage(
            "VoidBoundHop",
            10m,
            "g",
            "WholeLeaf",
            10m,
            occurredAt: null,
            usageId: DeterministicGuid("active-void-bound"),
            revisionId: DeterministicGuid("active-void-bound-rev"),
            eventStepId: BoilStepId,
            isVoid: true
        );

        var activeStep = new BrewActualResultBoilStep(
            UserId,
            SessionId,
            BoilStepId,
            ConcurrencyVersion: 4,
            Kind: "Timed",
            Status: "Active",
            ActualStartAt: BoilStartUtc,
            ActualEndAt: null
        );

        var res = calc.Calculate(
            BaseFactsWithUsages(
                boundWithTime,
                boundMissingTime,
                unboundMissingTime,
                otherStepHop,
                voidBoundHop
            ) with
            {
                BoilStep = activeStep,
            }
        );

        Assert.True(res.IsSuccess);
        var snap = res.Value!;
        Assert.Equal(5.32m, snap.AbvPercent);
        Assert.Null(snap.Ibu);
        Assert.Null(snap.IbuMethod);
        Assert.Null(snap.IbuFormulaVersion);
        Assert.Equal("Active", snap.BoilStepStatus);
        Assert.Equal(BoilStartUtc, snap.BoilStartedAt);
        Assert.Null(snap.BoilEndedAt);
        Assert.Empty(recorder.BitternessRequests);

        Assert.Contains("BOIL_STEP_NOT_COMPLETED", snap.MissingInputCodes);
        Assert.Contains("BOIL_STEP_BOUNDS_MISSING", snap.MissingInputCodes);
        Assert.Contains(
            $"USAGE_OCCURRED_AT_MISSING:{boundMissingTime.UsageId:D}",
            snap.MissingInputCodes
        );
        Assert.DoesNotContain(
            $"USAGE_OCCURRED_AT_MISSING:{boundWithTime.UsageId:D}",
            snap.MissingInputCodes
        );
        Assert.DoesNotContain(
            $"USAGE_OCCURRED_AT_MISSING:{unboundMissingTime.UsageId:D}",
            snap.MissingInputCodes
        );
        Assert.DoesNotContain(
            $"USAGE_OCCURRED_AT_MISSING:{voidBoundHop.UsageId:D}",
            snap.MissingInputCodes
        );
        Assert.DoesNotContain("BOIL_HOPS_MISSING", snap.MissingInputCodes);

        Assert.Equal(2, snap.UsageInputs.Count);
        Assert.Contains(
            snap.UsageInputs,
            u =>
                u.UsageId == boundWithTime.UsageId
                && u.UsageRevisionId == boundWithTime.RevisionId
                && u.CanonicalAtCalculationId == canon1
                && u.EffectiveAlphaAcidPercent == 12m
                && u.EffectiveAlphaAcidPercentSource == "Snapshot"
        );
        Assert.Contains(
            snap.UsageInputs,
            u =>
                u.UsageId == boundMissingTime.UsageId
                && u.UsageRevisionId == boundMissingTime.RevisionId
                && u.CanonicalAtCalculationId == canon2
                && u.EffectiveAlphaAcidPercent == 8.5m
                && u.EffectiveAlphaAcidPercentSource == "Snapshot"
        );
    }

    [Fact]
    public void Pending_and_equal_bounds_boil_steps_preserve_bound_hops_while_null_step_excludes_hops_and_keeps_unknown_kind()
    {
        var calc = CreateRealCalculator();

        // Pending step + bound hop with known OccurredAt and null AA
        var pendingBoundHop = HopUsage(
            "PendingBound",
            30m,
            "g",
            "WholeLeaf",
            alphaAcidPercent: null,
            occurredAt: BoilStartUtc.AddMinutes(10),
            usageId: DeterministicGuid("pending-bound"),
            revisionId: DeterministicGuid("pending-bound-rev"),
            eventStepId: BoilStepId
        );
        var pendingStep = new BrewActualResultBoilStep(
            UserId,
            SessionId,
            BoilStepId,
            ConcurrencyVersion: 2,
            Kind: "Timed",
            Status: "Pending",
            ActualStartAt: null,
            ActualEndAt: null
        );
        var pendingRes = calc.Calculate(
            BaseFactsWithUsages(pendingBoundHop) with
            {
                BoilStep = pendingStep,
            }
        );
        Assert.True(pendingRes.IsSuccess);
        Assert.Null(pendingRes.Value!.Ibu);
        var pendingInput = Assert.Single(pendingRes.Value.UsageInputs);
        Assert.Equal(pendingBoundHop.UsageId, pendingInput.UsageId);
        Assert.Equal(pendingBoundHop.RevisionId, pendingInput.UsageRevisionId);
        Assert.Null(pendingInput.EffectiveAlphaAcidPercent);
        Assert.Equal("Unknown", pendingInput.EffectiveAlphaAcidPercentSource);

        // Completed with equal bounds + bound hop with missing OccurredAt
        var equalBoundsBoundHop = HopUsage(
            "EqualBoundsBound",
            30m,
            "g",
            "WholeLeaf",
            alphaAcidPercent: 11m,
            occurredAt: null,
            usageId: DeterministicGuid("equal-bounds-bound"),
            revisionId: DeterministicGuid("equal-bounds-bound-rev"),
            eventStepId: BoilStepId
        );
        var equalRes = calc.Calculate(
            BaseFactsWithUsages(equalBoundsBoundHop) with
            {
                BoilStep = CompletedBoilStep(BoilEndUtc, BoilEndUtc),
            }
        );
        Assert.True(equalRes.IsSuccess);
        Assert.Null(equalRes.Value!.Ibu);
        Assert.Contains("BOIL_STEP_DURATION_NOT_POSITIVE", equalRes.Value.MissingInputCodes);
        Assert.Contains(
            $"USAGE_OCCURRED_AT_MISSING:{equalBoundsBoundHop.UsageId:D}",
            equalRes.Value.MissingInputCodes
        );
        var equalInput = Assert.Single(equalRes.Value.UsageInputs);
        Assert.Equal(equalBoundsBoundHop.UsageId, equalInput.UsageId);
        Assert.Equal(11m, equalInput.EffectiveAlphaAcidPercent);

        // Null boil step excludes hops even if EventStepId is set, while preserving unknown IngredientKind
        var unknownKind = HopUsage(
            "MysteryKind",
            10m,
            "g",
            null,
            alphaAcidPercent: 5m,
            occurredAt: BoilStartUtc,
            usageId: DeterministicGuid("null-step-unknown-kind"),
            revisionId: DeterministicGuid("null-step-unknown-kind-rev"),
            ingredientKind: null
        );
        var nullStepRes = calc.Calculate(
            BaseFactsWithUsages(pendingBoundHop, unknownKind) with
            {
                BoilStep = null,
            }
        );
        Assert.True(nullStepRes.IsSuccess);
        Assert.Null(nullStepRes.Value!.Ibu);
        Assert.Contains("BOIL_STEP_MISSING", nullStepRes.Value.MissingInputCodes);
        Assert.Contains(
            $"USAGE_INGREDIENT_KIND_UNKNOWN:{unknownKind.UsageId:D}",
            nullStepRes.Value.MissingInputCodes
        );
        var onlyUnknownInput = Assert.Single(nullStepRes.Value.UsageInputs);
        Assert.Equal(unknownKind.UsageId, onlyUnknownInput.UsageId);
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
