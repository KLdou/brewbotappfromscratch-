using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using static BrewBotApp.Application.Tests.BrewMeasurements.BrewActualResultTestData;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewActualResultIntegrityTests
{
    [Fact]
    public void Foreign_owner_or_session_and_empty_required_ids_return_invalid_data()
    {
        var calc = CreateRealCalculator();

        AssertInvalidData(
            calc.Calculate(new BrewActualResultFacts(Guid.Empty, SessionId, [], null, []))
        );
        AssertInvalidData(
            calc.Calculate(new BrewActualResultFacts(UserId, Guid.Empty, [], null, []))
        );

        var foreignSel = HydrometerSelection("OG", 1.050m, "PostBoil") with
        {
            UserId = OtherUserId,
        };
        AssertInvalidData(
            calc.Calculate(new BrewActualResultFacts(UserId, SessionId, [foreignSel], null, []))
        );

        var foreignSessionSel = HydrometerSelection("OG", 1.050m, "PostBoil") with
        {
            BrewSessionId = OtherSessionId,
        };
        AssertInvalidData(
            calc.Calculate(
                new BrewActualResultFacts(UserId, SessionId, [foreignSessionSel], null, [])
            )
        );

        var foreignBoil = CompletedBoilStep() with { UserId = OtherUserId };
        AssertInvalidData(
            calc.Calculate(new BrewActualResultFacts(UserId, SessionId, [], foreignBoil, []))
        );

        var foreignUsage = HopUsage("H", 30m, "g", "WholeLeaf", 12m, BoilStartUtc) with
        {
            BrewSessionId = OtherSessionId,
        };
        AssertInvalidData(
            calc.Calculate(new BrewActualResultFacts(UserId, SessionId, [], null, [foreignUsage]))
        );
    }

    [Fact]
    public void Broken_current_revision_chain_void_selection_incompatible_role_and_duplicates_return_invalid_data()
    {
        var calc = CreateRealCalculator();

        // Broken revision link on selection
        var og = HydrometerSelection("OG", 1.050m, "PostBoil");
        var brokenSel = og with { CurrentRevisionId = DeterministicGuid("different-rev") };
        AssertInvalidData(
            calc.Calculate(new BrewActualResultFacts(UserId, SessionId, [brokenSel], null, []))
        );

        // Void selection revision
        var voidSel = og with
        {
            CurrentRevisionIsVoid = true,
        };
        AssertInvalidData(
            calc.Calculate(new BrewActualResultFacts(UserId, SessionId, [voidSel], null, []))
        );

        // Incompatible role (PreBoilGravity with AlcoholPresent or PostBoil)
        var badPreBoil1 = HydrometerSelection(
            "PreBoilGravity",
            1.050m,
            "PreBoil",
            "AlcoholPresent"
        );
        AssertInvalidData(
            calc.Calculate(new BrewActualResultFacts(UserId, SessionId, [badPreBoil1], null, []))
        );
        var badPreBoil2 = HydrometerSelection(
            "PreBoilGravity",
            1.050m,
            "PostBoil",
            "BeforeAlcohol"
        );
        AssertInvalidData(
            calc.Calculate(new BrewActualResultFacts(UserId, SessionId, [badPreBoil2], null, []))
        );

        // Duplicate role
        var og2 = HydrometerSelection(
            "OG",
            1.055m,
            "PostBoil",
            measurementId: DeterministicGuid("m2"),
            revisionId: DeterministicGuid("r2")
        );
        AssertInvalidData(
            calc.Calculate(new BrewActualResultFacts(UserId, SessionId, [og, og2], null, []))
        );

        // Broken current revision link on usage
        var usage = HopUsage("H", 30m, "g", "WholeLeaf", 12m, BoilStartUtc);
        var brokenUsage = usage with { RevisionId = DeterministicGuid("other-usage-rev") };
        AssertInvalidData(
            calc.Calculate(new BrewActualResultFacts(UserId, SessionId, [], null, [brokenUsage]))
        );

        // Duplicate usageId
        var dupUsage = usage with
        {
            CurrentRevisionId = DeterministicGuid("r-dup"),
            RevisionId = DeterministicGuid("r-dup"),
        };
        AssertInvalidData(
            calc.Calculate(
                new BrewActualResultFacts(UserId, SessionId, [], null, [usage, dupUsage])
            )
        );

        // Conflicting candidate correction content for same CorrectionId
        var cid = DeterministicGuid("conflict-corr");
        var c1 = new BrewMeasurementCorrection(
            cid,
            og.CurrentRevisionId,
            "hydrometer_temp_lyons",
            "1.0.0",
            "Calculated",
            1.050m,
            "SG",
            null,
            null,
            null,
            BoilStartUtc
        );
        var c2 = c1 with { CorrectedValue = 1.055m };
        var conflictingSel = og with { CandidateCorrections = [c1, c2] };
        AssertInvalidData(
            calc.Calculate(new BrewActualResultFacts(UserId, SessionId, [conflictingSel], null, []))
        );
    }

    [Fact]
    public void Reverse_boil_interval_and_sub_microsecond_timestamps_return_invalid_data()
    {
        var calc = CreateRealCalculator();

        // Reverse interval
        var reverseBoil = CompletedBoilStep(BoilEndUtc, BoilStartUtc);
        AssertInvalidData(
            calc.Calculate(new BrewActualResultFacts(UserId, SessionId, [], reverseBoil, []))
        );

        // Sub-microsecond precision (1 tick = 100 ns)
        var subMicroBoil = CompletedBoilStep(BoilStartUtc.AddTicks(1), BoilEndUtc);
        AssertInvalidData(
            calc.Calculate(new BrewActualResultFacts(UserId, SessionId, [], subMicroBoil, []))
        );

        var subMicroUsage = HopUsage("H", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddTicks(3));
        AssertInvalidData(
            calc.Calculate(
                new BrewActualResultFacts(
                    UserId,
                    SessionId,
                    [],
                    CompletedBoilStep(),
                    [subMicroUsage]
                )
            )
        );
    }

    [Fact]
    public void Previous_correction_from_replaced_revision_is_ignored_without_failing_calculation()
    {
        var calc = CreateRealCalculator();
        var oldRevId = DeterministicGuid("old-og-rev");
        var newRevId = DeterministicGuid("new-og-rev");
        var oldCorrId = DeterministicGuid("old-og-corr");
        var oldCandidate = new BrewMeasurementCorrection(
            oldCorrId,
            oldRevId,
            "hydrometer_temp_lyons",
            "1.0.0",
            "Calculated",
            1.050m,
            "SG",
            null,
            null,
            null,
            BoilStartUtc
        );

        var res = calc.Calculate(
            new BrewActualResultFacts(
                UserId,
                SessionId,
                [
                    HydrometerSelection(
                        "OG",
                        1.052m,
                        "PostBoil",
                        revisionId: newRevId,
                        candidates: [oldCandidate],
                        prevCorrId: oldCorrId
                    ),
                ],
                null,
                []
            )
        );

        Assert.True(res.IsSuccess);
        Assert.Null(res.Value!.MeasurementInputs.Single().CorrectionId);
        Assert.Equal(1.052m, res.Value.MeasurementInputs.Single().CorrectionOutcome.CorrectedValue);
    }

    private static void AssertInvalidData(CommandResult<BrewActualResultSnapshot> result)
    {
        Assert.False(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.NotNull(result.Error);
        Assert.Equal(CommandFailureKind.InvalidData, result.Error!.Kind);
    }
}
