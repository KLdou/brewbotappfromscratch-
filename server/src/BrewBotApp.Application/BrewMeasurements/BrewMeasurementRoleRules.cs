using BrewBotApp.Application.BrewMeasurements.Models.Commands;

namespace BrewBotApp.Application.BrewMeasurements;

public static class BrewMeasurementRoleRules
{
    public static bool IsCompatible(
        string role,
        string kind,
        string stage,
        string fermentationContext
    )
    {
        if (
            string.IsNullOrWhiteSpace(role)
            || string.IsNullOrWhiteSpace(kind)
            || string.IsNullOrWhiteSpace(stage)
            || string.IsNullOrWhiteSpace(fermentationContext)
        )
        {
            return false;
        }

        return role switch
        {
            "OG" => string.Equals(kind, "Density", StringComparison.Ordinal)
                && (
                    string.Equals(stage, "PostBoil", StringComparison.Ordinal)
                    || string.Equals(stage, "IntoFermenter", StringComparison.Ordinal)
                )
                && string.Equals(fermentationContext, "BeforeAlcohol", StringComparison.Ordinal),

            "FG" => string.Equals(kind, "Density", StringComparison.Ordinal)
                && (
                    string.Equals(stage, "Fermentation", StringComparison.Ordinal)
                    || string.Equals(stage, "Packaging", StringComparison.Ordinal)
                )
                && (
                    string.Equals(fermentationContext, "AlcoholPresent", StringComparison.Ordinal)
                    || string.Equals(fermentationContext, "BeforeAlcohol", StringComparison.Ordinal)
                ),

            "PreBoilGravity" => string.Equals(kind, "Density", StringComparison.Ordinal)
                && string.Equals(stage, "PreBoil", StringComparison.Ordinal)
                && string.Equals(fermentationContext, "BeforeAlcohol", StringComparison.Ordinal),

            "PreBoilVolume" => string.Equals(kind, "Volume", StringComparison.Ordinal)
                && string.Equals(stage, "PreBoil", StringComparison.Ordinal),

            "PostBoilVolume" => string.Equals(kind, "Volume", StringComparison.Ordinal)
                && string.Equals(stage, "PostBoil", StringComparison.Ordinal),

            "IntoFermenterVolume" => string.Equals(kind, "Volume", StringComparison.Ordinal)
                && string.Equals(stage, "IntoFermenter", StringComparison.Ordinal),

            "PackagedVolume" => string.Equals(kind, "Volume", StringComparison.Ordinal)
                && string.Equals(stage, "Packaging", StringComparison.Ordinal),

            _ => false,
        };
    }

    public static IReadOnlyList<string> BuildRevisionConsequences(
        Guid currentRevisionId,
        IReadOnlyList<string> sortedRoles,
        Guid? currentCalculationId,
        bool isCurrentDependentFg = false,
        bool isProposedDependentFg = false,
        BrewMeasurementDependencyBinding? dependency = null
    )
    {
        var decisions = CollectRevisionDecisions(
            currentCalculationId,
            sortedRoles,
            isCurrentDependentFg,
            isProposedDependentFg,
            dependency
        );

        var consequences = new List<string>(decisions.Count);
        foreach (var decision in decisions)
        {
            consequences.Add(
                FormatRevisionDescription(
                    decision,
                    currentRevisionId,
                    sortedRoles,
                    currentCalculationId
                )
            );
        }

        return consequences;
    }

    public static IReadOnlyList<string> BuildRevisionConsequenceCodes(
        Guid? currentCalculationId,
        IReadOnlyList<string> sortedRoles,
        bool isCurrentDependentFg = false,
        bool isProposedDependentFg = false,
        BrewMeasurementDependencyBinding? dependency = null
    )
    {
        var decisions = CollectRevisionDecisions(
            currentCalculationId,
            sortedRoles,
            isCurrentDependentFg,
            isProposedDependentFg,
            dependency
        );

        var codes = new List<string>(decisions.Count);
        foreach (var decision in decisions)
        {
            codes.Add(FormatRevisionCode(decision));
        }

        return codes;
    }

    public static IReadOnlyList<string> BuildSelectionChangeConsequences(
        string role,
        string action,
        Guid? currentCalculationId,
        bool isTargetDependentFg = false,
        bool hasSelectedDependentFg = false,
        bool hasSelectedIndependentFg = false,
        bool hasSelectedOg = false
    )
    {
        var decisions = CollectSelectionChangeDecisions(
            role,
            action,
            currentCalculationId,
            isTargetDependentFg,
            hasSelectedDependentFg,
            hasSelectedIndependentFg,
            hasSelectedOg
        );

        var consequences = new List<string>(decisions.Count);
        foreach (var decision in decisions)
        {
            consequences.Add(FormatSelectionChangeDescription(decision, currentCalculationId));
        }

        return consequences;
    }

    public static IReadOnlyList<string> BuildSelectionChangeConsequenceCodes(
        string role,
        string action,
        Guid? currentCalculationId,
        bool isTargetDependentFg = false,
        bool hasSelectedDependentFg = false,
        bool hasSelectedIndependentFg = false,
        bool hasSelectedOg = false
    )
    {
        var decisions = CollectSelectionChangeDecisions(
            role,
            action,
            currentCalculationId,
            isTargetDependentFg,
            hasSelectedDependentFg,
            hasSelectedIndependentFg,
            hasSelectedOg
        );

        var codes = new List<string>(decisions.Count + 1);
        foreach (var decision in decisions)
        {
            AppendSelectionChangeCodes(codes, decision);
        }

        return codes;
    }

    private enum RevisionDecisionKind
    {
        PreviousCorrectionsStayOnPreviousRevision,
        SelectedRolesRetained,
        CurrentCalculationReplaced,
        ActualResultCreated,
        RoleOgAffectsAbv,
        DependentFgCorrectionRecalculated,
        SelectedFgIndependentNotRecalculated,
        RoleFgAffectsAbv,
        FgCorrectionAttemptsSelectedOg,
        FgCorrectionUnavailableWithoutOg,
        FgLeavesOgDependency,
        FgIndependentCorrection,
        RolePreBoilGravityAffectsIbu,
        RoleVolumeCheckpointAffected,
        RolePostBoilVolumeAffectsIbu,
    }

    private readonly record struct RevisionDecision(RevisionDecisionKind Kind, string? Role = null);

    private enum SelectionChangeDecisionKind
    {
        SelectionCleared,
        SelectionReplaced,
        CurrentCalculationReplaced,
        ActualResultCreated,
        RoleOgAffectsAbv,
        DependentFgBecomesUnavailableOnOgClear,
        DependentFgCorrectionRecalculated,
        SelectedFgIndependentNotRecalculated,
        RoleFgAffectsAbv,
        FgCorrectionAttemptsSelectedOg,
        FgCorrectionUnavailableWithoutOg,
        FgIndependentCorrection,
        RolePreBoilGravityAffectsIbu,
        IbuUnavailableWithoutPreBoilGravity,
        RoleVolumeCheckpointAffected,
        RolePostBoilVolumeAffectsIbu,
        IbuUnavailableWithoutPostBoilVolume,
    }

    private readonly record struct SelectionChangeDecision(
        SelectionChangeDecisionKind Kind,
        string? Role = null
    );

    private static List<RevisionDecision> CollectRevisionDecisions(
        Guid? currentCalculationId,
        IReadOnlyList<string> sortedRoles,
        bool isCurrentDependentFg,
        bool isProposedDependentFg,
        BrewMeasurementDependencyBinding? dependency
    )
    {
        ArgumentNullException.ThrowIfNull(sortedRoles);

        var dep = dependency ?? BrewMeasurementDependencyBinding.None();
        var decisions = new List<RevisionDecision>
        {
            new(RevisionDecisionKind.PreviousCorrectionsStayOnPreviousRevision),
            new(RevisionDecisionKind.SelectedRolesRetained),
            new(
                currentCalculationId.HasValue
                    ? RevisionDecisionKind.CurrentCalculationReplaced
                    : RevisionDecisionKind.ActualResultCreated
            ),
        };

        foreach (var role in sortedRoles)
        {
            switch (role)
            {
                case "OG":
                    decisions.Add(new(RevisionDecisionKind.RoleOgAffectsAbv));
                    if (
                        string.Equals(
                            dep.DependencyKind,
                            BrewMeasurementDependencyBinding.KindSelected,
                            StringComparison.Ordinal
                        ) && string.Equals(dep.Role, "FG", StringComparison.Ordinal)
                    )
                    {
                        decisions.Add(
                            new(
                                IsDependentFgBinding(dep)
                                    ? RevisionDecisionKind.DependentFgCorrectionRecalculated
                                    : RevisionDecisionKind.SelectedFgIndependentNotRecalculated
                            )
                        );
                    }

                    break;
                case "FG":
                    decisions.Add(new(RevisionDecisionKind.RoleFgAffectsAbv));
                    if (isProposedDependentFg)
                    {
                        decisions.Add(
                            new(
                                string.Equals(
                                    dep.DependencyKind,
                                    BrewMeasurementDependencyBinding.KindSelected,
                                    StringComparison.Ordinal
                                ) && string.Equals(dep.Role, "OG", StringComparison.Ordinal)
                                    ? RevisionDecisionKind.FgCorrectionAttemptsSelectedOg
                                    : RevisionDecisionKind.FgCorrectionUnavailableWithoutOg
                            )
                        );
                    }
                    else if (isCurrentDependentFg)
                    {
                        decisions.Add(new(RevisionDecisionKind.FgLeavesOgDependency));
                    }
                    else
                    {
                        decisions.Add(new(RevisionDecisionKind.FgIndependentCorrection));
                    }

                    break;
                case "PreBoilGravity":
                    decisions.Add(new(RevisionDecisionKind.RolePreBoilGravityAffectsIbu));
                    break;
                case "PostBoilVolume":
                    decisions.Add(
                        new(RevisionDecisionKind.RoleVolumeCheckpointAffected, "PostBoilVolume")
                    );
                    decisions.Add(new(RevisionDecisionKind.RolePostBoilVolumeAffectsIbu));
                    break;
                case "PreBoilVolume":
                case "IntoFermenterVolume":
                case "PackagedVolume":
                    decisions.Add(new(RevisionDecisionKind.RoleVolumeCheckpointAffected, role));
                    break;
            }
        }

        return decisions;
    }

    private static string FormatRevisionCode(RevisionDecision decision) =>
        decision.Kind switch
        {
            RevisionDecisionKind.PreviousCorrectionsStayOnPreviousRevision =>
                "PreviousCorrectionsStayOnPreviousRevision",
            RevisionDecisionKind.SelectedRolesRetained => "SelectedRolesRetained",
            RevisionDecisionKind.CurrentCalculationReplaced => "CurrentCalculationReplaced",
            RevisionDecisionKind.ActualResultCreated => "ActualResultCreated",
            RevisionDecisionKind.RoleOgAffectsAbv => "RoleOgAffectsAbv",
            RevisionDecisionKind.DependentFgCorrectionRecalculated =>
                "DependentFgCorrectionRecalculated",
            RevisionDecisionKind.SelectedFgIndependentNotRecalculated =>
                "SelectedFgIndependentNotRecalculated",
            RevisionDecisionKind.RoleFgAffectsAbv => "RoleFgAffectsAbv",
            RevisionDecisionKind.FgCorrectionAttemptsSelectedOg => "FgCorrectionAttemptsSelectedOg",
            RevisionDecisionKind.FgCorrectionUnavailableWithoutOg =>
                "FgCorrectionUnavailableWithoutOg",
            RevisionDecisionKind.FgLeavesOgDependency => "FgLeavesOgDependency",
            RevisionDecisionKind.FgIndependentCorrection => "FgIndependentCorrection",
            RevisionDecisionKind.RolePreBoilGravityAffectsIbu => "RolePreBoilGravityAffectsIbu",
            RevisionDecisionKind.RoleVolumeCheckpointAffected =>
                $"RoleVolumeCheckpointAffected:{decision.Role}",
            RevisionDecisionKind.RolePostBoilVolumeAffectsIbu => "RolePostBoilVolumeAffectsIbu",
            _ => throw new ArgumentOutOfRangeException(nameof(decision)),
        };

    private static string FormatRevisionDescription(
        RevisionDecision decision,
        Guid currentRevisionId,
        IReadOnlyList<string> sortedRoles,
        Guid? currentCalculationId
    ) =>
        decision.Kind switch
        {
            RevisionDecisionKind.PreviousCorrectionsStayOnPreviousRevision =>
                $"Previous instrument corrections remain attached to revision {currentRevisionId:D} and are not copied to the new revision.",
            RevisionDecisionKind.SelectedRolesRetained =>
                $"Selected role assignments ({string.Join(", ", sortedRoles)}) will remain on this measurement.",
            RevisionDecisionKind.CurrentCalculationReplaced =>
                $"Current session calculation {currentCalculationId!.Value:D} will be replaced with a new ActualResult calculation while preserving historical calculations.",
            RevisionDecisionKind.ActualResultCreated =>
                "A new ActualResult session calculation will be created.",
            RevisionDecisionKind.RoleOgAffectsAbv => "Revising OG affects ABV calculations.",
            RevisionDecisionKind.DependentFgCorrectionRecalculated =>
                "Selected dependent refractometer FG correction will attempt recalculation using the revised OG (or be recorded as Unavailable if the FG inputs or revised OG correction are unavailable).",
            RevisionDecisionKind.SelectedFgIndependentNotRecalculated =>
                "Selected FG uses an independent method and will not be recalculated.",
            RevisionDecisionKind.RoleFgAffectsAbv =>
                "Revising FG affects ABV and actual fermentation results.",
            RevisionDecisionKind.FgCorrectionAttemptsSelectedOg =>
                "Revised refractometer FG correction will attempt calculation using the selected OG (or be recorded as Unavailable if the FG inputs or selected OG correction are unavailable).",
            RevisionDecisionKind.FgCorrectionUnavailableWithoutOg =>
                "No OG is currently selected; revised refractometer FG correction will be recorded as Unavailable (selecting OG alone does not guarantee a calculated result if FG or OG inputs are unavailable).",
            RevisionDecisionKind.FgLeavesOgDependency =>
                "Revised FG no longer depends on selected OG and will be corrected independently.",
            RevisionDecisionKind.FgIndependentCorrection =>
                "Revised FG correction will be calculated independently without OG.",
            RevisionDecisionKind.RolePreBoilGravityAffectsIbu =>
                "Revising PreBoilGravity affects Tinseth IBU calculations.",
            RevisionDecisionKind.RoleVolumeCheckpointAffected =>
                $"Revising {decision.Role} affects the {decision.Role} checkpoint and dependent actual calculations.",
            RevisionDecisionKind.RolePostBoilVolumeAffectsIbu =>
                "Revising PostBoilVolume affects Tinseth IBU calculations.",
            _ => throw new ArgumentOutOfRangeException(nameof(decision)),
        };

    private static List<SelectionChangeDecision> CollectSelectionChangeDecisions(
        string role,
        string action,
        Guid? currentCalculationId,
        bool isTargetDependentFg,
        bool hasSelectedDependentFg,
        bool hasSelectedIndependentFg,
        bool hasSelectedOg
    )
    {
        var isClear = string.Equals(action, "Clear", StringComparison.Ordinal);
        var decisions = new List<SelectionChangeDecision>
        {
            new(
                isClear
                    ? SelectionChangeDecisionKind.SelectionCleared
                    : SelectionChangeDecisionKind.SelectionReplaced,
                role
            ),
            new(
                currentCalculationId.HasValue
                    ? SelectionChangeDecisionKind.CurrentCalculationReplaced
                    : SelectionChangeDecisionKind.ActualResultCreated
            ),
        };

        switch (role)
        {
            case "OG":
                decisions.Add(new(SelectionChangeDecisionKind.RoleOgAffectsAbv));
                if (hasSelectedDependentFg)
                {
                    decisions.Add(
                        new(
                            isClear
                                ? SelectionChangeDecisionKind.DependentFgBecomesUnavailableOnOgClear
                                : SelectionChangeDecisionKind.DependentFgCorrectionRecalculated
                        )
                    );
                }
                else if (hasSelectedIndependentFg)
                {
                    decisions.Add(
                        new(SelectionChangeDecisionKind.SelectedFgIndependentNotRecalculated)
                    );
                }

                break;
            case "FG":
                decisions.Add(new(SelectionChangeDecisionKind.RoleFgAffectsAbv));
                if (!isClear)
                {
                    if (isTargetDependentFg)
                    {
                        decisions.Add(
                            new(
                                hasSelectedOg
                                    ? SelectionChangeDecisionKind.FgCorrectionAttemptsSelectedOg
                                    : SelectionChangeDecisionKind.FgCorrectionUnavailableWithoutOg
                            )
                        );
                    }
                    else
                    {
                        decisions.Add(new(SelectionChangeDecisionKind.FgIndependentCorrection));
                    }
                }

                break;
            case "PreBoilGravity":
                decisions.Add(new(SelectionChangeDecisionKind.RolePreBoilGravityAffectsIbu));
                if (isClear)
                {
                    decisions.Add(
                        new(SelectionChangeDecisionKind.IbuUnavailableWithoutPreBoilGravity)
                    );
                }

                break;
            case "PostBoilVolume":
                decisions.Add(
                    new(SelectionChangeDecisionKind.RoleVolumeCheckpointAffected, "PostBoilVolume")
                );
                decisions.Add(new(SelectionChangeDecisionKind.RolePostBoilVolumeAffectsIbu));
                if (isClear)
                {
                    decisions.Add(
                        new(SelectionChangeDecisionKind.IbuUnavailableWithoutPostBoilVolume)
                    );
                }

                break;
            case "PreBoilVolume":
            case "IntoFermenterVolume":
            case "PackagedVolume":
                decisions.Add(new(SelectionChangeDecisionKind.RoleVolumeCheckpointAffected, role));
                break;
        }

        return decisions;
    }

    private static void AppendSelectionChangeCodes(
        List<string> codes,
        SelectionChangeDecision decision
    )
    {
        switch (decision.Kind)
        {
            case SelectionChangeDecisionKind.SelectionCleared:
                codes.Add($"SelectionCleared:{decision.Role}");
                codes.Add("HistoricalCorrectionsPreserved");
                break;
            case SelectionChangeDecisionKind.SelectionReplaced:
                codes.Add($"SelectionReplaced:{decision.Role}");
                codes.Add("HistoricalCorrectionsPreserved");
                break;
            case SelectionChangeDecisionKind.CurrentCalculationReplaced:
                codes.Add("CurrentCalculationReplaced");
                break;
            case SelectionChangeDecisionKind.ActualResultCreated:
                codes.Add("ActualResultCreated");
                break;
            case SelectionChangeDecisionKind.RoleOgAffectsAbv:
                codes.Add("RoleOgAffectsAbv");
                break;
            case SelectionChangeDecisionKind.DependentFgBecomesUnavailableOnOgClear:
                codes.Add("DependentFgBecomesUnavailableOnOgClear");
                break;
            case SelectionChangeDecisionKind.DependentFgCorrectionRecalculated:
                codes.Add("DependentFgCorrectionRecalculated");
                break;
            case SelectionChangeDecisionKind.SelectedFgIndependentNotRecalculated:
                codes.Add("SelectedFgIndependentNotRecalculated");
                break;
            case SelectionChangeDecisionKind.RoleFgAffectsAbv:
                codes.Add("RoleFgAffectsAbv");
                break;
            case SelectionChangeDecisionKind.FgCorrectionAttemptsSelectedOg:
                codes.Add("FgCorrectionAttemptsSelectedOg");
                break;
            case SelectionChangeDecisionKind.FgCorrectionUnavailableWithoutOg:
                codes.Add("FgCorrectionUnavailableWithoutOg");
                break;
            case SelectionChangeDecisionKind.FgIndependentCorrection:
                codes.Add("FgIndependentCorrection");
                break;
            case SelectionChangeDecisionKind.RolePreBoilGravityAffectsIbu:
                codes.Add("RolePreBoilGravityAffectsIbu");
                break;
            case SelectionChangeDecisionKind.IbuUnavailableWithoutPreBoilGravity:
                codes.Add("IbuUnavailableWithoutPreBoilGravity");
                break;
            case SelectionChangeDecisionKind.RoleVolumeCheckpointAffected:
                codes.Add($"RoleVolumeCheckpointAffected:{decision.Role}");
                break;
            case SelectionChangeDecisionKind.RolePostBoilVolumeAffectsIbu:
                codes.Add("RolePostBoilVolumeAffectsIbu");
                break;
            case SelectionChangeDecisionKind.IbuUnavailableWithoutPostBoilVolume:
                codes.Add("IbuUnavailableWithoutPostBoilVolume");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(decision));
        }
    }

    private static string FormatSelectionChangeDescription(
        SelectionChangeDecision decision,
        Guid? currentCalculationId
    ) =>
        decision.Kind switch
        {
            SelectionChangeDecisionKind.SelectionCleared =>
                $"Role {decision.Role} will be cleared from the current measurement while preserving all historical revisions and corrections.",
            SelectionChangeDecisionKind.SelectionReplaced =>
                $"Role {decision.Role} will be reassigned to the new measurement while preserving all historical revisions and corrections.",
            SelectionChangeDecisionKind.CurrentCalculationReplaced =>
                $"Current session calculation {currentCalculationId!.Value:D} will be replaced with a new ActualResult calculation while preserving historical calculations.",
            SelectionChangeDecisionKind.ActualResultCreated =>
                "A new ActualResult session calculation will be created.",
            SelectionChangeDecisionKind.RoleOgAffectsAbv => "Changing OG affects ABV calculations.",
            SelectionChangeDecisionKind.DependentFgBecomesUnavailableOnOgClear =>
                "Selected dependent refractometer FG correction will be recalculated as Unavailable because OG is being cleared.",
            SelectionChangeDecisionKind.DependentFgCorrectionRecalculated =>
                "Selected dependent refractometer FG correction will attempt recalculation using the newly selected OG (or be recorded as Unavailable if the FG inputs or newly selected OG correction are unavailable).",
            SelectionChangeDecisionKind.SelectedFgIndependentNotRecalculated =>
                "Selected FG uses an independent method and will not be recalculated.",
            SelectionChangeDecisionKind.RoleFgAffectsAbv =>
                "Changing FG affects ABV and actual fermentation results.",
            SelectionChangeDecisionKind.FgCorrectionAttemptsSelectedOg =>
                "Newly selected refractometer FG correction will attempt calculation using the selected OG (or be recorded as Unavailable if the FG inputs or selected OG correction are unavailable).",
            SelectionChangeDecisionKind.FgCorrectionUnavailableWithoutOg =>
                "No OG is currently selected; newly selected refractometer FG correction will be recorded as Unavailable (selecting OG alone does not guarantee a calculated result if FG or OG inputs are unavailable).",
            SelectionChangeDecisionKind.FgIndependentCorrection =>
                "Newly selected FG correction will be calculated independently without OG.",
            SelectionChangeDecisionKind.RolePreBoilGravityAffectsIbu =>
                "Changing PreBoilGravity affects Tinseth IBU calculations.",
            SelectionChangeDecisionKind.IbuUnavailableWithoutPreBoilGravity =>
                "Tinseth IBU becomes unavailable without a selected PreBoilGravity.",
            SelectionChangeDecisionKind.RoleVolumeCheckpointAffected =>
                $"Changing {decision.Role} affects the {decision.Role} checkpoint and dependent actual calculations.",
            SelectionChangeDecisionKind.RolePostBoilVolumeAffectsIbu =>
                "Changing PostBoilVolume affects Tinseth IBU calculations.",
            SelectionChangeDecisionKind.IbuUnavailableWithoutPostBoilVolume =>
                "Tinseth IBU becomes unavailable without a positive PostBoilVolume.",
            _ => throw new ArgumentOutOfRangeException(nameof(decision)),
        };

    private static bool IsDependentFgBinding(BrewMeasurementDependencyBinding dep) =>
        string.Equals(dep.Method, "Refractometer", StringComparison.Ordinal)
        && string.Equals(dep.FermentationContext, "AlcoholPresent", StringComparison.Ordinal);
}
