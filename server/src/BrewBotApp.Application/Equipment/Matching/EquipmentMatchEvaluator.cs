using System.Globalization;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Volumes;

namespace BrewBotApp.Application.Equipment.Matching;

internal static class EquipmentMatchEvaluator
{
    public static IReadOnlyList<EquipmentMatchCandidate> EvaluateAndRank(
        IReadOnlyList<EquipmentMatchCandidateRecord> records,
        EquipmentMatchQuery query,
        IBrewVolumeAndEquipmentCalculator volumeCalculator
    )
    {
        var evaluated = new List<EquipmentMatchCandidate>(records.Count);
        foreach (var record in records)
        {
            evaluated.Add(EvaluateSingle(record, query, volumeCalculator));
        }

        return evaluated
            .OrderBy(c => (int)c.Suitability)
            .ThenBy(c => c.ActiveOccupancies.Count == 0 ? 0 : 1)
            .ThenBy(c =>
                string.Equals(
                    c.Equipment.OperationalStatus,
                    "Serviceable",
                    StringComparison.Ordinal
                )
                    ? 0
                    : 1
            )
            .ThenBy(c => !c.HasUnknownLimits && !c.HasUnknownPower ? 0 : 1)
            .ThenBy(c => c.Equipment.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(c => c.Equipment.EquipmentId)
            .ToList();
    }

    private static EquipmentMatchCandidate EvaluateSingle(
        EquipmentMatchCandidateRecord record,
        EquipmentMatchQuery query,
        IBrewVolumeAndEquipmentCalculator volumeCalculator
    )
    {
        var eq = record.Equipment;
        var violations = new List<EquipmentMatchViolation>();
        var warnings = new List<string>();
        var hasUnknownLimits = false;
        var hasUnknownPower = false;

        switch (eq.OperationalStatus)
        {
            case "Faulty":
                warnings.Add("EquipmentFaulty: Equipment operational status is Faulty.");
                break;
            case "Maintenance":
                warnings.Add(
                    "EquipmentInMaintenance: Equipment operational status is Maintenance."
                );
                break;
            case "Unknown":
                warnings.Add("OperationalStatusUnknown: Equipment operational status is Unknown.");
                break;
        }

        if (record.ActiveOccupancies.Count > 0)
        {
            var sessionNames = string.Join(
                ", ",
                record.ActiveOccupancies.Select(o =>
                    o.BrewSessionName ?? o.BrewSessionId.ToString()
                )
            );
            warnings.Add(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"EquipmentOccupied: Equipment currently has {record.ActiveOccupancies.Count} open occupancy interval(s) ({sessionNames})."
                )
            );
        }

        var hasVolumeQuery =
            query.MashTotalVolumeWithGrainMl.HasValue
            || query.PreBoilMl.HasValue
            || query.PostBoilHotMl.HasValue
            || query.PostBoilMl.HasValue
            || query.IntoFermenterMl.HasValue;

        if (hasVolumeQuery)
        {
            EvaluateVolumes(
                eq,
                query,
                volumeCalculator,
                violations,
                warnings,
                out hasUnknownLimits
            );
        }

        if (query.MinimumPowerWatts.HasValue)
        {
            if (record.Powers.Count == 0)
            {
                hasUnknownPower = true;
                warnings.Add(
                    "UnknownPowerLevels: No saved heating power levels are recorded for this equipment."
                );
            }
            else
            {
                var maxWatts = record.Powers.Max(p => p.Watts);
                if (maxWatts < query.MinimumPowerWatts.Value)
                {
                    var delta = maxWatts - query.MinimumPowerWatts.Value;
                    violations.Add(
                        new EquipmentMatchViolation(
                            "InsufficientHeatingPower",
                            "MinimumPowerWatts",
                            maxWatts,
                            query.MinimumPowerWatts.Value,
                            delta,
                            "W",
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"Maximum equipment heating power ({maxWatts} W) is below required {query.MinimumPowerWatts.Value} W."
                            )
                        )
                    );
                }
            }
        }

        EquipmentMatchSuitability suitability;
        if (eq.OperationalStatus is "Faulty" or "Maintenance")
        {
            suitability = EquipmentMatchSuitability.Unserviceable;
        }
        else if (violations.Count > 0)
        {
            suitability = EquipmentMatchSuitability.ExceedsLimits;
        }
        else if (
            warnings.Count > 0
            || hasUnknownLimits
            || hasUnknownPower
            || record.ActiveOccupancies.Count > 0
        )
        {
            suitability = EquipmentMatchSuitability.SuitableWithWarnings;
        }
        else
        {
            suitability = EquipmentMatchSuitability.Suitable;
        }

        return new EquipmentMatchCandidate(
            eq,
            record.BoilOffMlPerHour,
            record.Powers,
            record.ActiveOccupancies,
            suitability,
            hasUnknownLimits,
            hasUnknownPower,
            violations,
            warnings
        );
    }

    private static void EvaluateVolumes(
        EquipmentSummary eq,
        EquipmentMatchQuery query,
        IBrewVolumeAndEquipmentCalculator volumeCalculator,
        List<EquipmentMatchViolation> violations,
        List<string> warnings,
        out bool hasUnknownLimits
    )
    {
        var isFermenter = string.Equals(eq.Kind, "Fermenter", StringComparison.Ordinal);
        var hasKettleUpperQuery =
            query.PreBoilMl.HasValue || query.PostBoilHotMl.HasValue || query.PostBoilMl.HasValue;
        var hasKettleOrMashQuery = query.MashTotalVolumeWithGrainMl.HasValue || hasKettleUpperQuery;

        if (isFermenter)
        {
            EvaluateFermenterVolumes(
                eq,
                query,
                volumeCalculator,
                violations,
                warnings,
                out hasUnknownLimits
            );
            return;
        }

        var kettleMaxMl = eq.WorkingMaxMl ?? eq.CapacityMl;
        var mashMaxMl = kettleMaxMl;
        var evaluateFermentation =
            query.IntoFermenterMl.HasValue
            && (eq.FermentationMaxMl.HasValue || !hasKettleOrMashQuery);
        var fermMaxMl = evaluateFermentation ? eq.FermentationMaxMl : null;

        var mashUnknown = query.MashTotalVolumeWithGrainMl.HasValue && !mashMaxMl.HasValue;
        var kettleUpperUnknown = hasKettleUpperQuery && !kettleMaxMl.HasValue;
        var fermUnknown = evaluateFermentation && !fermMaxMl.HasValue;

        hasUnknownLimits = mashUnknown || kettleUpperUnknown || fermUnknown;
        if (hasUnknownLimits)
        {
            warnings.Add(
                "UnknownEquipmentLimits: One or more requested volume checkpoints have no saved limit on this equipment."
            );
        }

        if (mashMaxMl == 0m && query.MashTotalVolumeWithGrainMl is > 0m)
        {
            var actual = Math.Round(
                query.MashTotalVolumeWithGrainMl.Value,
                2,
                MidpointRounding.AwayFromZero
            );
            violations.Add(
                new EquipmentMatchViolation(
                    DiagnosticCodes.MashTunCapacityExceeded,
                    "MashTotalVolumeWithGrainMl",
                    actual,
                    0m,
                    actual,
                    "ml",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Total mash volume with grain ({actual:0.##} ml) exceeds mash tun capacity (0 ml) by {actual:0.##} ml."
                    )
                )
            );
        }

        var kettleCheckVolume = query.PreBoilMl ?? query.PostBoilHotMl ?? query.PostBoilMl;
        var kettleCheckLabel =
            query.PreBoilMl.HasValue ? "PreBoilMl"
            : query.PostBoilHotMl.HasValue ? "PostBoilHotMl"
            : "PostBoilMl";

        if (kettleCheckVolume is > 0m)
        {
            var actual = Math.Round(kettleCheckVolume.Value, 2, MidpointRounding.AwayFromZero);
            if (kettleMaxMl == 0m)
            {
                violations.Add(
                    new EquipmentMatchViolation(
                        DiagnosticCodes.KettleCapacityExceeded,
                        kettleCheckLabel,
                        actual,
                        0m,
                        actual,
                        "ml",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Kettle volume ({kettleCheckLabel}: {actual:0.##} ml) exceeds kettle maximum working capacity (0 ml) by {actual:0.##} ml."
                        )
                    )
                );
            }
            else if (
                eq.WorkingRecommendedMl == 0m
                && (!kettleMaxMl.HasValue || kettleCheckVolume.Value <= kettleMaxMl.Value)
            )
            {
                warnings.Add(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{DiagnosticCodes.KettleRecommendedVolumeExceeded}: Kettle volume ({kettleCheckLabel}: {actual:0.##} ml) exceeds kettle recommended working volume (0 ml) by {actual:0.##} ml; boil-over risk increases."
                    )
                );
            }
        }

        if (evaluateFermentation && fermMaxMl == 0m && query.IntoFermenterMl is > 0m)
        {
            var actual = Math.Round(query.IntoFermenterMl.Value, 2, MidpointRounding.AwayFromZero);
            violations.Add(
                new EquipmentMatchViolation(
                    DiagnosticCodes.FermenterCapacityExceeded,
                    "IntoFermenterMl",
                    actual,
                    0m,
                    actual,
                    "ml",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Into-fermenter volume ({actual:0.##} ml) exceeds fermenter capacity (0 ml) by {actual:0.##} ml."
                    )
                )
            );
        }

        var profile = new EquipmentProfile(
            MinimumWorkingMl: eq.WorkingMinMl is > 0m ? eq.WorkingMinMl : null,
            RecommendedWorkingMl: eq.WorkingRecommendedMl is > 0m ? eq.WorkingRecommendedMl : null,
            MaximumWorkingMl: kettleMaxMl is > 0m ? kettleMaxMl : null,
            MaximumMashTunMl: mashMaxMl is > 0m ? mashMaxMl : null,
            MaximumFermentationMl: fermMaxMl is > 0m ? fermMaxMl : null
        );

        var request = new EquipmentCheckRequest(
            profile,
            query.MashTotalVolumeWithGrainMl,
            query.PreBoilMl,
            query.PostBoilHotMl,
            query.PostBoilMl,
            evaluateFermentation ? query.IntoFermenterMl : null
        );

        RunCalculatorChecks(request, volumeCalculator, violations, warnings, ref hasUnknownLimits);
    }

    private static void EvaluateFermenterVolumes(
        EquipmentSummary eq,
        EquipmentMatchQuery query,
        IBrewVolumeAndEquipmentCalculator volumeCalculator,
        List<EquipmentMatchViolation> violations,
        List<string> warnings,
        out bool hasUnknownLimits
    )
    {
        var fermMaxMl = eq.FermentationMaxMl ?? eq.WorkingMaxMl ?? eq.CapacityMl;
        hasUnknownLimits = !query.IntoFermenterMl.HasValue || !fermMaxMl.HasValue;

        if (hasUnknownLimits)
        {
            warnings.Add(
                "UnknownEquipmentLimits: One or more requested volume checkpoints have no saved limit on this equipment."
            );
        }

        if (!query.IntoFermenterMl.HasValue || !fermMaxMl.HasValue)
        {
            return;
        }

        if (fermMaxMl == 0m && query.IntoFermenterMl.Value > 0m)
        {
            var actual = Math.Round(query.IntoFermenterMl.Value, 2, MidpointRounding.AwayFromZero);
            violations.Add(
                new EquipmentMatchViolation(
                    DiagnosticCodes.FermenterCapacityExceeded,
                    "IntoFermenterMl",
                    actual,
                    0m,
                    actual,
                    "ml",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Into-fermenter volume ({actual:0.##} ml) exceeds fermenter capacity (0 ml) by {actual:0.##} ml."
                    )
                )
            );
            return;
        }

        if (fermMaxMl > 0m)
        {
            var request = new EquipmentCheckRequest(
                new EquipmentProfile(MaximumFermentationMl: fermMaxMl),
                IntoFermenterMl: query.IntoFermenterMl
            );
            RunCalculatorChecks(
                request,
                volumeCalculator,
                violations,
                warnings,
                ref hasUnknownLimits
            );
        }
    }

    private static void RunCalculatorChecks(
        EquipmentCheckRequest request,
        IBrewVolumeAndEquipmentCalculator volumeCalculator,
        List<EquipmentMatchViolation> violations,
        List<string> warnings,
        ref bool hasUnknownLimits
    )
    {
        if (!HasAnyPositiveLimit(request.Equipment) || !HasAnyRequestedVolume(request))
        {
            return;
        }

        var checkResult = volumeCalculator.CheckEquipmentConstraints(request);
        if (checkResult.Data is null)
        {
            hasUnknownLimits = true;
            warnings.Add(
                "InconsistentEquipmentLimits: Saved equipment volume bounds are inconsistent; inconsistent limit(s) were skipped during evaluation."
            );

            var sanitizedProfile = request.Equipment with { RecommendedWorkingMl = null };
            if (!HasAnyPositiveLimit(sanitizedProfile))
            {
                return;
            }

            checkResult = volumeCalculator.CheckEquipmentConstraints(
                request with
                {
                    Equipment = sanitizedProfile,
                }
            );
            if (checkResult.Data is null)
            {
                return;
            }
        }

        foreach (var v in checkResult.Data.Violations)
        {
            if (
                string.Equals(
                    v.Code,
                    DiagnosticCodes.KettleRecommendedVolumeExceeded,
                    StringComparison.Ordinal
                )
            )
            {
                warnings.Add($"{v.Code}: {v.Message}");
            }
            else
            {
                violations.Add(
                    new EquipmentMatchViolation(
                        v.Code,
                        v.Checkpoint,
                        v.ActualMl,
                        v.LimitMl,
                        v.DeltaMl,
                        "ml",
                        v.Message
                    )
                );
            }
        }
    }

    private static bool HasAnyPositiveLimit(EquipmentProfile profile) =>
        profile.MinimumWorkingMl.HasValue
        || profile.RecommendedWorkingMl.HasValue
        || profile.MaximumWorkingMl.HasValue
        || profile.MaximumMashTunMl.HasValue
        || profile.MaximumFermentationMl.HasValue;

    private static bool HasAnyRequestedVolume(EquipmentCheckRequest request) =>
        request.MashTotalVolumeWithGrainMl.HasValue
        || request.PreBoilMl.HasValue
        || request.PostBoilHotMl.HasValue
        || request.PostBoilMl.HasValue
        || request.IntoFermenterMl.HasValue;
}
