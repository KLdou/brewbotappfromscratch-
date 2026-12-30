using System.Globalization;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Inventory.Freshness;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Recipes;

namespace BrewBotApp.Application.Inventory.Matching;

internal static class InventoryPackageMatchEvaluator
{
    private const int expiringSoonWindowDays = 30;
    private const string hopFormulaKey = "hop_substitution_ibu_preserving";
    private const string fermentableFormulaKey = "fermentable_substitution_extract_preserving";
    private const string formulaVersion = "1.0.0";

    public static SameCanonicalEvaluation EvaluateSameCanonical(
        InventoryMatchingCanonicalInfo target,
        IReadOnlyList<InventoryMatchingPackageRecord> packages,
        IReadOnlyList<InventoryMatchingReservationRecord> reservations,
        decimal requiredAmount,
        string unit,
        DateOnly asOfDate,
        InventoryMatchReferenceProperties? referenceProperties,
        IBrewRecipeAndBatchCalculator calculator
    )
    {
        var pinnedByPackage = BuildPinnedReservationMap(reservations);
        var unboundReserved = reservations
            .Where(r => r.InventoryItemId is null && r.CanonicalIngredientId == target.Id)
            .Sum(r => r.ReservedAmount);

        var usableRecords = new List<InventoryMatchingPackageRecord>();
        var expiredRecords = new List<InventoryMatchingPackageRecord>();

        foreach (var record in packages)
        {
            var bestBefore = record.Details.Package.BestBefore;
            if (bestBefore is not null && bestBefore.Value < asOfDate)
            {
                expiredRecords.Add(record);
            }
            else
            {
                usableRecords.Add(record);
            }
        }

        var orderedUsable = OrderUsablePackages(usableRecords).ToList();
        var orderedExpired = expiredRecords
            .OrderByDescending(x => x.Details.Package.BestBefore)
            .ThenBy(x => x.Details.Package.Id)
            .ToList();

        var usablePackageIds = orderedUsable.Select(x => x.Details.Package.Id).ToHashSet();
        var expiredPackageIds = orderedExpired.Select(x => x.Details.Package.Id).ToHashSet();
        var totalUsablePhysical = orderedUsable.Sum(x => x.Details.Package.CurrentAmount);
        // Unified canonical pool rule (2026-12-23): include active pinned reservations on usable
        // packages and on zero-stock non-archived packages of the same canonical (excluding expired).
        var usablePinnedTotal = reservations
            .Where(r =>
                r.InventoryItemId is Guid pkgId
                && !expiredPackageIds.Contains(pkgId)
                && (usablePackageIds.Contains(pkgId) || r.CanonicalIngredientId == target.Id)
            )
            .Sum(r => r.ReservedAmount);
        var totalReservedOnUsable = usablePinnedTotal + unboundReserved;
        var freeUsablePool = Math.Max(0m, totalUsablePhysical - totalReservedOnUsable);
        var cutoff = InventoryOwnerDateResolver.AddDaysClamped(asOfDate, expiringSoonWindowDays);

        var usableCandidates = orderedUsable
            .Select(record =>
                BuildCandidate(
                    record,
                    target.Kind,
                    pinnedByPackage.GetValueOrDefault(record.Details.Package.Id),
                    freeUsablePool,
                    requiredAmount,
                    unit,
                    asOfDate,
                    cutoff,
                    referenceProperties,
                    calculator
                )
            )
            .ToList();

        var expiredCandidates = orderedExpired
            .Select(record =>
                BuildCandidate(
                    record,
                    target.Kind,
                    pinnedByPackage.GetValueOrDefault(record.Details.Package.Id),
                    0m,
                    requiredAmount,
                    unit,
                    asOfDate,
                    cutoff,
                    referenceProperties,
                    calculator
                )
            )
            .ToList();

        var hasDifferingProperties = HaveDifferingPhysicalProperties(orderedUsable, target.Kind);
        var warnings = new List<string>();
        if (expiredCandidates.Count > 0)
        {
            warnings.Add(
                $"{expiredCandidates.Count} expired package(s) excluded from automatic selection; explicit user choice is required before using expired stock."
            );
        }

        if (target.Kind == "Hop")
        {
            foreach (var candidate in usableCandidates)
            {
                if (candidate.Package.Package.AlphaAcidPercent is null)
                {
                    warnings.Add(
                        $"Package '{candidate.Package.Package.OriginalName}' has unknown alpha acid %; IBU calculation will be incomplete."
                    );
                }
            }
        }

        var outcome = DetermineSelectionOutcome(
            usableCandidates,
            totalUsablePhysical,
            requiredAmount,
            hasDifferingProperties
        );

        Guid? recommendedPackageId = outcome
            is InventoryMatchSelectionOutcome.AutoSelected
                or InventoryMatchSelectionOutcome.ChoiceRequired
                or InventoryMatchSelectionOutcome.SplitConfirmationRequired
            ? usableCandidates[0].Package.Package.Id
            : null;

        var requiresReservationConfirmation =
            outcome
                is InventoryMatchSelectionOutcome.AutoSelected
                    or InventoryMatchSelectionOutcome.ChoiceRequired
                    or InventoryMatchSelectionOutcome.SplitConfirmationRequired
            && (
                outcome == InventoryMatchSelectionOutcome.SplitConfirmationRequired
                    ? freeUsablePool < usableCandidates[0].EffectiveRequiredAmount
                    : usableCandidates[0].WouldAffectOtherReservations
            );

        return new SameCanonicalEvaluation(
            outcome,
            recommendedPackageId,
            requiresReservationConfirmation,
            hasDifferingProperties,
            totalUsablePhysical,
            totalReservedOnUsable,
            freeUsablePool,
            usableCandidates,
            expiredCandidates,
            warnings
        );
    }

    public static IReadOnlyList<InventorySubstituteMatchGroup> EvaluateSubstitutes(
        InventoryMatchingCanonicalInfo target,
        IReadOnlyList<InventoryMatchingPackageRecord> otherPackages,
        IReadOnlyList<InventoryMatchingReservationRecord> reservations,
        IReadOnlyList<CanonicalHierarchyNode> hierarchyNodes,
        IReadOnlyList<InventoryCanonicalTagLink> tagLinks,
        decimal requiredAmount,
        string unit,
        DateOnly asOfDate,
        InventoryMatchReferenceProperties? referenceProperties,
        IBrewRecipeAndBatchCalculator calculator
    )
    {
        if (otherPackages.Count == 0)
        {
            return [];
        }

        var (descendants, ancestors) = BuildHierarchySets(target.Id, hierarchyNodes);
        var tagsByCanonical = tagLinks
            .GroupBy(t => t.CanonicalIngredientId)
            .ToDictionary(
                g => g.Key,
                g =>
                    g.OrderBy(t => t.TagKey, StringComparer.Ordinal)
                        .Select(t => (t.TagKey, t.TagName))
                        .Distinct()
                        .ToList()
            );

        var targetTagKeys = tagsByCanonical.TryGetValue(target.Id, out var targetTags)
            ? targetTags.Select(t => t.TagKey).ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);

        var hierarchyParentById = hierarchyNodes.ToDictionary(n => n.Id, n => n.ParentId);
        var packageToCanonical = otherPackages.ToDictionary(
            p => p.Details.Package.Id,
            p => p.CanonicalIngredientId
        );
        var pinnedByPackage = BuildPinnedReservationMap(reservations);
        var pinnedByCanonical = new Dictionary<Guid, decimal>();
        foreach (var r in reservations)
        {
            if (r.InventoryItemId is not Guid pkgId)
            {
                continue;
            }

            var canonicalId = packageToCanonical.TryGetValue(pkgId, out var pkgCanonicalId)
                ? pkgCanonicalId
                : r.CanonicalIngredientId;
            if (canonicalId.HasValue)
            {
                pinnedByCanonical[canonicalId.Value] =
                    pinnedByCanonical.GetValueOrDefault(canonicalId.Value) + r.ReservedAmount;
            }
        }
        var unboundByCanonical = reservations
            .Where(r => r.InventoryItemId is null && r.CanonicalIngredientId.HasValue)
            .GroupBy(r => r.CanonicalIngredientId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(r => r.ReservedAmount));

        var cutoff = InventoryOwnerDateResolver.AddDaysClamped(asOfDate, expiringSoonWindowDays);
        var rankedGroups =
            new List<(int Tier, int SharedTagCount, InventorySubstituteMatchGroup Group)>();

        foreach (var group in otherPackages.GroupBy(p => p.CanonicalIngredientId))
        {
            var candidateCanonicalId = group.Key;
            var candidatePackages = OrderUsablePackages(group).ToList();
            var first = candidatePackages[0];

            hierarchyParentById.TryGetValue(candidateCanonicalId, out var candidateParentId);

            var sharedTags = tagsByCanonical.TryGetValue(candidateCanonicalId, out var candTags)
                ? candTags.Where(t => targetTagKeys.Contains(t.TagKey)).ToList()
                : [];

            InventorySubstituteMatchBasis? basis = null;
            int tier = int.MaxValue;
            if (descendants.Contains(candidateCanonicalId))
            {
                basis = InventorySubstituteMatchBasis.HierarchyDescendant;
                tier = 0;
            }
            else if (target.ParentId is not null && candidateParentId == target.ParentId)
            {
                basis = InventorySubstituteMatchBasis.HierarchySibling;
                tier = 1;
            }
            else if (ancestors.Contains(candidateCanonicalId))
            {
                basis = InventorySubstituteMatchBasis.HierarchyParent;
                tier = 2;
            }
            else if (sharedTags.Count > 0)
            {
                basis = InventorySubstituteMatchBasis.SharedTags;
                tier = 3;
            }

            if (basis is null)
            {
                continue;
            }

            var totalPhysical = candidatePackages.Sum(p => p.Details.Package.CurrentAmount);
            var pinnedTotal = pinnedByCanonical.GetValueOrDefault(candidateCanonicalId);
            var unbound = unboundByCanonical.GetValueOrDefault(candidateCanonicalId);
            var totalReserved = pinnedTotal + unbound;
            var freeUsable = Math.Max(0m, totalPhysical - totalReserved);

            var candidates = candidatePackages
                .Select(record =>
                    BuildCandidate(
                        record,
                        first.CanonicalKind,
                        pinnedByPackage.GetValueOrDefault(record.Details.Package.Id),
                        freeUsable,
                        requiredAmount,
                        unit,
                        asOfDate,
                        cutoff,
                        referenceProperties,
                        calculator
                    )
                )
                .ToList();

            var topEffectiveRequired = candidates[0].EffectiveRequiredAmount;
            var coversFreely = freeUsable >= topEffectiveRequired;

            rankedGroups.Add(
                (
                    tier,
                    sharedTags.Count,
                    new InventorySubstituteMatchGroup(
                        candidateCanonicalId,
                        first.CanonicalName,
                        first.CanonicalKind,
                        basis.Value,
                        sharedTags.Select(t => t.TagKey).ToArray(),
                        sharedTags.Select(t => t.TagName).ToArray(),
                        totalPhysical,
                        totalReserved,
                        freeUsable,
                        unit,
                        coversFreely,
                        candidates
                    )
                )
            );
        }

        return rankedGroups
            .OrderBy(x => x.Tier)
            .ThenByDescending(x => x.SharedTagCount)
            .ThenBy(x => x.Group.CoversRequiredFreely ? 0 : 1)
            .ThenByDescending(x => x.Group.FreeUsableAmount)
            .ThenBy(x => x.Group.CanonicalName, StringComparer.Ordinal)
            .ThenBy(x => x.Group.CanonicalIngredientId)
            .Select(x => x.Group)
            .ToArray();
    }

    private static InventoryPackageMatchCandidate BuildCandidate(
        InventoryMatchingPackageRecord record,
        string canonicalKind,
        decimal pinnedReservedAmount,
        decimal freeUsablePool,
        decimal requiredAmount,
        string unit,
        DateOnly asOfDate,
        DateOnly cutoffDate,
        InventoryMatchReferenceProperties? referenceProperties,
        IBrewRecipeAndBatchCalculator calculator
    )
    {
        var details = record.Details;
        var summary = details.Package;
        var bestBefore = summary.BestBefore;
        var isExpired = bestBefore is not null && bestBefore.Value < asOfDate;
        var isExpiringSoon =
            bestBefore is not null
            && bestBefore.Value >= asOfDate
            && bestBefore.Value <= cutoffDate;
        var isOpen = string.Equals(summary.PackageState, "Open", StringComparison.Ordinal);

        int? daysUntilBestBefore = bestBefore is null
            ? null
            : bestBefore.Value.DayNumber - asOfDate.DayNumber;
        int? daysSinceOpened = summary.OpenedOn is null
            ? null
            : asOfDate.DayNumber - summary.OpenedOn.Value.DayNumber;

        var adjustment = ComputeAdjustment(
            details,
            canonicalKind,
            requiredAmount,
            unit,
            referenceProperties,
            calculator
        );
        var effectiveRequired = adjustment.AdjustedAmount ?? requiredAmount;

        var unpinnedOnPackage = Math.Max(0m, summary.CurrentAmount - pinnedReservedAmount);
        var availableWithoutImpact = isExpired ? 0m : Math.Min(unpinnedOnPackage, freeUsablePool);

        var coversPhysically = summary.CurrentAmount >= effectiveRequired;
        var wouldAffectOtherReservations = effectiveRequired > availableWithoutImpact;
        var differences = ComputeDifferences(details, canonicalKind, referenceProperties);

        return new InventoryPackageMatchCandidate(
            details,
            summary.CurrentAmount,
            pinnedReservedAmount,
            availableWithoutImpact,
            effectiveRequired,
            unit,
            isOpen,
            isExpired,
            isExpiringSoon,
            daysUntilBestBefore,
            daysSinceOpened,
            coversPhysically,
            wouldAffectOtherReservations,
            adjustment,
            differences
        );
    }

    private static InventorySubstitutionAdjustment ComputeAdjustment(
        InventoryPackageDetails candidate,
        string canonicalKind,
        decimal requiredAmount,
        string unit,
        InventoryMatchReferenceProperties? referenceProperties,
        IBrewRecipeAndBatchCalculator calculator
    )
    {
        if (string.Equals(unit, "g", StringComparison.Ordinal))
        {
            if (string.Equals(canonicalKind, "Hop", StringComparison.Ordinal))
            {
                return ComputeHopAdjustment(
                    candidate,
                    requiredAmount,
                    unit,
                    referenceProperties,
                    calculator
                );
            }

            if (canonicalKind is "Malt" or "Adjunct")
            {
                return ComputeFermentableAdjustment(
                    candidate,
                    requiredAmount,
                    unit,
                    referenceProperties,
                    calculator
                );
            }
        }

        return new InventorySubstitutionAdjustment(
            InventorySubstitutionAdjustmentStatus.NotApplicable,
            null,
            unit,
            null,
            null,
            null,
            null,
            []
        );
    }

    private static InventorySubstitutionAdjustment ComputeHopAdjustment(
        InventoryPackageDetails candidate,
        decimal requiredAmount,
        string unit,
        InventoryMatchReferenceProperties? referenceProperties,
        IBrewRecipeAndBatchCalculator calculator
    )
    {
        var refAa = referenceProperties?.AlphaAcidPercent;
        var candAa = candidate.Package.AlphaAcidPercent;
        var refHopForm = ParseHopForm(referenceProperties?.Form);
        var candHopForm = ParseHopForm(candidate.Form);
        var formDiffers =
            refHopForm is not null && candHopForm is not null && refHopForm != candHopForm;

        if (refAa is null && candAa is null && !formDiffers)
        {
            return new InventorySubstitutionAdjustment(
                InventorySubstitutionAdjustmentStatus.NotApplicable,
                null,
                unit,
                null,
                null,
                null,
                null,
                []
            );
        }

        if (refAa is null && candAa is null)
        {
            return new InventorySubstitutionAdjustment(
                InventorySubstitutionAdjustmentStatus.UnavailableMissingBoth,
                null,
                unit,
                null,
                hopFormulaKey,
                formulaVersion,
                "Alpha acid % is missing on both recipe reference and candidate package.",
                []
            );
        }

        if (refAa is null)
        {
            return new InventorySubstitutionAdjustment(
                InventorySubstitutionAdjustmentStatus.UnavailableMissingReference,
                null,
                unit,
                null,
                hopFormulaKey,
                formulaVersion,
                "Exact AA-based equivalence cannot be derived without recipe reference alpha acid %.",
                []
            );
        }

        if (candAa is null)
        {
            return new InventorySubstitutionAdjustment(
                InventorySubstitutionAdjustmentStatus.UnavailableMissingCandidateProperty,
                null,
                unit,
                null,
                hopFormulaKey,
                formulaVersion,
                "Package alpha acid % is unknown; IBU-preserving quantity adjustment is unavailable.",
                []
            );
        }

        var warnings = new List<string>();
        var useForms = refHopForm is not null && candHopForm is not null;
        if (!useForms && (refHopForm is not null || candHopForm is not null))
        {
            warnings.Add(
                "Hop form is known on only one side; IBU-preserving calculation scaled by alpha acid % only."
            );
        }

        var result = calculator.SubstituteHop(
            new HopSubstitutionRequest(
                OriginalMassG: requiredAmount,
                OriginalAlphaAcidPercent: refAa,
                ReplacementAlphaAcidPercent: candAa,
                OriginalBoilTime: referenceProperties?.BoilTime,
                ReplacementBoilTime: referenceProperties?.BoilTime,
                OriginalHopForm: useForms ? refHopForm : null,
                ReplacementHopForm: useForms ? candHopForm : null,
                BatchVolumeMl: referenceProperties?.BatchVolumeMl,
                BoilGravitySg: referenceProperties?.BoilGravitySg
            )
        );

        foreach (var w in result.Warnings)
        {
            warnings.Add(w.Message);
        }

        if (
            result.Status == CalculationStatus.Success
            && result.Data is not null
            && result.Data.ReplacementMassG.Status == MetricStatus.Calculated
        )
        {
            return new InventorySubstitutionAdjustment(
                InventorySubstitutionAdjustmentStatus.Calculated,
                result.Data.ReplacementMassG.Value,
                unit,
                result.Data.MassRatio.Status == MetricStatus.Calculated
                    ? result.Data.MassRatio.Value
                    : null,
                hopFormulaKey,
                formulaVersion,
                null,
                warnings
            );
        }

        var failureReason = string.Join(
            " ",
            result.Errors.Concat(result.MissingInputs).Select(d => d.Message)
        );
        return new InventorySubstitutionAdjustment(
            InventorySubstitutionAdjustmentStatus.UnavailableInvalidOrIncompleteInputs,
            null,
            unit,
            null,
            hopFormulaKey,
            formulaVersion,
            string.IsNullOrWhiteSpace(failureReason)
                ? "Hop substitution calculation could not be completed."
                : failureReason,
            warnings
        );
    }

    private static InventorySubstitutionAdjustment ComputeFermentableAdjustment(
        InventoryPackageDetails candidate,
        decimal requiredAmount,
        string unit,
        InventoryMatchReferenceProperties? referenceProperties,
        IBrewRecipeAndBatchCalculator calculator
    )
    {
        var refExtract = referenceProperties?.ExtractPercent;
        var candExtract = candidate.ExtractPercent;

        if (refExtract is null && candExtract is null)
        {
            return new InventorySubstitutionAdjustment(
                InventorySubstitutionAdjustmentStatus.NotApplicable,
                null,
                unit,
                null,
                null,
                null,
                null,
                []
            );
        }

        if (refExtract is null)
        {
            return new InventorySubstitutionAdjustment(
                InventorySubstitutionAdjustmentStatus.UnavailableMissingReference,
                null,
                unit,
                null,
                fermentableFormulaKey,
                formulaVersion,
                "Exact extract-based equivalence cannot be derived without recipe reference extract %.",
                []
            );
        }

        if (candExtract is null)
        {
            return new InventorySubstitutionAdjustment(
                InventorySubstitutionAdjustmentStatus.UnavailableMissingCandidateProperty,
                null,
                unit,
                null,
                fermentableFormulaKey,
                formulaVersion,
                "Package extract % is unknown; extract-preserving quantity adjustment is unavailable.",
                []
            );
        }

        var origBasis = ParseExtractBasis(referenceProperties?.ExtractBasis);
        var replBasis = ParseExtractBasis(candidate.ExtractBasis);
        if (origBasis is null || replBasis is null)
        {
            return new InventorySubstitutionAdjustment(
                InventorySubstitutionAdjustmentStatus.UnavailableInvalidOrIncompleteInputs,
                null,
                unit,
                null,
                fermentableFormulaKey,
                formulaVersion,
                "Known ExtractBasis (AsIs or DryBasis) is required on both sides for extract-preserving substitution.",
                []
            );
        }

        var result = calculator.SubstituteFermentable(
            new FermentableSubstitutionRequest(
                OriginalMassG: requiredAmount,
                OriginalExtractPercent: refExtract,
                OriginalExtractBasis: origBasis,
                OriginalMoisturePercent: referenceProperties?.MoisturePercent,
                ReplacementExtractPercent: candExtract,
                ReplacementExtractBasis: replBasis,
                ReplacementMoisturePercent: candidate.MoisturePercent
            )
        );

        var warnings = result.Warnings.Select(w => w.Message).ToArray();
        if (
            result.Status == CalculationStatus.Success
            && result.Data is not null
            && result.Data.ReplacementMassG.Status == MetricStatus.Calculated
        )
        {
            return new InventorySubstitutionAdjustment(
                InventorySubstitutionAdjustmentStatus.Calculated,
                result.Data.ReplacementMassG.Value,
                unit,
                result.Data.MassRatio.Status == MetricStatus.Calculated
                    ? result.Data.MassRatio.Value
                    : null,
                fermentableFormulaKey,
                formulaVersion,
                null,
                warnings
            );
        }

        var failureReason = string.Join(
            " ",
            result.Errors.Concat(result.MissingInputs).Select(d => d.Message)
        );
        return new InventorySubstitutionAdjustment(
            InventorySubstitutionAdjustmentStatus.UnavailableInvalidOrIncompleteInputs,
            null,
            unit,
            null,
            fermentableFormulaKey,
            formulaVersion,
            string.IsNullOrWhiteSpace(failureReason)
                ? "Fermentable substitution calculation could not be completed."
                : failureReason,
            warnings
        );
    }

    private static IReadOnlyList<InventoryPropertyDifference> ComputeDifferences(
        InventoryPackageDetails candidate,
        string canonicalKind,
        InventoryMatchReferenceProperties? referenceProperties
    )
    {
        if (referenceProperties is null)
        {
            return [];
        }

        var diffs = new List<InventoryPropertyDifference>();

        CompareDecimal(
            diffs,
            nameof(InventoryMatchReferenceProperties.AlphaAcidPercent),
            referenceProperties.AlphaAcidPercent,
            candidate.Package.AlphaAcidPercent
        );
        CompareForm(diffs, canonicalKind, referenceProperties.Form, candidate.Form);
        CompareDecimal(
            diffs,
            nameof(InventoryMatchReferenceProperties.ExtractPercent),
            referenceProperties.ExtractPercent,
            candidate.ExtractPercent
        );
        CompareString(
            diffs,
            nameof(InventoryMatchReferenceProperties.ExtractBasis),
            referenceProperties.ExtractBasis,
            candidate.ExtractBasis
        );
        CompareDecimal(
            diffs,
            nameof(InventoryMatchReferenceProperties.MoisturePercent),
            referenceProperties.MoisturePercent,
            candidate.MoisturePercent
        );
        CompareDecimal(
            diffs,
            nameof(InventoryMatchReferenceProperties.ColorEbc),
            referenceProperties.ColorEbc,
            candidate.ColorEbc
        );
        CompareDecimal(
            diffs,
            nameof(InventoryMatchReferenceProperties.ConcentrationPercent),
            referenceProperties.ConcentrationPercent,
            candidate.ConcentrationPercent
        );
        CompareString(
            diffs,
            nameof(InventoryMatchReferenceProperties.ConcentrationBasis),
            referenceProperties.ConcentrationBasis,
            candidate.ConcentrationBasis
        );
        CompareDecimal(
            diffs,
            nameof(InventoryMatchReferenceProperties.DensityGPerMl),
            referenceProperties.DensityGPerMl,
            candidate.DensityGPerMl
        );
        CompareString(
            diffs,
            nameof(InventoryMatchReferenceProperties.GrainState),
            referenceProperties.GrainState,
            candidate.GrainState
        );

        return diffs;
    }

    private static void CompareDecimal(
        List<InventoryPropertyDifference> diffs,
        string name,
        decimal? refValue,
        decimal? candValue
    )
    {
        if (refValue is null && candValue is null)
        {
            return;
        }

        if (refValue == candValue)
        {
            return;
        }

        diffs.Add(
            new InventoryPropertyDifference(
                name,
                refValue?.ToString("0.######", CultureInfo.InvariantCulture),
                candValue?.ToString("0.######", CultureInfo.InvariantCulture),
                refValue is null,
                candValue is null
            )
        );
    }

    private static void CompareForm(
        List<InventoryPropertyDifference> diffs,
        string canonicalKind,
        string? refValue,
        string? candValue
    )
    {
        if (
            string.Equals(canonicalKind, "Hop", StringComparison.Ordinal)
            && ParseHopForm(refValue) is HopForm refHopForm
            && ParseHopForm(candValue) is HopForm candHopForm
            && refHopForm == candHopForm
        )
        {
            return;
        }

        CompareString(diffs, nameof(InventoryMatchReferenceProperties.Form), refValue, candValue);
    }

    private static void CompareString(
        List<InventoryPropertyDifference> diffs,
        string name,
        string? refValue,
        string? candValue
    )
    {
        if (refValue is null && candValue is null)
        {
            return;
        }

        if (string.Equals(refValue, candValue, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        diffs.Add(
            new InventoryPropertyDifference(
                name,
                refValue,
                candValue,
                refValue is null,
                candValue is null
            )
        );
    }

    private static InventoryMatchSelectionOutcome DetermineSelectionOutcome(
        IReadOnlyList<InventoryPackageMatchCandidate> usableCandidates,
        decimal totalUsablePhysical,
        decimal requiredAmount,
        bool hasDifferingProperties
    )
    {
        if (usableCandidates.Count == 0)
        {
            return InventoryMatchSelectionOutcome.NoUsableStock;
        }

        if (usableCandidates.All(c => totalUsablePhysical < c.EffectiveRequiredAmount))
        {
            return InventoryMatchSelectionOutcome.InsufficientPhysicalStock;
        }

        var top = usableCandidates[0];
        var adjustmentRequiresChoice =
            top.EffectiveRequiredAmount != requiredAmount
            || top.Adjustment.Status
                is InventorySubstitutionAdjustmentStatus.UnavailableMissingCandidateProperty
                    or InventorySubstitutionAdjustmentStatus.UnavailableInvalidOrIncompleteInputs;

        if (hasDifferingProperties || adjustmentRequiresChoice)
        {
            return InventoryMatchSelectionOutcome.ChoiceRequired;
        }

        if (!top.CoversRequiredPhysically)
        {
            return InventoryMatchSelectionOutcome.SplitConfirmationRequired;
        }

        return InventoryMatchSelectionOutcome.AutoSelected;
    }

    private static bool HaveDifferingPhysicalProperties(
        IReadOnlyList<InventoryMatchingPackageRecord> records,
        string canonicalKind
    )
    {
        if (records.Count <= 1)
        {
            return false;
        }

        var first = CreatePropertySignature(records[0].Details, canonicalKind);
        for (var i = 1; i < records.Count; i++)
        {
            if (!first.Equals(CreatePropertySignature(records[i].Details, canonicalKind)))
            {
                return true;
            }
        }

        return false;
    }

    private static PackagePropertySignature CreatePropertySignature(
        InventoryPackageDetails d,
        string canonicalKind
    ) =>
        new(
            d.ManufacturerName,
            d.CountryOfOrigin,
            NormalizeFormForSignature(canonicalKind, d.Form),
            d.CropYear,
            d.Package.AlphaAcidPercent,
            d.ColorEbc,
            d.ExtractPercent,
            d.ExtractBasis,
            d.MoisturePercent,
            d.ConcentrationPercent,
            d.ConcentrationBasis,
            d.DensityGPerMl,
            d.GrainState
        );

    private static string? NormalizeFormForSignature(string canonicalKind, string? rawForm) =>
        string.Equals(canonicalKind, "Hop", StringComparison.Ordinal)
        && ParseHopForm(rawForm) is HopForm parsed
            ? parsed.ToString()
            : rawForm;

    private static IOrderedEnumerable<InventoryMatchingPackageRecord> OrderUsablePackages(
        IEnumerable<InventoryMatchingPackageRecord> packages
    ) =>
        packages
            .OrderBy(x =>
                string.Equals(x.Details.Package.PackageState, "Open", StringComparison.Ordinal)
                    ? 0
                    : 1
            )
            .ThenBy(x => x.Details.Package.BestBefore is null ? 1 : 0)
            .ThenBy(x => x.Details.Package.BestBefore)
            .ThenBy(x => x.Details.Package.OpenedOn is null ? 1 : 0)
            .ThenBy(x => x.Details.Package.OpenedOn)
            .ThenBy(x => x.Details.Package.CreatedAt)
            .ThenBy(x => x.Details.Package.Id);

    private static Dictionary<Guid, decimal> BuildPinnedReservationMap(
        IReadOnlyList<InventoryMatchingReservationRecord> reservations
    )
    {
        var map = new Dictionary<Guid, decimal>();
        foreach (var reservation in reservations)
        {
            if (reservation.InventoryItemId is Guid packageId)
            {
                map[packageId] = map.GetValueOrDefault(packageId) + reservation.ReservedAmount;
            }
        }

        return map;
    }

    private static (HashSet<Guid> Descendants, HashSet<Guid> Ancestors) BuildHierarchySets(
        Guid targetId,
        IReadOnlyList<CanonicalHierarchyNode> nodes
    )
    {
        var childrenByParent = new Dictionary<Guid, List<Guid>>();
        var parentById = new Dictionary<Guid, Guid?>();
        foreach (var node in nodes)
        {
            parentById[node.Id] = node.ParentId;
            if (node.ParentId is Guid pid)
            {
                if (!childrenByParent.TryGetValue(pid, out var list))
                {
                    list = [];
                    childrenByParent[pid] = list;
                }

                list.Add(node.Id);
            }
        }

        var descendants = new HashSet<Guid>();
        var queue = new Queue<Guid>();
        queue.Enqueue(targetId);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (!childrenByParent.TryGetValue(current, out var children))
            {
                continue;
            }

            foreach (var childId in children)
            {
                if (childId != targetId && descendants.Add(childId))
                {
                    queue.Enqueue(childId);
                }
            }
        }

        var ancestors = new HashSet<Guid>();
        var visited = new HashSet<Guid> { targetId };
        var cursor = parentById.GetValueOrDefault(targetId);
        while (cursor is Guid parentGuid && visited.Add(parentGuid))
        {
            ancestors.Add(parentGuid);
            cursor = parentById.GetValueOrDefault(parentGuid);
        }

        return (descendants, ancestors);
    }

    private static HopForm? ParseHopForm(string? rawForm) => BrewSessionHopForm.Parse(rawForm);

    private static ExtractBasis? ParseExtractBasis(string? rawBasis) =>
        rawBasis switch
        {
            "AsIs" => ExtractBasis.AsIs,
            "DryBasis" => ExtractBasis.DryBasis,
            _ => null,
        };

    internal sealed record SameCanonicalEvaluation(
        InventoryMatchSelectionOutcome SelectionOutcome,
        Guid? RecommendedPackageId,
        bool RequiresReservationConfirmation,
        bool HasDifferingSameCanonicalProperties,
        decimal UsablePhysicalAmount,
        decimal ReservedAmount,
        decimal FreeUsableAmount,
        IReadOnlyList<InventoryPackageMatchCandidate> UsablePackages,
        IReadOnlyList<InventoryPackageMatchCandidate> ExpiredPackages,
        IReadOnlyList<string> Warnings
    );

    private sealed record PackagePropertySignature(
        string? ManufacturerName,
        string? CountryOfOrigin,
        string? Form,
        int? CropYear,
        decimal? AlphaAcidPercent,
        decimal? ColorEbc,
        decimal? ExtractPercent,
        string? ExtractBasis,
        decimal? MoisturePercent,
        decimal? ConcentrationPercent,
        string? ConcentrationBasis,
        decimal? DensityGPerMl,
        string? GrainState
    );
}
