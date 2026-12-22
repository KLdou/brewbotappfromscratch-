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
        ArgumentNullException.ThrowIfNull(sortedRoles);

        var dep = dependency ?? BrewMeasurementDependencyBinding.None();
        var consequences = new List<string>
        {
            $"Previous instrument corrections remain attached to revision {currentRevisionId:D} and are not copied to the new revision.",
            $"Selected role assignments ({string.Join(", ", sortedRoles)}) will remain on this measurement.",
        };

        if (currentCalculationId.HasValue)
        {
            consequences.Add(
                $"Current session calculation {currentCalculationId.Value:D} will be replaced with a new ActualResult calculation while preserving historical calculations."
            );
        }
        else
        {
            consequences.Add("A new ActualResult session calculation will be created.");
        }

        foreach (var role in sortedRoles)
        {
            switch (role)
            {
                case "OG":
                    consequences.Add("Revising OG affects ABV calculations.");
                    if (
                        string.Equals(
                            dep.DependencyKind,
                            BrewMeasurementDependencyBinding.KindSelected,
                            StringComparison.Ordinal
                        ) && string.Equals(dep.Role, "FG", StringComparison.Ordinal)
                    )
                    {
                        if (IsDependentFgBinding(dep))
                        {
                            consequences.Add(
                                "Selected dependent refractometer FG correction will attempt recalculation using the revised OG (or be recorded as Unavailable if the FG inputs or revised OG correction are unavailable)."
                            );
                        }
                        else
                        {
                            consequences.Add(
                                "Selected FG uses an independent method and will not be recalculated."
                            );
                        }
                    }

                    break;
                case "FG":
                    consequences.Add("Revising FG affects ABV and actual fermentation results.");
                    if (isProposedDependentFg)
                    {
                        if (
                            string.Equals(
                                dep.DependencyKind,
                                BrewMeasurementDependencyBinding.KindSelected,
                                StringComparison.Ordinal
                            ) && string.Equals(dep.Role, "OG", StringComparison.Ordinal)
                        )
                        {
                            consequences.Add(
                                "Revised refractometer FG correction will attempt calculation using the selected OG (or be recorded as Unavailable if the FG inputs or selected OG correction are unavailable)."
                            );
                        }
                        else
                        {
                            consequences.Add(
                                "No OG is currently selected; revised refractometer FG correction will be recorded as Unavailable (selecting OG alone does not guarantee a calculated result if FG or OG inputs are unavailable)."
                            );
                        }
                    }
                    else if (isCurrentDependentFg)
                    {
                        consequences.Add(
                            "Revised FG no longer depends on selected OG and will be corrected independently."
                        );
                    }
                    else
                    {
                        consequences.Add(
                            "Revised FG correction will be calculated independently without OG."
                        );
                    }

                    break;
                case "PreBoilGravity":
                    consequences.Add("Revising PreBoilGravity affects Tinseth IBU calculations.");
                    break;
                case "PostBoilVolume":
                    consequences.Add(
                        "Revising PostBoilVolume affects the PostBoilVolume checkpoint and dependent actual calculations."
                    );
                    consequences.Add("Revising PostBoilVolume affects Tinseth IBU calculations.");
                    break;
                case "PreBoilVolume":
                case "IntoFermenterVolume":
                case "PackagedVolume":
                    consequences.Add(
                        $"Revising {role} affects the {role} checkpoint and dependent actual calculations."
                    );
                    break;
            }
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
        ArgumentNullException.ThrowIfNull(sortedRoles);

        var dep = dependency ?? BrewMeasurementDependencyBinding.None();
        var codes = new List<string>
        {
            "PreviousCorrectionsStayOnPreviousRevision",
            "SelectedRolesRetained",
        };

        codes.Add(
            currentCalculationId.HasValue ? "CurrentCalculationReplaced" : "ActualResultCreated"
        );

        foreach (var role in sortedRoles)
        {
            switch (role)
            {
                case "OG":
                    codes.Add("RoleOgAffectsAbv");
                    if (
                        string.Equals(
                            dep.DependencyKind,
                            BrewMeasurementDependencyBinding.KindSelected,
                            StringComparison.Ordinal
                        ) && string.Equals(dep.Role, "FG", StringComparison.Ordinal)
                    )
                    {
                        codes.Add(
                            IsDependentFgBinding(dep)
                                ? "DependentFgCorrectionRecalculated"
                                : "SelectedFgIndependentNotRecalculated"
                        );
                    }

                    break;
                case "FG":
                    codes.Add("RoleFgAffectsAbv");
                    if (isProposedDependentFg)
                    {
                        codes.Add(
                            string.Equals(
                                dep.DependencyKind,
                                BrewMeasurementDependencyBinding.KindSelected,
                                StringComparison.Ordinal
                            ) && string.Equals(dep.Role, "OG", StringComparison.Ordinal)
                                ? "FgCorrectionAttemptsSelectedOg"
                                : "FgCorrectionUnavailableWithoutOg"
                        );
                    }
                    else if (isCurrentDependentFg)
                    {
                        codes.Add("FgLeavesOgDependency");
                    }
                    else
                    {
                        codes.Add("FgIndependentCorrection");
                    }

                    break;
                case "PreBoilGravity":
                    codes.Add("RolePreBoilGravityAffectsIbu");
                    break;
                case "PostBoilVolume":
                    codes.Add("RoleVolumeCheckpointAffected:PostBoilVolume");
                    codes.Add("RolePostBoilVolumeAffectsIbu");
                    break;
                case "PreBoilVolume":
                case "IntoFermenterVolume":
                case "PackagedVolume":
                    codes.Add($"RoleVolumeCheckpointAffected:{role}");
                    break;
            }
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
        var isClear = string.Equals(action, "Clear", StringComparison.Ordinal);
        var consequences = new List<string>();
        if (isClear)
        {
            consequences.Add(
                $"Role {role} will be cleared from the current measurement while preserving all historical revisions and corrections."
            );
        }
        else
        {
            consequences.Add(
                $"Role {role} will be reassigned to the new measurement while preserving all historical revisions and corrections."
            );
        }

        if (currentCalculationId.HasValue)
        {
            consequences.Add(
                $"Current session calculation {currentCalculationId.Value:D} will be replaced with a new ActualResult calculation while preserving historical calculations."
            );
        }
        else
        {
            consequences.Add("A new ActualResult session calculation will be created.");
        }

        switch (role)
        {
            case "OG":
                consequences.Add("Changing OG affects ABV calculations.");
                if (hasSelectedDependentFg)
                {
                    consequences.Add(
                        isClear
                            ? "Selected dependent refractometer FG correction will be recalculated as Unavailable because OG is being cleared."
                            : "Selected dependent refractometer FG correction will attempt recalculation using the newly selected OG (or be recorded as Unavailable if the FG inputs or newly selected OG correction are unavailable)."
                    );
                }
                else if (hasSelectedIndependentFg)
                {
                    consequences.Add(
                        "Selected FG uses an independent method and will not be recalculated."
                    );
                }

                break;
            case "FG":
                consequences.Add("Changing FG affects ABV and actual fermentation results.");
                if (!isClear)
                {
                    if (isTargetDependentFg)
                    {
                        consequences.Add(
                            hasSelectedOg
                                ? "Newly selected refractometer FG correction will attempt calculation using the selected OG (or be recorded as Unavailable if the FG inputs or selected OG correction are unavailable)."
                                : "No OG is currently selected; newly selected refractometer FG correction will be recorded as Unavailable (selecting OG alone does not guarantee a calculated result if FG or OG inputs are unavailable)."
                        );
                    }
                    else
                    {
                        consequences.Add(
                            "Newly selected FG correction will be calculated independently without OG."
                        );
                    }
                }

                break;
            case "PreBoilGravity":
                consequences.Add("Changing PreBoilGravity affects Tinseth IBU calculations.");
                if (isClear)
                {
                    consequences.Add(
                        "Tinseth IBU becomes unavailable without a selected PreBoilGravity."
                    );
                }

                break;
            case "PostBoilVolume":
                consequences.Add(
                    "Changing PostBoilVolume affects the PostBoilVolume checkpoint and dependent actual calculations."
                );
                consequences.Add("Changing PostBoilVolume affects Tinseth IBU calculations.");
                if (isClear)
                {
                    consequences.Add(
                        "Tinseth IBU becomes unavailable without a positive PostBoilVolume."
                    );
                }

                break;
            case "PreBoilVolume":
            case "IntoFermenterVolume":
            case "PackagedVolume":
                consequences.Add(
                    $"Changing {role} affects the {role} checkpoint and dependent actual calculations."
                );
                break;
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
        var isClear = string.Equals(action, "Clear", StringComparison.Ordinal);
        var codes = new List<string>
        {
            isClear ? $"SelectionCleared:{role}" : $"SelectionReplaced:{role}",
            "HistoricalCorrectionsPreserved",
        };

        codes.Add(
            currentCalculationId.HasValue ? "CurrentCalculationReplaced" : "ActualResultCreated"
        );

        switch (role)
        {
            case "OG":
                codes.Add("RoleOgAffectsAbv");
                if (hasSelectedDependentFg)
                {
                    codes.Add(
                        isClear
                            ? "DependentFgBecomesUnavailableOnOgClear"
                            : "DependentFgCorrectionRecalculated"
                    );
                }
                else if (hasSelectedIndependentFg)
                {
                    codes.Add("SelectedFgIndependentNotRecalculated");
                }

                break;
            case "FG":
                codes.Add("RoleFgAffectsAbv");
                if (!isClear)
                {
                    if (isTargetDependentFg)
                    {
                        codes.Add(
                            hasSelectedOg
                                ? "FgCorrectionAttemptsSelectedOg"
                                : "FgCorrectionUnavailableWithoutOg"
                        );
                    }
                    else
                    {
                        codes.Add("FgIndependentCorrection");
                    }
                }

                break;
            case "PreBoilGravity":
                codes.Add("RolePreBoilGravityAffectsIbu");
                if (isClear)
                {
                    codes.Add("IbuUnavailableWithoutPreBoilGravity");
                }

                break;
            case "PostBoilVolume":
                codes.Add("RoleVolumeCheckpointAffected:PostBoilVolume");
                codes.Add("RolePostBoilVolumeAffectsIbu");
                if (isClear)
                {
                    codes.Add("IbuUnavailableWithoutPostBoilVolume");
                }

                break;
            case "PreBoilVolume":
            case "IntoFermenterVolume":
            case "PackagedVolume":
                codes.Add($"RoleVolumeCheckpointAffected:{role}");
                break;
        }

        return codes;
    }

    private static bool IsDependentFgBinding(BrewMeasurementDependencyBinding dep) =>
        string.Equals(dep.Method, "Refractometer", StringComparison.Ordinal)
        && string.Equals(dep.FermentationContext, "AlcoholPresent", StringComparison.Ordinal);
}
