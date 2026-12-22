using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewMeasurementPreviewConsequencesTests
{
    private static readonly Guid revId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid calcId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid selId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid measId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    [Fact]
    public void Revise_consequences_distinguish_CurrentCalculationReplaced_and_ActualResultCreated_without_CurrentCalculationCleared()
    {
        var codesWithCalc = BrewMeasurementRoleRules.BuildRevisionConsequenceCodes(
            calcId,
            ["PostBoilVolume"]
        );
        Assert.Contains("CurrentCalculationReplaced", codesWithCalc);
        Assert.DoesNotContain("CurrentCalculationCleared", codesWithCalc);
        Assert.DoesNotContain("ActualResultCreated", codesWithCalc);

        var msgsWithCalc = BrewMeasurementRoleRules.BuildRevisionConsequences(
            revId,
            ["PostBoilVolume"],
            calcId
        );
        Assert.Contains(
            msgsWithCalc,
            m =>
                m.Contains(calcId.ToString("D"), StringComparison.Ordinal)
                && m.Contains("ActualResult", StringComparison.Ordinal)
        );
        Assert.DoesNotContain(
            msgsWithCalc,
            m => m.Contains("will be cleared", StringComparison.OrdinalIgnoreCase)
        );

        var codesWithoutCalc = BrewMeasurementRoleRules.BuildRevisionConsequenceCodes(
            null,
            ["PostBoilVolume"]
        );
        Assert.Contains("ActualResultCreated", codesWithoutCalc);
        Assert.DoesNotContain("CurrentCalculationCleared", codesWithoutCalc);
        Assert.DoesNotContain("CurrentCalculationReplaced", codesWithoutCalc);

        var msgsWithoutCalc = BrewMeasurementRoleRules.BuildRevisionConsequences(
            revId,
            ["PostBoilVolume"],
            null
        );
        Assert.Contains(msgsWithoutCalc, m => m.Contains("ActualResult", StringComparison.Ordinal));
    }

    [Fact]
    public void SelectionChange_consequences_distinguish_CurrentCalculationReplaced_and_ActualResultCreated_for_Set_and_Clear()
    {
        foreach (var action in new[] { "Set", "Clear" })
        {
            var codesWithCalc = BrewMeasurementRoleRules.BuildSelectionChangeConsequenceCodes(
                "PostBoilVolume",
                action,
                calcId
            );
            Assert.Contains("CurrentCalculationReplaced", codesWithCalc);
            Assert.DoesNotContain("CurrentCalculationCleared", codesWithCalc);
            Assert.DoesNotContain("ActualResultCreated", codesWithCalc);

            var msgsWithCalc = BrewMeasurementRoleRules.BuildSelectionChangeConsequences(
                "PostBoilVolume",
                action,
                calcId
            );
            Assert.Contains(
                msgsWithCalc,
                m =>
                    m.Contains(calcId.ToString("D"), StringComparison.Ordinal)
                    && m.Contains("ActualResult", StringComparison.Ordinal)
            );

            var codesWithoutCalc = BrewMeasurementRoleRules.BuildSelectionChangeConsequenceCodes(
                "PostBoilVolume",
                action,
                null
            );
            Assert.Contains("ActualResultCreated", codesWithoutCalc);
            Assert.DoesNotContain("CurrentCalculationCleared", codesWithoutCalc);
            Assert.DoesNotContain("CurrentCalculationReplaced", codesWithoutCalc);
        }
    }

    private static bool IsConditionalDependentFgMessage(string message) =>
        message.Contains("attempt", StringComparison.OrdinalIgnoreCase)
        && message.Contains("Unavailable", StringComparison.Ordinal)
        && message.Contains("FG inputs", StringComparison.OrdinalIgnoreCase);

    private static bool IsConditionalNoOgDependentFgMessage(string message) =>
        message.Contains("Unavailable", StringComparison.Ordinal)
        && !message.Contains("until OG is selected", StringComparison.OrdinalIgnoreCase)
        && message.Contains("FG or OG inputs", StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void Dependent_FG_refractometer_preview_uses_conditional_wording_for_both_FG_and_OG_and_rejects_legacy_unconditional_phrases()
    {
        // Negative control: exact pre-fix unconditional phrases from 88c44e1 MUST be rejected by our predicates.
        Assert.False(
            IsConditionalDependentFgMessage(
                "Selected dependent refractometer FG correction will be recalculated using the revised OG (or marked Unavailable if the revised OG correction is unavailable)."
            )
        );
        Assert.False(
            IsConditionalDependentFgMessage(
                "Revised refractometer FG correction will be recalculated using the selected OG (or marked Unavailable if the OG correction is unavailable)."
            )
        );
        Assert.False(
            IsConditionalDependentFgMessage(
                "Selected dependent refractometer FG correction will be recalculated using the newly selected OG (or marked Unavailable if the OG correction is unavailable)."
            )
        );
        Assert.False(
            IsConditionalDependentFgMessage(
                "Newly selected refractometer FG correction will be calculated using the selected OG (or marked Unavailable if the OG correction is unavailable)."
            )
        );
        Assert.False(
            IsConditionalNoOgDependentFgMessage(
                "No OG is currently selected; revised refractometer FG correction will be recorded as Unavailable until OG is selected."
            )
        );
        Assert.False(
            IsConditionalNoOgDependentFgMessage(
                "No OG is currently selected; newly selected refractometer FG correction will be recorded as Unavailable until OG is selected."
            )
        );

        var ogDep = new BrewMeasurementDependencyBinding(
            BrewMeasurementDependencyBinding.KindSelected,
            "OG",
            selId,
            1L,
            measId,
            1L,
            revId,
            1,
            "Refractometer",
            "BeforeAlcohol"
        );
        var fgDep = new BrewMeasurementDependencyBinding(
            BrewMeasurementDependencyBinding.KindSelected,
            "FG",
            selId,
            1L,
            measId,
            1L,
            revId,
            1,
            "Refractometer",
            "AlcoholPresent"
        );

        // 1. Revise dependent FG with selected OG -> FgCorrectionAttemptsSelectedOg
        var revFgCodes = BrewMeasurementRoleRules.BuildRevisionConsequenceCodes(
            calcId,
            ["FG"],
            isCurrentDependentFg: true,
            isProposedDependentFg: true,
            dependency: ogDep
        );
        Assert.Contains("FgCorrectionAttemptsSelectedOg", revFgCodes);
        Assert.DoesNotContain("FgCorrectionUsesSelectedOg", revFgCodes);

        var revFgMsgs = BrewMeasurementRoleRules.BuildRevisionConsequences(
            revId,
            ["FG"],
            calcId,
            isCurrentDependentFg: true,
            isProposedDependentFg: true,
            dependency: ogDep
        );
        Assert.Contains(
            revFgMsgs,
            m =>
                m.Contains("using the selected OG", StringComparison.Ordinal)
                && IsConditionalDependentFgMessage(m)
        );

        // 2. Revise OG with selected dependent FG -> DependentFgCorrectionRecalculated + conditional wording
        var revOgCodes = BrewMeasurementRoleRules.BuildRevisionConsequenceCodes(
            calcId,
            ["OG"],
            dependency: fgDep
        );
        Assert.Contains("DependentFgCorrectionRecalculated", revOgCodes);

        var revOgMsgs = BrewMeasurementRoleRules.BuildRevisionConsequences(
            revId,
            ["OG"],
            calcId,
            dependency: fgDep
        );
        Assert.Contains(
            revOgMsgs,
            m =>
                m.Contains("using the revised OG", StringComparison.Ordinal)
                && IsConditionalDependentFgMessage(m)
        );

        // 3. ChangeSelection Set dependent FG with selected OG -> FgCorrectionAttemptsSelectedOg
        var selFgCodes = BrewMeasurementRoleRules.BuildSelectionChangeConsequenceCodes(
            "FG",
            "Set",
            calcId,
            isTargetDependentFg: true,
            hasSelectedOg: true
        );
        Assert.Contains("FgCorrectionAttemptsSelectedOg", selFgCodes);
        Assert.DoesNotContain("FgCorrectionUsesSelectedOg", selFgCodes);

        var selFgMsgs = BrewMeasurementRoleRules.BuildSelectionChangeConsequences(
            "FG",
            "Set",
            calcId,
            isTargetDependentFg: true,
            hasSelectedOg: true
        );
        Assert.Contains(
            selFgMsgs,
            m =>
                m.Contains("using the selected OG", StringComparison.Ordinal)
                && IsConditionalDependentFgMessage(m)
        );

        // 4. ChangeSelection Set OG with selected dependent FG -> DependentFgCorrectionRecalculated + conditional wording
        var selOgCodes = BrewMeasurementRoleRules.BuildSelectionChangeConsequenceCodes(
            "OG",
            "Set",
            calcId,
            hasSelectedDependentFg: true
        );
        Assert.Contains("DependentFgCorrectionRecalculated", selOgCodes);

        var selOgMsgs = BrewMeasurementRoleRules.BuildSelectionChangeConsequences(
            "OG",
            "Set",
            calcId,
            hasSelectedDependentFg: true
        );
        Assert.Contains(
            selOgMsgs,
            m =>
                m.Contains("using the newly selected OG", StringComparison.Ordinal)
                && IsConditionalDependentFgMessage(m)
        );

        // 5. Dependent FG without OG (both Revise and ChangeSelection) does not promise selecting OG alone is sufficient
        var revNoOgMsgs = BrewMeasurementRoleRules.BuildRevisionConsequences(
            revId,
            ["FG"],
            calcId,
            isCurrentDependentFg: true,
            isProposedDependentFg: true,
            dependency: BrewMeasurementDependencyBinding.None()
        );
        Assert.Contains(revNoOgMsgs, IsConditionalNoOgDependentFgMessage);

        var selNoOgMsgs = BrewMeasurementRoleRules.BuildSelectionChangeConsequences(
            "FG",
            "Set",
            calcId,
            isTargetDependentFg: true,
            hasSelectedOg: false
        );
        Assert.Contains(selNoOgMsgs, IsConditionalNoOgDependentFgMessage);
    }
}
