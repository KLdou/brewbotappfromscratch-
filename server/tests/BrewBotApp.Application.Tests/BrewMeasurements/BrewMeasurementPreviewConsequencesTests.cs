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

    [Fact]
    public void Revision_consequences_and_codes_match_explicit_ordered_expectations_across_all_role_and_dependency_branches()
    {
        Assert.Throws<ArgumentNullException>(() =>
            BrewMeasurementRoleRules.BuildRevisionConsequences(revId, null!, calcId)
        );
        Assert.Throws<ArgumentNullException>(() =>
            BrewMeasurementRoleRules.BuildRevisionConsequenceCodes(calcId, null!)
        );

        var depFg = new BrewMeasurementDependencyBinding(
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
        var indepFg = new BrewMeasurementDependencyBinding(
            BrewMeasurementDependencyBinding.KindSelected,
            "FG",
            selId,
            1L,
            measId,
            1L,
            revId,
            1,
            "Hydrometer",
            "AlcoholPresent"
        );
        var selectedOg = new BrewMeasurementDependencyBinding(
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

        var revHeader =
            $"Previous instrument corrections remain attached to revision {revId:D} and are not copied to the new revision.";
        var calcReplacedMsg =
            $"Current session calculation {calcId:D} will be replaced with a new ActualResult calculation while preserving historical calculations.";
        const string calcCreatedMsg = "A new ActualResult session calculation will be created.";

        // 1. OG with dependent FG and existing calculation
        Assert.Equal(
            [
                "PreviousCorrectionsStayOnPreviousRevision",
                "SelectedRolesRetained",
                "CurrentCalculationReplaced",
                "RoleOgAffectsAbv",
                "DependentFgCorrectionRecalculated",
            ],
            BrewMeasurementRoleRules.BuildRevisionConsequenceCodes(
                calcId,
                ["OG"],
                dependency: depFg
            )
        );
        Assert.Equal(
            [
                revHeader,
                "Selected role assignments (OG) will remain on this measurement.",
                calcReplacedMsg,
                "Revising OG affects ABV calculations.",
                "Selected dependent refractometer FG correction will attempt recalculation using the revised OG (or be recorded as Unavailable if the FG inputs or revised OG correction are unavailable).",
            ],
            BrewMeasurementRoleRules.BuildRevisionConsequences(
                revId,
                ["OG"],
                calcId,
                dependency: depFg
            )
        );

        // 2. OG with independent FG and no current calculation
        Assert.Equal(
            [
                "PreviousCorrectionsStayOnPreviousRevision",
                "SelectedRolesRetained",
                "ActualResultCreated",
                "RoleOgAffectsAbv",
                "SelectedFgIndependentNotRecalculated",
            ],
            BrewMeasurementRoleRules.BuildRevisionConsequenceCodes(
                null,
                ["OG"],
                dependency: indepFg
            )
        );
        Assert.Equal(
            [
                revHeader,
                "Selected role assignments (OG) will remain on this measurement.",
                calcCreatedMsg,
                "Revising OG affects ABV calculations.",
                "Selected FG uses an independent method and will not be recalculated.",
            ],
            BrewMeasurementRoleRules.BuildRevisionConsequences(
                revId,
                ["OG"],
                null,
                dependency: indepFg
            )
        );

        // 3. OG without FG binding
        Assert.Equal(
            [
                "PreviousCorrectionsStayOnPreviousRevision",
                "SelectedRolesRetained",
                "ActualResultCreated",
                "RoleOgAffectsAbv",
            ],
            BrewMeasurementRoleRules.BuildRevisionConsequenceCodes(null, ["OG"])
        );
        Assert.Equal(
            [
                revHeader,
                "Selected role assignments (OG) will remain on this measurement.",
                calcCreatedMsg,
                "Revising OG affects ABV calculations.",
            ],
            BrewMeasurementRoleRules.BuildRevisionConsequences(revId, ["OG"], null)
        );

        // 4. FG enters dependence with selected OG
        Assert.Equal(
            [
                "PreviousCorrectionsStayOnPreviousRevision",
                "SelectedRolesRetained",
                "CurrentCalculationReplaced",
                "RoleFgAffectsAbv",
                "FgCorrectionAttemptsSelectedOg",
            ],
            BrewMeasurementRoleRules.BuildRevisionConsequenceCodes(
                calcId,
                ["FG"],
                isCurrentDependentFg: false,
                isProposedDependentFg: true,
                dependency: selectedOg
            )
        );
        Assert.Equal(
            [
                revHeader,
                "Selected role assignments (FG) will remain on this measurement.",
                calcReplacedMsg,
                "Revising FG affects ABV and actual fermentation results.",
                "Revised refractometer FG correction will attempt calculation using the selected OG (or be recorded as Unavailable if the FG inputs or selected OG correction are unavailable).",
            ],
            BrewMeasurementRoleRules.BuildRevisionConsequences(
                revId,
                ["FG"],
                calcId,
                isCurrentDependentFg: false,
                isProposedDependentFg: true,
                dependency: selectedOg
            )
        );

        // 5. FG dependent with missing OG
        Assert.Equal(
            [
                "PreviousCorrectionsStayOnPreviousRevision",
                "SelectedRolesRetained",
                "ActualResultCreated",
                "RoleFgAffectsAbv",
                "FgCorrectionUnavailableWithoutOg",
            ],
            BrewMeasurementRoleRules.BuildRevisionConsequenceCodes(
                null,
                ["FG"],
                isCurrentDependentFg: true,
                isProposedDependentFg: true,
                dependency: BrewMeasurementDependencyBinding.Missing("OG")
            )
        );
        Assert.Equal(
            [
                revHeader,
                "Selected role assignments (FG) will remain on this measurement.",
                calcCreatedMsg,
                "Revising FG affects ABV and actual fermentation results.",
                "No OG is currently selected; revised refractometer FG correction will be recorded as Unavailable (selecting OG alone does not guarantee a calculated result if FG or OG inputs are unavailable).",
            ],
            BrewMeasurementRoleRules.BuildRevisionConsequences(
                revId,
                ["FG"],
                null,
                isCurrentDependentFg: true,
                isProposedDependentFg: true,
                dependency: BrewMeasurementDependencyBinding.Missing("OG")
            )
        );

        // 6. FG leaves dependence
        Assert.Equal(
            [
                "PreviousCorrectionsStayOnPreviousRevision",
                "SelectedRolesRetained",
                "CurrentCalculationReplaced",
                "RoleFgAffectsAbv",
                "FgLeavesOgDependency",
            ],
            BrewMeasurementRoleRules.BuildRevisionConsequenceCodes(
                calcId,
                ["FG"],
                isCurrentDependentFg: true,
                isProposedDependentFg: false
            )
        );
        Assert.Equal(
            [
                revHeader,
                "Selected role assignments (FG) will remain on this measurement.",
                calcReplacedMsg,
                "Revising FG affects ABV and actual fermentation results.",
                "Revised FG no longer depends on selected OG and will be corrected independently.",
            ],
            BrewMeasurementRoleRules.BuildRevisionConsequences(
                revId,
                ["FG"],
                calcId,
                isCurrentDependentFg: true,
                isProposedDependentFg: false
            )
        );

        // 7. FG remains independent
        Assert.Equal(
            [
                "PreviousCorrectionsStayOnPreviousRevision",
                "SelectedRolesRetained",
                "ActualResultCreated",
                "RoleFgAffectsAbv",
                "FgIndependentCorrection",
            ],
            BrewMeasurementRoleRules.BuildRevisionConsequenceCodes(
                null,
                ["FG"],
                isCurrentDependentFg: false,
                isProposedDependentFg: false
            )
        );
        Assert.Equal(
            [
                revHeader,
                "Selected role assignments (FG) will remain on this measurement.",
                calcCreatedMsg,
                "Revising FG affects ABV and actual fermentation results.",
                "Revised FG correction will be calculated independently without OG.",
            ],
            BrewMeasurementRoleRules.BuildRevisionConsequences(
                revId,
                ["FG"],
                null,
                isCurrentDependentFg: false,
                isProposedDependentFg: false
            )
        );

        // 8. Multi-role (PreBoilGravity, PostBoilVolume, PreBoilVolume, IntoFermenterVolume, PackagedVolume)
        string[] multiRoles =
        [
            "PreBoilGravity",
            "PostBoilVolume",
            "PreBoilVolume",
            "IntoFermenterVolume",
            "PackagedVolume",
        ];
        Assert.Equal(
            [
                "PreviousCorrectionsStayOnPreviousRevision",
                "SelectedRolesRetained",
                "CurrentCalculationReplaced",
                "RolePreBoilGravityAffectsIbu",
                "RoleVolumeCheckpointAffected:PostBoilVolume",
                "RolePostBoilVolumeAffectsIbu",
                "RoleVolumeCheckpointAffected:PreBoilVolume",
                "RoleVolumeCheckpointAffected:IntoFermenterVolume",
                "RoleVolumeCheckpointAffected:PackagedVolume",
            ],
            BrewMeasurementRoleRules.BuildRevisionConsequenceCodes(calcId, multiRoles)
        );
        Assert.Equal(
            [
                revHeader,
                "Selected role assignments (PreBoilGravity, PostBoilVolume, PreBoilVolume, IntoFermenterVolume, PackagedVolume) will remain on this measurement.",
                calcReplacedMsg,
                "Revising PreBoilGravity affects Tinseth IBU calculations.",
                "Revising PostBoilVolume affects the PostBoilVolume checkpoint and dependent actual calculations.",
                "Revising PostBoilVolume affects Tinseth IBU calculations.",
                "Revising PreBoilVolume affects the PreBoilVolume checkpoint and dependent actual calculations.",
                "Revising IntoFermenterVolume affects the IntoFermenterVolume checkpoint and dependent actual calculations.",
                "Revising PackagedVolume affects the PackagedVolume checkpoint and dependent actual calculations.",
            ],
            BrewMeasurementRoleRules.BuildRevisionConsequences(revId, multiRoles, calcId)
        );
    }

    [Fact]
    public void Selection_change_consequences_and_codes_match_explicit_ordered_expectations_across_all_roles_and_actions()
    {
        var calcReplacedMsg =
            $"Current session calculation {calcId:D} will be replaced with a new ActualResult calculation while preserving historical calculations.";
        const string calcCreatedMsg = "A new ActualResult session calculation will be created.";

        // 1. OG Set with dependent FG and existing calc
        Assert.Equal(
            [
                "SelectionReplaced:OG",
                "HistoricalCorrectionsPreserved",
                "CurrentCalculationReplaced",
                "RoleOgAffectsAbv",
                "DependentFgCorrectionRecalculated",
            ],
            BrewMeasurementRoleRules.BuildSelectionChangeConsequenceCodes(
                "OG",
                "Set",
                calcId,
                hasSelectedDependentFg: true
            )
        );
        Assert.Equal(
            [
                "Role OG will be reassigned to the new measurement while preserving all historical revisions and corrections.",
                calcReplacedMsg,
                "Changing OG affects ABV calculations.",
                "Selected dependent refractometer FG correction will attempt recalculation using the newly selected OG (or be recorded as Unavailable if the FG inputs or newly selected OG correction are unavailable).",
            ],
            BrewMeasurementRoleRules.BuildSelectionChangeConsequences(
                "OG",
                "Set",
                calcId,
                hasSelectedDependentFg: true
            )
        );

        // 2. OG Clear with dependent FG and no calc
        Assert.Equal(
            [
                "SelectionCleared:OG",
                "HistoricalCorrectionsPreserved",
                "ActualResultCreated",
                "RoleOgAffectsAbv",
                "DependentFgBecomesUnavailableOnOgClear",
            ],
            BrewMeasurementRoleRules.BuildSelectionChangeConsequenceCodes(
                "OG",
                "Clear",
                null,
                hasSelectedDependentFg: true
            )
        );
        Assert.Equal(
            [
                "Role OG will be cleared from the current measurement while preserving all historical revisions and corrections.",
                calcCreatedMsg,
                "Changing OG affects ABV calculations.",
                "Selected dependent refractometer FG correction will be recalculated as Unavailable because OG is being cleared.",
            ],
            BrewMeasurementRoleRules.BuildSelectionChangeConsequences(
                "OG",
                "Clear",
                null,
                hasSelectedDependentFg: true
            )
        );

        // 3. OG Set with independent FG
        Assert.Equal(
            [
                "SelectionReplaced:OG",
                "HistoricalCorrectionsPreserved",
                "ActualResultCreated",
                "RoleOgAffectsAbv",
                "SelectedFgIndependentNotRecalculated",
            ],
            BrewMeasurementRoleRules.BuildSelectionChangeConsequenceCodes(
                "OG",
                "Set",
                null,
                hasSelectedIndependentFg: true
            )
        );
        Assert.Equal(
            [
                "Role OG will be reassigned to the new measurement while preserving all historical revisions and corrections.",
                calcCreatedMsg,
                "Changing OG affects ABV calculations.",
                "Selected FG uses an independent method and will not be recalculated.",
            ],
            BrewMeasurementRoleRules.BuildSelectionChangeConsequences(
                "OG",
                "Set",
                null,
                hasSelectedIndependentFg: true
            )
        );

        // 4. FG Set dependent with OG, dependent without OG, independent, and FG Clear
        Assert.Equal(
            [
                "SelectionReplaced:FG",
                "HistoricalCorrectionsPreserved",
                "CurrentCalculationReplaced",
                "RoleFgAffectsAbv",
                "FgCorrectionAttemptsSelectedOg",
            ],
            BrewMeasurementRoleRules.BuildSelectionChangeConsequenceCodes(
                "FG",
                "Set",
                calcId,
                isTargetDependentFg: true,
                hasSelectedOg: true
            )
        );
        Assert.Equal(
            [
                "Role FG will be reassigned to the new measurement while preserving all historical revisions and corrections.",
                calcReplacedMsg,
                "Changing FG affects ABV and actual fermentation results.",
                "Newly selected refractometer FG correction will attempt calculation using the selected OG (or be recorded as Unavailable if the FG inputs or selected OG correction are unavailable).",
            ],
            BrewMeasurementRoleRules.BuildSelectionChangeConsequences(
                "FG",
                "Set",
                calcId,
                isTargetDependentFg: true,
                hasSelectedOg: true
            )
        );

        Assert.Equal(
            [
                "SelectionReplaced:FG",
                "HistoricalCorrectionsPreserved",
                "ActualResultCreated",
                "RoleFgAffectsAbv",
                "FgCorrectionUnavailableWithoutOg",
            ],
            BrewMeasurementRoleRules.BuildSelectionChangeConsequenceCodes(
                "FG",
                "Set",
                null,
                isTargetDependentFg: true,
                hasSelectedOg: false
            )
        );
        Assert.Equal(
            [
                "Role FG will be reassigned to the new measurement while preserving all historical revisions and corrections.",
                calcCreatedMsg,
                "Changing FG affects ABV and actual fermentation results.",
                "No OG is currently selected; newly selected refractometer FG correction will be recorded as Unavailable (selecting OG alone does not guarantee a calculated result if FG or OG inputs are unavailable).",
            ],
            BrewMeasurementRoleRules.BuildSelectionChangeConsequences(
                "FG",
                "Set",
                null,
                isTargetDependentFg: true,
                hasSelectedOg: false
            )
        );

        Assert.Equal(
            [
                "SelectionReplaced:FG",
                "HistoricalCorrectionsPreserved",
                "ActualResultCreated",
                "RoleFgAffectsAbv",
                "FgIndependentCorrection",
            ],
            BrewMeasurementRoleRules.BuildSelectionChangeConsequenceCodes(
                "FG",
                "Set",
                null,
                isTargetDependentFg: false
            )
        );
        Assert.Equal(
            [
                "Role FG will be reassigned to the new measurement while preserving all historical revisions and corrections.",
                calcCreatedMsg,
                "Changing FG affects ABV and actual fermentation results.",
                "Newly selected FG correction will be calculated independently without OG.",
            ],
            BrewMeasurementRoleRules.BuildSelectionChangeConsequences(
                "FG",
                "Set",
                null,
                isTargetDependentFg: false
            )
        );

        Assert.Equal(
            [
                "SelectionCleared:FG",
                "HistoricalCorrectionsPreserved",
                "CurrentCalculationReplaced",
                "RoleFgAffectsAbv",
            ],
            BrewMeasurementRoleRules.BuildSelectionChangeConsequenceCodes("FG", "Clear", calcId)
        );
        Assert.Equal(
            [
                "Role FG will be cleared from the current measurement while preserving all historical revisions and corrections.",
                calcReplacedMsg,
                "Changing FG affects ABV and actual fermentation results.",
            ],
            BrewMeasurementRoleRules.BuildSelectionChangeConsequences("FG", "Clear", calcId)
        );

        // 5. PreBoilGravity Set vs Clear
        Assert.Equal(
            [
                "SelectionReplaced:PreBoilGravity",
                "HistoricalCorrectionsPreserved",
                "ActualResultCreated",
                "RolePreBoilGravityAffectsIbu",
            ],
            BrewMeasurementRoleRules.BuildSelectionChangeConsequenceCodes(
                "PreBoilGravity",
                "Set",
                null
            )
        );
        Assert.Equal(
            [
                "Role PreBoilGravity will be reassigned to the new measurement while preserving all historical revisions and corrections.",
                calcCreatedMsg,
                "Changing PreBoilGravity affects Tinseth IBU calculations.",
            ],
            BrewMeasurementRoleRules.BuildSelectionChangeConsequences("PreBoilGravity", "Set", null)
        );

        Assert.Equal(
            [
                "SelectionCleared:PreBoilGravity",
                "HistoricalCorrectionsPreserved",
                "CurrentCalculationReplaced",
                "RolePreBoilGravityAffectsIbu",
                "IbuUnavailableWithoutPreBoilGravity",
            ],
            BrewMeasurementRoleRules.BuildSelectionChangeConsequenceCodes(
                "PreBoilGravity",
                "Clear",
                calcId
            )
        );
        Assert.Equal(
            [
                "Role PreBoilGravity will be cleared from the current measurement while preserving all historical revisions and corrections.",
                calcReplacedMsg,
                "Changing PreBoilGravity affects Tinseth IBU calculations.",
                "Tinseth IBU becomes unavailable without a selected PreBoilGravity.",
            ],
            BrewMeasurementRoleRules.BuildSelectionChangeConsequences(
                "PreBoilGravity",
                "Clear",
                calcId
            )
        );

        // 6. PostBoilVolume Set vs Clear
        Assert.Equal(
            [
                "SelectionReplaced:PostBoilVolume",
                "HistoricalCorrectionsPreserved",
                "ActualResultCreated",
                "RoleVolumeCheckpointAffected:PostBoilVolume",
                "RolePostBoilVolumeAffectsIbu",
            ],
            BrewMeasurementRoleRules.BuildSelectionChangeConsequenceCodes(
                "PostBoilVolume",
                "Set",
                null
            )
        );
        Assert.Equal(
            [
                "Role PostBoilVolume will be reassigned to the new measurement while preserving all historical revisions and corrections.",
                calcCreatedMsg,
                "Changing PostBoilVolume affects the PostBoilVolume checkpoint and dependent actual calculations.",
                "Changing PostBoilVolume affects Tinseth IBU calculations.",
            ],
            BrewMeasurementRoleRules.BuildSelectionChangeConsequences("PostBoilVolume", "Set", null)
        );

        Assert.Equal(
            [
                "SelectionCleared:PostBoilVolume",
                "HistoricalCorrectionsPreserved",
                "CurrentCalculationReplaced",
                "RoleVolumeCheckpointAffected:PostBoilVolume",
                "RolePostBoilVolumeAffectsIbu",
                "IbuUnavailableWithoutPostBoilVolume",
            ],
            BrewMeasurementRoleRules.BuildSelectionChangeConsequenceCodes(
                "PostBoilVolume",
                "Clear",
                calcId
            )
        );
        Assert.Equal(
            [
                "Role PostBoilVolume will be cleared from the current measurement while preserving all historical revisions and corrections.",
                calcReplacedMsg,
                "Changing PostBoilVolume affects the PostBoilVolume checkpoint and dependent actual calculations.",
                "Changing PostBoilVolume affects Tinseth IBU calculations.",
                "Tinseth IBU becomes unavailable without a positive PostBoilVolume.",
            ],
            BrewMeasurementRoleRules.BuildSelectionChangeConsequences(
                "PostBoilVolume",
                "Clear",
                calcId
            )
        );

        // 7. Other supported volume roles (Set and Clear)
        foreach (var volRole in new[] { "PreBoilVolume", "IntoFermenterVolume", "PackagedVolume" })
        {
            Assert.Equal(
                [
                    $"SelectionReplaced:{volRole}",
                    "HistoricalCorrectionsPreserved",
                    "ActualResultCreated",
                    $"RoleVolumeCheckpointAffected:{volRole}",
                ],
                BrewMeasurementRoleRules.BuildSelectionChangeConsequenceCodes(volRole, "Set", null)
            );
            Assert.Equal(
                [
                    $"Role {volRole} will be reassigned to the new measurement while preserving all historical revisions and corrections.",
                    calcCreatedMsg,
                    $"Changing {volRole} affects the {volRole} checkpoint and dependent actual calculations.",
                ],
                BrewMeasurementRoleRules.BuildSelectionChangeConsequences(volRole, "Set", null)
            );

            Assert.Equal(
                [
                    $"SelectionCleared:{volRole}",
                    "HistoricalCorrectionsPreserved",
                    "CurrentCalculationReplaced",
                    $"RoleVolumeCheckpointAffected:{volRole}",
                ],
                BrewMeasurementRoleRules.BuildSelectionChangeConsequenceCodes(
                    volRole,
                    "Clear",
                    calcId
                )
            );
            Assert.Equal(
                [
                    $"Role {volRole} will be cleared from the current measurement while preserving all historical revisions and corrections.",
                    calcReplacedMsg,
                    $"Changing {volRole} affects the {volRole} checkpoint and dependent actual calculations.",
                ],
                BrewMeasurementRoleRules.BuildSelectionChangeConsequences(volRole, "Clear", calcId)
            );
        }
    }
}
