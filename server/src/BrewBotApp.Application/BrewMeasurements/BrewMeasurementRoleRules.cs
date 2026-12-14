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
        Guid? currentCalculationId
    )
    {
        ArgumentNullException.ThrowIfNull(sortedRoles);

        var consequences = new List<string>
        {
            $"Previous instrument corrections remain attached to revision {currentRevisionId:D} and are not copied to the new revision.",
            $"Selected role assignments ({string.Join(", ", sortedRoles)}) will remain on this measurement.",
        };

        if (currentCalculationId.HasValue)
        {
            consequences.Add(
                $"Current session calculation {currentCalculationId.Value:D} will be marked stale while keeping historical calculations."
            );
        }

        foreach (var role in sortedRoles)
        {
            switch (role)
            {
                case "OG":
                    consequences.Add(
                        "Revising OG invalidates dependent refractometer FG correction input (original extract) and dependent actual results (ABV, efficiency, IBU)."
                    );
                    break;
                case "FG":
                    consequences.Add(
                        "Revising FG invalidates dependent ABV and actual fermentation results."
                    );
                    break;
                case "PreBoilVolume":
                case "PostBoilVolume":
                case "IntoFermenterVolume":
                case "PackagedVolume":
                    consequences.Add(
                        $"Revising {role} invalidates the {role} checkpoint and dependent actual calculations."
                    );
                    break;
            }
        }

        return consequences;
    }

    public static IReadOnlyList<string> BuildRevisionConsequenceCodes(
        Guid? currentCalculationId,
        IReadOnlyList<string> sortedRoles
    )
    {
        ArgumentNullException.ThrowIfNull(sortedRoles);

        var codes = new List<string>
        {
            "PreviousCorrectionsStayOnPreviousRevision",
            "SelectedRolesRetained",
        };

        if (currentCalculationId.HasValue)
        {
            codes.Add("CurrentCalculationInvalidated");
        }

        foreach (var role in sortedRoles)
        {
            switch (role)
            {
                case "OG":
                    codes.Add("RoleOgInvalidatesFgRefractometerAndResults");
                    break;
                case "FG":
                    codes.Add("RoleFgInvalidatesAbvAndResults");
                    break;
                case "PreBoilVolume":
                case "PostBoilVolume":
                case "IntoFermenterVolume":
                case "PackagedVolume":
                    codes.Add($"RoleVolumeCheckpointInvalidatesCalculations:{role}");
                    break;
            }
        }

        return codes;
    }

    public static IReadOnlyList<string> BuildSelectionChangeConsequences(
        string role,
        string action,
        Guid? currentCalculationId
    )
    {
        var consequences = new List<string>();
        if (string.Equals(action, "Clear", StringComparison.Ordinal))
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
                $"Current session calculation {currentCalculationId.Value:D} will be marked stale while keeping historical calculations."
            );
        }

        switch (role)
        {
            case "OG":
                consequences.Add(
                    "Changing OG updates dependent refractometer FG correction (if selected) and invalidates dependent actual results (ABV, efficiency, IBU)."
                );
                break;
            case "FG":
                consequences.Add(
                    "Changing FG invalidates dependent ABV and actual fermentation results."
                );
                break;
            case "PreBoilVolume":
            case "PostBoilVolume":
            case "IntoFermenterVolume":
            case "PackagedVolume":
                consequences.Add(
                    $"Changing {role} invalidates the {role} checkpoint and dependent actual calculations."
                );
                break;
        }

        return consequences;
    }

    public static IReadOnlyList<string> BuildSelectionChangeConsequenceCodes(
        string role,
        string action,
        Guid? currentCalculationId
    )
    {
        var codes = new List<string>
        {
            string.Equals(action, "Clear", StringComparison.Ordinal)
                ? $"SelectionCleared:{role}"
                : $"SelectionReplaced:{role}",
            "HistoricalCorrectionsPreserved",
        };

        if (currentCalculationId.HasValue)
        {
            codes.Add("CurrentCalculationInvalidated");
        }

        switch (role)
        {
            case "OG":
                codes.Add("RoleOgUpdatesDependentFgAndInvalidatesResults");
                break;
            case "FG":
                codes.Add("RoleFgInvalidatesAbvAndResults");
                break;
            case "PreBoilVolume":
            case "PostBoilVolume":
            case "IntoFermenterVolume":
            case "PackagedVolume":
                codes.Add($"RoleVolumeCheckpointInvalidatesCalculations:{role}");
                break;
        }

        return codes;
    }
}
