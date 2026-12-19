using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using static BrewBotApp.Application.Tests.BrewMeasurements.BrewActualResultTestData;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewActualResultCorrectionTests
{
    [Fact]
    public void Refractometer_fg_with_alcohol_uses_selected_og_brix_with_wcf_without_double_dividing()
    {
        var calc = CreateRealCalculator();
        var ogRevId = DeterministicGuid("og-ref-13");
        var fgRevId = DeterministicGuid("fg-ref-6.24");

        var facts = new BrewActualResultFacts(
            UserId,
            SessionId,
            [
                RefractometerSelection(
                    "OG",
                    13.00m,
                    "PostBoil",
                    "BeforeAlcohol",
                    1.04m,
                    revisionId: ogRevId
                ),
                RefractometerSelection(
                    "FG",
                    6.24m,
                    "Fermentation",
                    "AlcoholPresent",
                    1.04m,
                    revisionId: fgRevId
                ),
            ],
            null,
            []
        );

        var res = calc.Calculate(facts);
        Assert.True(res.IsSuccess);
        var snap = res.Value!;

        var ogInput = snap.MeasurementInputs.Single(i => i.Role == "OG");
        Assert.Equal("Calculated", ogInput.CorrectionOutcome.State);
        Assert.Equal(12.500m, ogInput.CorrectionOutcome.CorrectedValue);
        Assert.Equal("Brix", ogInput.CorrectionOutcome.CorrectedUnit);

        var fgInput = snap.MeasurementInputs.Single(i => i.Role == "FG");
        Assert.Equal("Calculated", fgInput.CorrectionOutcome.State);
        Assert.Equal(1.01117m, fgInput.CorrectionOutcome.CorrectedValue);
        Assert.Equal("SG", fgInput.CorrectionOutcome.CorrectedUnit);
        Assert.Equal(ogRevId, fgInput.CorrectionOutcome.OriginalExtractRevisionId);
        Assert.Equal(12.500m, fgInput.CorrectionOutcome.OriginalExtractBrix);
        Assert.Null(fgInput.CorrectionId);
    }

    [Fact]
    public void Independent_hydrometer_and_before_alcohol_refractometer_fg_do_not_depend_on_og()
    {
        var calc = CreateRealCalculator();

        var hydroFacts = new BrewActualResultFacts(
            UserId,
            SessionId,
            [HydrometerSelection("FG", 1.010m, "Fermentation", "AlcoholPresent")],
            null,
            []
        );
        var hydroRes = calc.Calculate(hydroFacts);
        Assert.True(hydroRes.IsSuccess);
        var hydroFg = hydroRes.Value!.MeasurementInputs.Single(i => i.Role == "FG");
        Assert.Equal("Calculated", hydroFg.CorrectionOutcome.State);
        Assert.Equal(1.010m, hydroFg.CorrectionOutcome.CorrectedValue);
        Assert.Null(hydroFg.CorrectionOutcome.OriginalExtractRevisionId);

        var refBeforeAlcoholFacts = new BrewActualResultFacts(
            UserId,
            SessionId,
            [RefractometerSelection("FG", 10.40m, "Fermentation", "BeforeAlcohol", 1.04m)],
            null,
            []
        );
        var refRes = calc.Calculate(refBeforeAlcoholFacts);
        Assert.True(refRes.IsSuccess);
        var refFg = refRes.Value!.MeasurementInputs.Single(i => i.Role == "FG");
        Assert.Equal("Calculated", refFg.CorrectionOutcome.State);
        Assert.Equal(10.000m, refFg.CorrectionOutcome.CorrectedValue);
        Assert.Equal("Brix", refFg.CorrectionOutcome.CorrectedUnit);
        Assert.Null(refFg.CorrectionOutcome.OriginalExtractRevisionId);
    }

    [Fact]
    public void Candidate_matching_prefers_previous_then_operation_created_then_smallest_guid_ignoring_created_at()
    {
        var calc = CreateRealCalculator();
        var revId = DeterministicGuid("og-priority-rev");
        var idLow = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var idMid = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var idHigh = Guid.Parse("00000000-0000-0000-0000-000000000003");
        var sameTime = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

        BrewMeasurementCorrection MakeCandidate(Guid id, DateTimeOffset createdAt) =>
            new(
                id,
                revId,
                "hydrometer_temp_lyons",
                "1.0.0",
                "Calculated",
                1.050m,
                "SG",
                null,
                null,
                null,
                createdAt
            );

        // 1. Previous wins over OperationCreated and smallest Guid (even with older/equal CreatedAt)
        var c1 = MakeCandidate(idLow, sameTime.AddMinutes(5));
        var c2 = MakeCandidate(idMid, sameTime);
        var c3 = MakeCandidate(idHigh, sameTime);
        var r1 = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection(
                        "OG",
                        1.050m,
                        "PostBoil",
                        revisionId: revId,
                        candidates: [c3, c1, c2],
                        prevCorrId: idHigh,
                        opCorrId: idMid
                    ),
                ],
                null,
                []
            )
        );
        Assert.True(r1.IsSuccess);
        Assert.Equal(idHigh, r1.Value!.MeasurementInputs.Single().CorrectionId);

        // 2. OperationCreated wins over smallest Guid when Previous does not match
        var r2 = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection(
                        "OG",
                        1.050m,
                        "PostBoil",
                        revisionId: revId,
                        candidates: [c3, c2, c1],
                        prevCorrId: DeterministicGuid("non-matching-prev"),
                        opCorrId: idMid
                    ),
                ],
                null,
                []
            )
        );
        Assert.True(r2.IsSuccess);
        Assert.Equal(idMid, r2.Value!.MeasurementInputs.Single().CorrectionId);

        // 3. Smallest Guid wins when neither Previous nor OperationCreated matches, independent of permutation and CreatedAt
        var r3a = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection(
                        "OG",
                        1.050m,
                        "PostBoil",
                        revisionId: revId,
                        candidates: [c3, c2, c1]
                    ),
                ],
                null,
                []
            )
        );
        var r3b = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection(
                        "OG",
                        1.050m,
                        "PostBoil",
                        revisionId: revId,
                        candidates: [c1, c3, c2]
                    ),
                ],
                null,
                []
            )
        );
        Assert.True(r3a.IsSuccess);
        Assert.True(r3b.IsSuccess);
        Assert.Equal(idLow, r3a.Value!.MeasurementInputs.Single().CorrectionId);
        Assert.Equal(idLow, r3b.Value!.MeasurementInputs.Single().CorrectionId);
    }

    [Fact]
    public void Candidate_matching_checks_every_distinguishing_field_including_og_revision_id_a_b_a_and_unavailable()
    {
        var calc = CreateRealCalculator();
        var ogRev1 = DeterministicGuid("og-r1");
        var ogRev2 = DeterministicGuid("og-r2");
        var fgRev = DeterministicGuid("fg-r1");
        var corrForR1 = DeterministicGuid("corr-fg-r1");
        var sameTime = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

        var candidateR1 = new BrewMeasurementCorrection(
            corrForR1,
            fgRev,
            "refractometer_terrill_cubic",
            "1.0.0",
            "Calculated",
            1.01117m,
            "SG",
            ogRev1,
            12.500m,
            null,
            sameTime
        );

        // OG R1 -> matches corrForR1
        var resA1 = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    RefractometerSelection(
                        "OG",
                        13.00m,
                        "PostBoil",
                        "BeforeAlcohol",
                        1.04m,
                        revisionId: ogRev1
                    ),
                    RefractometerSelection(
                        "FG",
                        6.24m,
                        "Fermentation",
                        "AlcoholPresent",
                        1.04m,
                        revisionId: fgRev,
                        candidates: [candidateR1]
                    ),
                ],
                null,
                []
            )
        );
        Assert.True(resA1.IsSuccess);
        Assert.Equal(
            corrForR1,
            resA1.Value!.MeasurementInputs.Single(i => i.Role == "FG").CorrectionId
        );

        // OG R1 -> R2 with SAME numeric value 13.00 Brix -> OriginalExtractRevisionId differs -> CorrectionId must be null!
        var resB = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    RefractometerSelection(
                        "OG",
                        13.00m,
                        "PostBoil",
                        "BeforeAlcohol",
                        1.04m,
                        revisionId: ogRev2
                    ),
                    RefractometerSelection(
                        "FG",
                        6.24m,
                        "Fermentation",
                        "AlcoholPresent",
                        1.04m,
                        revisionId: fgRev,
                        candidates: [candidateR1]
                    ),
                ],
                null,
                []
            )
        );
        Assert.True(resB.IsSuccess);
        Assert.Null(resB.Value!.MeasurementInputs.Single(i => i.Role == "FG").CorrectionId);

        // A -> B -> A: switching back to OG R1 reuses corrForR1 again
        var resA2 = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    RefractometerSelection(
                        "OG",
                        13.00m,
                        "PostBoil",
                        "BeforeAlcohol",
                        1.04m,
                        revisionId: ogRev1
                    ),
                    RefractometerSelection(
                        "FG",
                        6.24m,
                        "Fermentation",
                        "AlcoholPresent",
                        1.04m,
                        revisionId: fgRev,
                        candidates: [candidateR1]
                    ),
                ],
                null,
                []
            )
        );
        Assert.True(resA2.IsSuccess);
        Assert.Equal(
            corrForR1,
            resA2.Value!.MeasurementInputs.Single(i => i.Role == "FG").CorrectionId
        );

        // Clearing OG produces reproducible Unavailable outcome without turning historical value into a number
        var resClearedOg = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    RefractometerSelection(
                        "FG",
                        6.24m,
                        "Fermentation",
                        "AlcoholPresent",
                        1.04m,
                        revisionId: fgRev,
                        candidates: [candidateR1]
                    ),
                ],
                null,
                []
            )
        );
        Assert.True(resClearedOg.IsSuccess);
        var fgCleared = resClearedOg.Value!.MeasurementInputs.Single(i => i.Role == "FG");
        Assert.Equal("Unavailable", fgCleared.CorrectionOutcome.State);
        Assert.Null(fgCleared.CorrectionOutcome.CorrectedValue);
        Assert.Null(fgCleared.CorrectionId);
        Assert.Contains("FG_CORRECTION_UNAVAILABLE", resClearedOg.Value.MissingInputCodes);

        // Each single differing field on candidate prevents match
        var mismatchedCandidates = new[]
        {
            candidateR1 with
            {
                MeasurementRevisionId = DeterministicGuid("other-rev"),
            },
            candidateR1 with
            {
                FormulaKey = "other_formula",
            },
            candidateR1 with
            {
                FormulaVersion = "2.0.0",
            },
            candidateR1 with
            {
                State = "Unavailable",
            },
            candidateR1 with
            {
                CorrectedValue = 1.01118m,
            },
            candidateR1 with
            {
                CorrectedUnit = "Brix",
            },
            candidateR1 with
            {
                OriginalExtractRevisionId = ogRev2,
            },
            candidateR1 with
            {
                OriginalExtractBrix = 12.501m,
            },
            candidateR1 with
            {
                UnavailableReason = "SomeReason",
            },
        };
        foreach (var bad in mismatchedCandidates)
        {
            var r = calc.Calculate(
                new BrewActualResultFacts(
                    UserId,
                    SessionId,
                    [
                        RefractometerSelection(
                            "OG",
                            13.00m,
                            "PostBoil",
                            "BeforeAlcohol",
                            1.04m,
                            revisionId: ogRev1
                        ),
                        RefractometerSelection(
                            "FG",
                            6.24m,
                            "Fermentation",
                            "AlcoholPresent",
                            1.04m,
                            revisionId: fgRev,
                            candidates: [bad]
                        ),
                    ],
                    null,
                    []
                )
            );
            Assert.True(r.IsSuccess);
            Assert.Null(r.Value!.MeasurementInputs.Single(i => i.Role == "FG").CorrectionId);
        }
    }

    [Fact]
    public void Missing_calibration_and_invalid_wcf_stay_unavailable_and_never_fall_back_to_raw()
    {
        var calc = CreateRealCalculator();

        // Hydrometer without calibration temperatures
        var hydroNoCal = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [HydrometerSelection("OG", 1.050m, "PostBoil", tempC: null, calTempC: null)],
                null,
                []
            )
        );
        Assert.True(hydroNoCal.IsSuccess);
        Assert.Null(hydroNoCal.Value!.OgBrix);
        var ogIn = hydroNoCal.Value.MeasurementInputs.Single(i => i.Role == "OG");
        Assert.Equal("Unavailable", ogIn.CorrectionOutcome.State);
        Assert.Null(ogIn.CorrectionOutcome.CorrectedValue);
        Assert.Contains("OG_CORRECTION_UNAVAILABLE", hydroNoCal.Value.MissingInputCodes);

        // Refractometer with invalid WCF (0)
        var refBadWcf = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [RefractometerSelection("OG", 13.00m, "PostBoil", "BeforeAlcohol", wcf: 0m)],
                null,
                []
            )
        );
        Assert.True(refBadWcf.IsSuccess);
        Assert.Null(refBadWcf.Value!.OgBrix);
        Assert.Equal(
            "Unavailable",
            refBadWcf.Value.MeasurementInputs.Single().CorrectionOutcome.State
        );
    }

    [Fact]
    public void Unavailable_candidate_is_reused_on_exact_reason_match_and_rejected_on_reason_mismatch()
    {
        var calc = CreateRealCalculator();
        var fgRev = DeterministicGuid("fg-unavail-reuse");
        var unavailId = DeterministicGuid("corr-unavail-exact");
        var matchingUnavailable = new BrewMeasurementCorrection(
            unavailId,
            fgRev,
            "refractometer_terrill_cubic",
            "1.0.0",
            "Unavailable",
            null,
            null,
            null,
            null,
            "MissingSelectedOriginalGravity",
            BoilStartUtc
        );

        var exactRes = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    RefractometerSelection(
                        "FG",
                        6.24m,
                        "Fermentation",
                        "AlcoholPresent",
                        1.04m,
                        revisionId: fgRev,
                        candidates: [matchingUnavailable]
                    ),
                ],
                null,
                []
            )
        );
        Assert.True(exactRes.IsSuccess);
        Assert.Equal(unavailId, exactRes.Value!.MeasurementInputs.Single().CorrectionId);

        var mismatchedReason = matchingUnavailable with { UnavailableReason = "OtherReason" };
        var mismatchRes = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    RefractometerSelection(
                        "FG",
                        6.24m,
                        "Fermentation",
                        "AlcoholPresent",
                        1.04m,
                        revisionId: fgRev,
                        candidates: [mismatchedReason]
                    ),
                ],
                null,
                []
            )
        );
        Assert.True(mismatchRes.IsSuccess);
        Assert.Null(mismatchRes.Value!.MeasurementInputs.Single().CorrectionId);
    }
}
