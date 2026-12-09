using System.Globalization;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Volumes;

namespace BrewBotApp.Application.BrewPlans;

public static class BrewPlanEquipmentWarningsEvaluator
{
    public static IReadOnlyList<BrewPlanEquipmentWarning> Evaluate(
        IReadOnlyList<(
            Guid EquipmentId,
            string Role,
            BrewPlanEquipmentCandidateRead Candidate
        )> selections,
        decimal? plannedVolumeMl,
        string? plannedVolumeBasis,
        IBrewVolumeAndEquipmentCalculator volumeCalculator
    )
    {
        ArgumentNullException.ThrowIfNull(selections);
        ArgumentNullException.ThrowIfNull(volumeCalculator);

        var warnings = new List<BrewPlanEquipmentWarning>();

        foreach (var (equipmentId, role, candidate) in selections)
        {
            switch (candidate.OperationalStatus)
            {
                case "Faulty":
                    warnings.Add(
                        new BrewPlanEquipmentWarning(
                            equipmentId,
                            role,
                            candidate.Name,
                            "EquipmentFaulty",
                            $"Equipment '{candidate.Name}' operational status is Faulty."
                        )
                    );
                    break;
                case "Maintenance":
                    warnings.Add(
                        new BrewPlanEquipmentWarning(
                            equipmentId,
                            role,
                            candidate.Name,
                            "EquipmentInMaintenance",
                            $"Equipment '{candidate.Name}' operational status is Maintenance."
                        )
                    );
                    break;
                case "Unknown":
                    warnings.Add(
                        new BrewPlanEquipmentWarning(
                            equipmentId,
                            role,
                            candidate.Name,
                            "OperationalStatusUnknown",
                            $"Equipment '{candidate.Name}' operational status is Unknown."
                        )
                    );
                    break;
            }

            foreach (var occupancy in candidate.ActiveOccupancies)
            {
                var sessionLabel =
                    occupancy.BrewSessionName ?? occupancy.BrewSessionId.ToString("D");
                warnings.Add(
                    new BrewPlanEquipmentWarning(
                        equipmentId,
                        role,
                        candidate.Name,
                        "EquipmentOccupied",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Equipment '{candidate.Name}' is currently occupied by active brew session '{sessionLabel}'."
                        ),
                        RelatedSessionId: occupancy.BrewSessionId,
                        RelatedSessionName: occupancy.BrewSessionName
                    )
                );
            }

            if (!plannedVolumeMl.HasValue || plannedVolumeMl.Value <= 0m)
            {
                continue;
            }

            var isFermenter =
                string.Equals(candidate.Kind, "Fermenter", StringComparison.Ordinal)
                || string.Equals(role, "Fermenter", StringComparison.OrdinalIgnoreCase);

            var profile = new EquipmentProfile(
                MinimumWorkingMl: candidate.WorkingMinMl,
                RecommendedWorkingMl: candidate.WorkingRecommendedMl,
                MaximumWorkingMl: candidate.WorkingMaxMl ?? candidate.CapacityMl,
                MaximumMashTunMl: null,
                MaximumFermentationMl: candidate.FermentationMaxMl
                    ?? (isFermenter ? candidate.CapacityMl : null)
            );

            var checkRequest = BuildCheckRequest(
                profile,
                isFermenter,
                plannedVolumeMl.Value,
                plannedVolumeBasis
            );
            var checkResult = volumeCalculator.CheckEquipmentConstraints(checkRequest);

            if (checkResult.Status == CalculationStatus.Unavailable)
            {
                warnings.Add(
                    new BrewPlanEquipmentWarning(
                        equipmentId,
                        role,
                        candidate.Name,
                        "UnknownEquipmentLimits",
                        $"Equipment '{candidate.Name}' has no recorded volume limits for this checkpoint; planning is not blocked."
                    )
                );
                continue;
            }

            var seenViolationCodes = new HashSet<string>(StringComparer.Ordinal);
            if (checkResult.Data is not null)
            {
                foreach (var violation in checkResult.Data.Violations)
                {
                    seenViolationCodes.Add(violation.Code);
                    warnings.Add(
                        new BrewPlanEquipmentWarning(
                            equipmentId,
                            role,
                            candidate.Name,
                            violation.Code,
                            violation.Message,
                            LimitMl: violation.LimitMl,
                            PlannedMl: violation.ActualMl
                        )
                    );
                }
            }

            foreach (var diagnostic in checkResult.Warnings)
            {
                if (seenViolationCodes.Contains(diagnostic.Code))
                {
                    continue;
                }

                warnings.Add(
                    new BrewPlanEquipmentWarning(
                        equipmentId,
                        role,
                        candidate.Name,
                        diagnostic.Code,
                        diagnostic.Message,
                        PlannedMl: plannedVolumeMl
                    )
                );
            }
        }

        return warnings;
    }

    private static EquipmentCheckRequest BuildCheckRequest(
        EquipmentProfile profile,
        bool isFermenter,
        decimal plannedVolumeMl,
        string? plannedVolumeBasis
    )
    {
        if (
            isFermenter
            || string.Equals(plannedVolumeBasis, "IntoFermenter", StringComparison.Ordinal)
            || string.Equals(plannedVolumeBasis, "Packaged", StringComparison.Ordinal)
        )
        {
            return isFermenter
                ? new EquipmentCheckRequest(profile, IntoFermenterMl: plannedVolumeMl)
                : new EquipmentCheckRequest(profile, PostBoilMl: plannedVolumeMl);
        }

        if (string.Equals(plannedVolumeBasis, "PreBoil", StringComparison.Ordinal))
        {
            return new EquipmentCheckRequest(profile, PreBoilMl: plannedVolumeMl);
        }

        return new EquipmentCheckRequest(profile, PostBoilMl: plannedVolumeMl);
    }
}
