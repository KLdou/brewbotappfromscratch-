using System.Globalization;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Recipes;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Recipes;

namespace BrewBotApp.Application.BrewSessions;

public static class BrewSessionActualForecastCalculator
{
    public static BrewSessionActualForecast Compute(
        BrewSessionForecastSourceContext source,
        BrewSessionActualForecastQuery query,
        IBrewRecipeAndBatchCalculator recipeCalculator,
        IBrewMeasurementCorrectionService? measurementCorrectionService = null
    )
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(recipeCalculator);

        var plannedTargets = new BrewSessionPlannedTargetsSummary(
            source.TargetVolumeMl,
            source.TargetVolumeBasis,
            source.TargetOgBrix,
            source.TargetFgBrix,
            source.TargetIbu,
            source.TargetColorEbc,
            source.TargetAbvPercent,
            source.PlanEfficiencyPercent,
            source.PlanEfficiencyBasis
        );

        var effectiveEff = query.EfficiencyPercentOverride ?? source.PlanEfficiencyPercent ?? 72m;
        var effBasisRaw =
            query.EfficiencyBasisOverride ?? source.PlanEfficiencyBasis ?? "IntoFermenter";
        var effSource =
            query.EfficiencyPercentOverride.HasValue ? "ExplicitOverride"
            : source.PlanEfficiencyPercent.HasValue ? "BrewPlanSnapshot"
            : "DefaultAssumption";
        var effBasisEnum = string.Equals(effBasisRaw, "MashExtraction", StringComparison.Ordinal)
            ? EfficiencyBasis.MashExtraction
            : EfficiencyBasis.IntoFermenter;
        var effAssumptionSource = effSource switch
        {
            "ExplicitOverride" => AssumptionSource.ExplicitInput,
            "BrewPlanSnapshot" => AssumptionSource.ExplicitInput,
            _ => AssumptionSource.PolicyDefault,
        };

        var ibuMethodStr = string.IsNullOrWhiteSpace(query.IbuMethod)
            ? "Tinseth"
            : query.IbuMethod!;
        var ibuMethodEnum = string.Equals(ibuMethodStr, "Rager", StringComparison.Ordinal)
            ? IbuMethod.Rager
            : IbuMethod.Tinseth;
        var kettleLossMl = query.KettleLossMlOverride ?? source.PlanKettleLossMl;
        var kettleLossSource =
            query.KettleLossMlOverride.HasValue ? "ExplicitInput"
            : source.PlanKettleLossMl.HasValue ? "BrewPlanSnapshot"
            : null;
        var isMashExtractionMissingLoss =
            effBasisEnum == EfficiencyBasis.MashExtraction && !kettleLossMl.HasValue;

        var assumptions = new List<BrewSessionForecastAssumption>();
        var diagnostics = new List<string>();
        var excludedIds = new List<Guid>();
        var excludedIdSet = new HashSet<Guid>();

        if (source.MeasurementDiagnostics is { Count: > 0 })
        {
            foreach (var diag in source.MeasurementDiagnostics)
            {
                if (!string.IsNullOrWhiteSpace(diag))
                {
                    diagnostics.Add(diag);
                }
            }
        }

        if (source.Usages.Count == 0)
        {
            diagnostics.Add("NoActualIngredients");
            return new BrewSessionActualForecast(
                source.BrewSessionId,
                source.Status,
                source.BrewPlanId,
                source.PlanRevisionId,
                source.FrozenPlanNameSnapshot,
                plannedTargets,
                0,
                0,
                0,
                effectiveEff,
                effBasisRaw,
                effSource,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                ibuMethodStr,
                false,
                assumptions,
                diagnostics.Distinct(StringComparer.Ordinal).ToArray(),
                excludedIds
            );
        }

        var normalizedTargetIntoFermenterMl = NormalizeTargetVolumeToIntoFermenter(
            source.TargetVolumeMl,
            source.TargetVolumeBasis,
            kettleLossMl,
            kettleLossSource,
            assumptions,
            diagnostics
        );

        var fermentables = new List<FermentableInput>();
        var pendingRefAssumptions = new List<PendingReferenceAssumptions>();
        var hops = new List<HopAdditionInput>();
        var actualUsageIds = new HashSet<Guid>(source.Usages.Count);
        var hasRelevantHops = false;
        var hasConfirmedGravityDependentHop = false;
        var hasSurvivingGravityDependentHop = false;
        var isBitternessIncomplete = false;
        var allUsagesAreColdSideHops = source.Usages.Count > 0;
        var hasUnknownExtractContribution = false;

        foreach (var usage in source.Usages)
        {
            actualUsageIds.Add(usage.UsageId);
            var effectiveKind = ResolveEffectiveFermentableKind(usage);
            if (
                string.Equals(effectiveKind, "Malt", StringComparison.Ordinal)
                || (
                    string.Equals(effectiveKind, "Adjunct", StringComparison.Ordinal)
                    && (
                        usage.ExtractPercent.HasValue
                        || usage.ReferenceExtractPercent.HasValue
                        || usage.ColorEbc.HasValue
                        || usage.ReferenceColorEbc.HasValue
                    )
                )
            )
            {
                allUsagesAreColdSideHops = false;

                // Observed lot extract + basis are a pair; never mix basis from another source.
                decimal? extract;
                string? extractBasisRaw;
                var usedReferenceExtract = false;
                if (usage.ExtractPercent.HasValue)
                {
                    extract = usage.ExtractPercent;
                    extractBasisRaw = usage.ExtractBasis;
                }
                else
                {
                    extract = usage.ReferenceExtractPercent;
                    extractBasisRaw = usage.ReferenceExtractBasis;
                    usedReferenceExtract = usage.ReferenceExtractPercent.HasValue;
                }

                var extractBasisEnum = MapExtractBasis(extractBasisRaw);

                var massG = TryResolveMassG(usage);
                if (!massG.HasValue || massG.Value <= 0m)
                {
                    // A verified 0% AsIs pair contributes 0 g extract regardless of positive density.
                    var isVerifiedZeroExtract =
                        extract == 0m && extractBasisEnum == ExtractBasis.AsIs;
                    if (!isVerifiedZeroExtract)
                    {
                        hasUnknownExtractContribution = true;
                    }

                    diagnostics.Add($"MissingFermentableMass:{usage.UsageId}");
                    AddUniqueId(excludedIds, excludedIdSet, usage.UsageId);
                    continue;
                }

                var effectiveCanonicalId =
                    usage.CurrentCanonicalIngredientId ?? usage.CanonicalAtUseId;

                // DryBasis needs moisture in [0, 100): prefer observed lot moisture (including 0);
                // never silently substitute reference moisture over observed unusable values (e.g. 100)
                // and never guess 0. Non-DryBasis (e.g. AsIs) does not depend on moisture.
                decimal? moisture = null;
                var usedReferenceMoisture = false;
                if (extractBasisEnum == ExtractBasis.DryBasis)
                {
                    if (usage.MoisturePercent.HasValue)
                    {
                        if (IsUsableDryBasisMoisture(usage.MoisturePercent.Value))
                        {
                            moisture = usage.MoisturePercent.Value;
                        }
                    }
                    else if (
                        usage.ReferenceMoisturePercent.HasValue
                        && IsUsableDryBasisMoisture(usage.ReferenceMoisturePercent.Value)
                    )
                    {
                        moisture = usage.ReferenceMoisturePercent.Value;
                        usedReferenceMoisture = true;
                    }
                }

                // Color is resolved independently; lot color 0 is known and preserved.
                var color = usage.ColorEbc;
                var usedReferenceColor = false;
                if (!color.HasValue && usage.ReferenceColorEbc.HasValue)
                {
                    color = usage.ReferenceColorEbc;
                    usedReferenceColor = true;
                }

                if (usedReferenceExtract || usedReferenceMoisture || usedReferenceColor)
                {
                    var provenance = FormatReferenceProvenance(usage, effectiveCanonicalId);
                    BrewSessionForecastAssumption? extractAssumption = null;
                    if (usedReferenceExtract)
                    {
                        var extractValue = string.IsNullOrEmpty(extractBasisRaw)
                            ? string.Create(
                                CultureInfo.InvariantCulture,
                                $"{extract!.Value:0.######}%"
                            )
                            : string.Create(
                                CultureInfo.InvariantCulture,
                                $"{extract!.Value:0.######}% ({extractBasisRaw})"
                            );
                        extractAssumption = new BrewSessionForecastAssumption(
                            $"Extract:{usage.UsageId}",
                            extractValue,
                            "CanonicalReference",
                            provenance
                        );
                    }

                    BrewSessionForecastAssumption? moistureAssumption = null;
                    if (usedReferenceMoisture)
                    {
                        moistureAssumption = new BrewSessionForecastAssumption(
                            $"Moisture:{usage.UsageId}",
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"{moisture!.Value:0.######}%"
                            ),
                            "CanonicalReference",
                            provenance
                        );
                    }

                    BrewSessionForecastAssumption? colorAssumption = null;
                    if (usedReferenceColor)
                    {
                        colorAssumption = new BrewSessionForecastAssumption(
                            $"Color:{usage.UsageId}",
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"{color!.Value:0.######} EBC"
                            ),
                            "CanonicalReference",
                            provenance
                        );
                    }

                    pendingRefAssumptions.Add(
                        new PendingReferenceAssumptions(
                            usage.UsageId,
                            extractAssumption,
                            moistureAssumption,
                            colorAssumption
                        )
                    );
                }

                fermentables.Add(
                    new FermentableInput(
                        usage.UsageId.ToString("D"),
                        usage.OriginalName,
                        massG.Value,
                        extract,
                        extractBasisEnum,
                        moisture,
                        color,
                        AffectedByMashEfficiency: string.Equals(
                            effectiveKind,
                            "Malt",
                            StringComparison.Ordinal
                        ) || string.Equals(usage.PlanStage, "Mash", StringComparison.Ordinal)
                    )
                );
            }
            else if (string.Equals(usage.IngredientKind, "Hop", StringComparison.Ordinal))
            {
                if (
                    string.Equals(usage.PlanStage, "Fermentation", StringComparison.Ordinal)
                    || string.Equals(usage.PlanStage, "Packaging", StringComparison.Ordinal)
                )
                {
                    continue;
                }

                allUsagesAreColdSideHops = false;
                var isBoil = string.Equals(usage.PlanStage, "Boil", StringComparison.Ordinal);
                var isWhirlpool = string.Equals(
                    usage.PlanStage,
                    "Whirlpool",
                    StringComparison.Ordinal
                );
                if (!isBoil && !isWhirlpool)
                {
                    hasRelevantHops = true;
                    isBitternessIncomplete = true;
                    diagnostics.Add($"UnresolvedHopStage:{usage.UsageId}");
                    AddUniqueId(excludedIds, excludedIdSet, usage.UsageId);
                    continue;
                }

                hasRelevantHops = true;
                var massG = TryResolveMassG(usage);
                if (!massG.HasValue || massG.Value <= 0m)
                {
                    isBitternessIncomplete = true;
                    diagnostics.Add($"MissingHopMass:{usage.UsageId}");
                    AddUniqueId(excludedIds, excludedIdSet, usage.UsageId);
                    continue;
                }

                if (!usage.AlphaAcidPercent.HasValue)
                {
                    isBitternessIncomplete = true;
                    diagnostics.Add($"UnknownHopAlphaAcid:{usage.UsageId}");
                }

                var resolvedSeconds = ResolveBoilDurationSeconds(usage);
                if (isWhirlpool)
                {
                    if (resolvedSeconds is not > 0)
                    {
                        isBitternessIncomplete = true;
                        diagnostics.Add($"MissingHopTiming:{usage.UsageId}");
                        AddUniqueId(excludedIds, excludedIdSet, usage.UsageId);
                        continue;
                    }

                    hasConfirmedGravityDependentHop = true;

                    var wpValue = usage.PlannedWhirlpoolTemperatureC.HasValue
                        ? string.Create(
                            CultureInfo.InvariantCulture,
                            $"Whirlpool {resolvedSeconds.Value} s at {usage.PlannedWhirlpoolTemperatureC.Value:0.############################} C"
                        )
                        : string.Create(
                            CultureInfo.InvariantCulture,
                            $"Whirlpool {resolvedSeconds.Value} s"
                        );
                    assumptions.Add(
                        new BrewSessionForecastAssumption(
                            $"HopTiming:{usage.UsageId}",
                            wpValue,
                            "BrewPlanSnapshot",
                            $"Planned whirlpool timing for {usage.OriginalName}; not measured actual timing"
                        )
                    );

                    if (!usage.PlannedWhirlpoolTemperatureC.HasValue)
                    {
                        isBitternessIncomplete = true;
                        diagnostics.Add(DiagnosticCodes.MissingWhirlpoolTemperature);
                        AddUniqueId(excludedIds, excludedIdSet, usage.UsageId);
                    }
                    else if (
                        usage.PlannedWhirlpoolTemperatureC.Value < minWhirlpoolTemperatureC
                        || usage.PlannedWhirlpoolTemperatureC.Value > maxWhirlpoolTemperatureC
                    )
                    {
                        isBitternessIncomplete = true;
                        diagnostics.Add(DiagnosticCodes.OutOfRangeTemperature);
                        AddUniqueId(excludedIds, excludedIdSet, usage.UsageId);
                        continue;
                    }

                    hasSurvivingGravityDependentHop = true;
                    hops.Add(
                        new HopAdditionInput(
                            usage.UsageId.ToString("D"),
                            usage.OriginalName,
                            massG.Value,
                            usage.AlphaAcidPercent,
                            TimeSpan.Zero,
                            ParseHopForm(usage.Form),
                            WhirlpoolTime: TimeSpan.FromSeconds(resolvedSeconds.Value),
                            WhirlpoolTemperatureC: usage.PlannedWhirlpoolTemperatureC
                        )
                    );
                }
                else
                {
                    if (!resolvedSeconds.HasValue)
                    {
                        isBitternessIncomplete = true;
                        diagnostics.Add($"MissingHopTiming:{usage.UsageId}");
                        AddUniqueId(excludedIds, excludedIdSet, usage.UsageId);
                        continue;
                    }

                    if (resolvedSeconds.Value > 0)
                    {
                        hasConfirmedGravityDependentHop = true;
                        hasSurvivingGravityDependentHop = true;
                    }

                    assumptions.Add(
                        new BrewSessionForecastAssumption(
                            $"HopTiming:{usage.UsageId}",
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"Boil {resolvedSeconds.Value} s"
                            ),
                            "BrewPlanSnapshot",
                            $"Planned boil duration for {usage.OriginalName}; not measured actual timing"
                        )
                    );

                    hops.Add(
                        new HopAdditionInput(
                            usage.UsageId.ToString("D"),
                            usage.OriginalName,
                            massG.Value,
                            usage.AlphaAcidPercent,
                            TimeSpan.FromSeconds(resolvedSeconds.Value),
                            ParseHopForm(usage.Form)
                        )
                    );
                }
            }
            else
            {
                allUsagesAreColdSideHops = false;
                var isKnownNonHop =
                    effectiveKind is not null && knownNonHopIngredientKinds.Contains(effectiveKind);
                var isExplicitColdSide =
                    string.Equals(usage.PlanStage, "Fermentation", StringComparison.Ordinal)
                    || string.Equals(usage.PlanStage, "Packaging", StringComparison.Ordinal);
                if (!isKnownNonHop && !isExplicitColdSide)
                {
                    isBitternessIncomplete = true;
                    diagnostics.Add($"UnknownIngredientKind:{usage.UsageId}");
                    AddUniqueId(excludedIds, excludedIdSet, usage.UsageId);
                }
            }
        }

        decimal? predictedIntoFermenterMl = null;
        decimal? predictedPostBoilMl = null;
        decimal? volumeDeltaMl = null;
        decimal? targetOgSg = null;
        decimal? targetOgBrix = null;
        decimal? ogAtOrigSg = null;
        decimal? ogAtOrigBrix = null;
        var batchExtractEvaluated = false;
        var batchExtractExcludedIds = new HashSet<Guid>();

        if (fermentables.Count > 0)
        {
            var batchRecalc = recipeCalculator.RecalculateBatchForGrainBillChange(
                new BatchRecalculationRequest(
                    ActualFermentables: fermentables,
                    TargetOgBrix: source.TargetOgBrix,
                    OriginalTargetVolumeMl: isMashExtractionMissingLoss
                        ? null
                        : normalizedTargetIntoFermenterMl,
                    EfficiencyPercent: effectiveEff,
                    EfficiencyBasis: effBasisEnum,
                    EfficiencySource: effAssumptionSource,
                    KettleLossMl: kettleLossMl
                )
            );

            AppendAssumptions(
                batchRecalc.Assumptions,
                assumptions,
                skipParameterName: isMashExtractionMissingLoss ? "MashExtractionVolumeBasis" : null
            );
            AppendDiagnosticCodes(batchRecalc.Errors, diagnostics);
            AppendDiagnosticCodes(batchRecalc.MissingInputs, diagnostics);
            AppendDiagnosticCodes(batchRecalc.Warnings, diagnostics);

            if (batchRecalc.Data is { } recalcData)
            {
                batchExtractEvaluated = true;
                predictedPostBoilMl = GetKnownMetric(recalcData.PredictedPostBoilMl);
                targetOgSg = GetKnownMetric(recalcData.TargetOgSg);
                targetOgBrix = GetKnownMetric(recalcData.TargetOgBrix);

                // Without loss shared batch aliases post-boil volume to fermenter volume.
                if (!isMashExtractionMissingLoss)
                {
                    predictedIntoFermenterMl = GetKnownMetric(recalcData.PredictedIntoFermenterMl);
                    volumeDeltaMl = GetKnownMetric(recalcData.VolumeDeltaMl);
                    ogAtOrigSg = GetKnownMetric(recalcData.OgAtOriginalVolumeSg);
                    ogAtOrigBrix = GetKnownMetric(recalcData.OgAtOriginalVolumeBrix);
                }

                foreach (var exId in recalcData.ExcludedFermentableIds)
                {
                    if (Guid.TryParse(exId, out var parsed) && actualUsageIds.Contains(parsed))
                    {
                        batchExtractExcludedIds.Add(parsed);
                        AddUniqueId(excludedIds, excludedIdSet, parsed);
                    }
                }
            }
        }

        if (isMashExtractionMissingLoss)
        {
            diagnostics.Add("MashExtractionRequiresKettleLossForFermenterVolume");
        }

        var summaryVolumeMl =
            hasUnknownExtractContribution ? normalizedTargetIntoFermenterMl
            : predictedIntoFermenterMl is > 0m ? predictedIntoFermenterMl
            : normalizedTargetIntoFermenterMl;
        decimal? predictedFgSg = null;
        decimal? predictedFgBrix = null;
        decimal? predictedAbv = null;
        decimal? predictedColor = null;
        decimal? predictedIbu = null;
        var summaryExtractEvaluated = false;
        var summaryExtractExcludedIds = new HashSet<Guid>();
        var summaryColorEvaluated = false;
        var summaryColorExcludedIds = new HashSet<Guid>();

        if (fermentables.Count > 0 || hops.Count > 0 || hasRelevantHops)
        {
            if (!isMashExtractionMissingLoss && summaryVolumeMl is > 0m)
            {
                var hasCalculationInputs = fermentables.Count > 0 || hops.Count > 0;
                if (hasCalculationInputs && hasUnknownExtractContribution && hasRelevantHops)
                {
                    assumptions.Add(
                        new BrewSessionForecastAssumption(
                            "BitternessVolumeMl",
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"{summaryVolumeMl.Value:0.######} ml"
                            ),
                            "BrewPlanSnapshot",
                            "Used normalized plan target volume because fermentable extract contribution is incomplete."
                        )
                    );
                }

                var effectiveAttenuation =
                    query.YeastApparentAttenuationPercent ?? source.YeastApparentAttenuationPercent;
                var recordedAttenuationAssumption = effectiveAttenuation.HasValue;

                var resolvedInputs = ResolvePreBoilInputs(
                    query,
                    source,
                    measurementCorrectionService,
                    diagnostics
                );

                if (hasCalculationInputs)
                {
                    AppendAppliedInputAssumptions(
                        query,
                        source,
                        resolvedInputs,
                        hasUnknownExtractContribution,
                        assumptions
                    );
                }

                if (fermentables.Count > 0)
                {
                    var summaryRequest = new RecipeSummaryRequest(
                        TargetVolumeMl: summaryVolumeMl.Value,
                        Fermentables: fermentables,
                        HopAdditions: hops,
                        EfficiencyPercent: effectiveEff,
                        EfficiencyBasis: effBasisEnum,
                        EfficiencySource: effAssumptionSource,
                        KettleLossMl: kettleLossMl,
                        BoilGravitySg: resolvedInputs.BoilGravitySg,
                        BoilGravityBrix: resolvedInputs.BoilGravityBrix,
                        PreBoilVolumeMl: hasUnknownExtractContribution
                            ? null
                            : resolvedInputs.PreBoilVolumeMl,
                        YeastApparentAttenuationPercent: effectiveAttenuation,
                        IbuMethod: ibuMethodEnum
                    );
                    var summary = recipeCalculator.CalculateRecipeSummary(summaryRequest);

                    if (ShouldRetryWithoutDerivedBoilGravity(summary, summaryRequest))
                    {
                        AppendDiagnosticCodes(summary.Errors, diagnostics);
                        AppendDiagnosticCodes(summary.MissingInputs, diagnostics);
                        AppendDiagnosticCodes(summary.Warnings, diagnostics);
                        summary = recipeCalculator.CalculateRecipeSummary(
                            summaryRequest with
                            {
                                PreBoilVolumeMl = null,
                            }
                        );
                    }

                    AppendAssumptions(
                        summary.Assumptions,
                        assumptions,
                        skipParameterName: recordedAttenuationAssumption
                            ? "YeastApparentAttenuationPercent"
                            : null
                    );
                    AppendDiagnosticCodes(summary.Errors, diagnostics);
                    AppendDiagnosticCodes(summary.MissingInputs, diagnostics);
                    AppendDiagnosticCodes(summary.Warnings, diagnostics);

                    if (!hasSurvivingGravityDependentHop && hasConfirmedGravityDependentHop)
                    {
                        var hasDirectGravity =
                            resolvedInputs.BoilGravitySg.HasValue
                            || resolvedInputs.BoilGravityBrix.HasValue;
                        var hasDerivableGravity =
                            !hasUnknownExtractContribution
                            && resolvedInputs.PreBoilVolumeMl is > 0m
                            && summary.Data?.OriginalGravity?.TotalExtractG.Status
                                == MetricStatus.Calculated;
                        if (!hasDirectGravity && !hasDerivableGravity)
                        {
                            diagnostics.Add(DiagnosticCodes.MissingBoilGravity);
                        }
                    }

                    if (summary.Data is { } summaryData)
                    {
                        if (summaryData.OriginalGravity is { } ogData)
                        {
                            summaryExtractEvaluated = true;
                            CollectUsageIds(
                                ogData.ExcludedFermentableIds,
                                actualUsageIds,
                                summaryExtractExcludedIds
                            );
                        }

                        if (summaryData.Color is { } colorData)
                        {
                            summaryColorEvaluated = true;
                            CollectUsageIds(
                                colorData.ExcludedFermentableIds,
                                actualUsageIds,
                                summaryColorExcludedIds
                            );
                            predictedColor = GetKnownMetric(colorData.Ebc);
                        }

                        predictedIbu = ApplyBitternessResult(
                            summaryData.Bitterness,
                            actualUsageIds,
                            excludedIds,
                            excludedIdSet,
                            hasRelevantHops,
                            ref isBitternessIncomplete
                        );

                        var hasCalculatedOriginalGravity =
                            !hasUnknownExtractContribution
                            && summaryData.OriginalGravity?.OriginalGravitySg.Status
                                == MetricStatus.Calculated;
                        if (
                            hasCalculatedOriginalGravity
                            && summaryData.FermentationAndAlcohol is { } fa
                        )
                        {
                            predictedFgSg = GetKnownMetric(fa.PredictedFinalGravitySg);
                            predictedFgBrix = GetKnownMetric(fa.PredictedFinalGravityBrix);
                            predictedAbv = GetKnownMetric(fa.AbvPercent);
                        }
                    }
                    else
                    {
                        var colorResult = recipeCalculator.CalculateColor(
                            new ColorRequest(summaryVolumeMl.Value, fermentables)
                        );
                        AppendAssumptions(
                            colorResult.Assumptions,
                            assumptions,
                            avoidDuplicates: true
                        );
                        AppendDiagnosticCodes(colorResult.Errors, diagnostics);
                        AppendDiagnosticCodes(colorResult.MissingInputs, diagnostics);
                        AppendDiagnosticCodes(colorResult.Warnings, diagnostics);

                        if (colorResult.Data is { } colorData)
                        {
                            summaryColorEvaluated = true;
                            CollectUsageIds(
                                colorData.ExcludedFermentableIds,
                                actualUsageIds,
                                summaryColorExcludedIds
                            );
                            predictedColor = GetKnownMetric(colorData.Ebc);
                        }

                        if (hops.Count > 0)
                        {
                            var bitternessResult = recipeCalculator.CalculateBitterness(
                                new BitternessRequest(
                                    BatchVolumeMl: summaryVolumeMl.Value,
                                    HopAdditions: hops,
                                    BoilGravitySg: resolvedInputs.BoilGravitySg,
                                    BoilGravityBrix: resolvedInputs.BoilGravityBrix,
                                    IbuMethod: ibuMethodEnum
                                )
                            );
                            AppendAssumptions(
                                bitternessResult.Assumptions,
                                assumptions,
                                avoidDuplicates: true
                            );
                            AppendDiagnosticCodes(bitternessResult.Errors, diagnostics);
                            AppendDiagnosticCodes(bitternessResult.MissingInputs, diagnostics);
                            AppendDiagnosticCodes(bitternessResult.Warnings, diagnostics);

                            predictedIbu = ApplyBitternessResult(
                                bitternessResult.Data,
                                actualUsageIds,
                                excludedIds,
                                excludedIdSet,
                                hasRelevantHops,
                                ref isBitternessIncomplete
                            );
                        }
                        else if (hasRelevantHops)
                        {
                            isBitternessIncomplete = true;
                        }
                    }
                }
                else if (hops.Count > 0)
                {
                    var bitternessResult = recipeCalculator.CalculateBitterness(
                        new BitternessRequest(
                            BatchVolumeMl: summaryVolumeMl.Value,
                            HopAdditions: hops,
                            BoilGravitySg: resolvedInputs.BoilGravitySg,
                            BoilGravityBrix: resolvedInputs.BoilGravityBrix,
                            IbuMethod: ibuMethodEnum
                        )
                    );

                    AppendAssumptions(bitternessResult.Assumptions, assumptions);
                    AppendDiagnosticCodes(bitternessResult.Errors, diagnostics);
                    AppendDiagnosticCodes(bitternessResult.MissingInputs, diagnostics);
                    AppendDiagnosticCodes(bitternessResult.Warnings, diagnostics);

                    if (
                        !hasSurvivingGravityDependentHop
                        && hasConfirmedGravityDependentHop
                        && !resolvedInputs.BoilGravitySg.HasValue
                        && !resolvedInputs.BoilGravityBrix.HasValue
                    )
                    {
                        diagnostics.Add(DiagnosticCodes.MissingBoilGravity);
                    }

                    predictedIbu = ApplyBitternessResult(
                        bitternessResult.Data,
                        actualUsageIds,
                        excludedIds,
                        excludedIdSet,
                        hasRelevantHops,
                        ref isBitternessIncomplete
                    );
                }
                else if (
                    hasConfirmedGravityDependentHop
                    && !resolvedInputs.BoilGravitySg.HasValue
                    && !resolvedInputs.BoilGravityBrix.HasValue
                )
                {
                    diagnostics.Add(DiagnosticCodes.MissingBoilGravity);
                }
            }
            else
            {
                if (hasRelevantHops)
                {
                    isBitternessIncomplete = true;
                }

                if (!isMashExtractionMissingLoss)
                {
                    diagnostics.Add("SummaryVolumeUnavailable");
                }
            }
        }
        else if (
            allUsagesAreColdSideHops
            && !isMashExtractionMissingLoss
            && summaryVolumeMl is > 0m
        )
        {
            predictedIbu = 0m;
        }

        foreach (var pending in pendingRefAssumptions)
        {
            var extractUsed =
                (batchExtractEvaluated && !batchExtractExcludedIds.Contains(pending.UsageId))
                || (
                    summaryExtractEvaluated && !summaryExtractExcludedIds.Contains(pending.UsageId)
                );
            if (extractUsed)
            {
                if (pending.ExtractAssumption is not null)
                {
                    assumptions.Add(pending.ExtractAssumption);
                }

                if (pending.MoistureAssumption is not null)
                {
                    assumptions.Add(pending.MoistureAssumption);
                }
            }

            var colorUsed =
                summaryColorEvaluated && !summaryColorExcludedIds.Contains(pending.UsageId);
            if (colorUsed && pending.ColorAssumption is not null)
            {
                assumptions.Add(pending.ColorAssumption);
            }
        }

        return new BrewSessionActualForecast(
            source.BrewSessionId,
            source.Status,
            source.BrewPlanId,
            source.PlanRevisionId,
            source.FrozenPlanNameSnapshot,
            plannedTargets,
            source.Usages.Count,
            fermentables.Count,
            hops.Count,
            effectiveEff,
            effBasisRaw,
            effSource,
            predictedIntoFermenterMl,
            predictedPostBoilMl,
            volumeDeltaMl,
            targetOgSg,
            targetOgBrix,
            ogAtOrigSg,
            ogAtOrigBrix,
            predictedFgSg,
            predictedFgBrix,
            predictedAbv,
            predictedColor,
            predictedIbu,
            ibuMethodStr,
            isBitternessIncomplete,
            assumptions,
            diagnostics.Distinct(StringComparer.Ordinal).ToArray(),
            excludedIds
        );
    }

    private static decimal? NormalizeTargetVolumeToIntoFermenter(
        decimal? targetVolumeMl,
        string? targetVolumeBasis,
        decimal? kettleLossMl,
        string? kettleLossSource,
        List<BrewSessionForecastAssumption> assumptions,
        List<string> diagnostics
    )
    {
        if (!targetVolumeMl.HasValue)
        {
            diagnostics.Add("TargetVolumeMissing");
            return null;
        }

        if (targetVolumeMl.Value <= 0m)
        {
            diagnostics.Add("TargetVolumeNotPositive");
            return null;
        }

        if (string.Equals(targetVolumeBasis, "IntoFermenter", StringComparison.Ordinal))
        {
            return targetVolumeMl.Value;
        }

        if (string.Equals(targetVolumeBasis, "PostBoil", StringComparison.Ordinal))
        {
            if (!kettleLossMl.HasValue)
            {
                diagnostics.Add("TargetVolumeConversionRequiresKettleLoss");
                return null;
            }

            if (kettleLossMl.Value < 0m)
            {
                diagnostics.Add("TargetVolumeInvalidKettleLoss");
                return null;
            }

            if (kettleLossMl.Value >= targetVolumeMl.Value)
            {
                diagnostics.Add("TargetVolumeNotPositiveAfterLoss");
                return null;
            }

            var converted = targetVolumeMl.Value - kettleLossMl.Value;
            assumptions.Add(
                new BrewSessionForecastAssumption(
                    "TargetVolumeNormalizedToIntoFermenter",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Converted {targetVolumeMl.Value:0.############################} ml PostBoil to {converted:0.############################} ml IntoFermenter by subtracting {kettleLossMl.Value:0.############################} ml KettleLossMl."
                    ),
                    kettleLossSource ?? "Unknown",
                    $"PostBoil -> IntoFermenter ({kettleLossSource})"
                )
            );
            return converted;
        }

        diagnostics.Add(
            string.IsNullOrWhiteSpace(targetVolumeBasis)
                ? "TargetVolumeBasisMissing"
                : $"TargetVolumeBasisConversionUnavailable:{targetVolumeBasis}"
        );
        return null;
    }

    private static void AddUniqueId(List<Guid> ids, HashSet<Guid> idSet, Guid id)
    {
        if (idSet.Add(id))
        {
            ids.Add(id);
        }
    }

    private static void CollectUsageIds(
        IReadOnlyList<string> excludedIds,
        HashSet<Guid> actualUsageIds,
        HashSet<Guid> target
    )
    {
        foreach (var exId in excludedIds)
        {
            if (Guid.TryParse(exId, out var parsed) && actualUsageIds.Contains(parsed))
            {
                target.Add(parsed);
            }
        }
    }

    private static bool IsUsableDryBasisMoisture(decimal moisturePercent) =>
        moisturePercent >= 0m && moisturePercent < 100m;

    private sealed record PendingReferenceAssumptions(
        Guid UsageId,
        BrewSessionForecastAssumption? ExtractAssumption,
        BrewSessionForecastAssumption? MoistureAssumption,
        BrewSessionForecastAssumption? ColorAssumption
    );

    private const decimal minBoilGravitySg = 0.980m;
    private const decimal maxBoilGravitySg = 1.250m;
    private const decimal minBoilGravityBrix = -5m;
    private const decimal maxBoilGravityBrix = 50m;
    private const decimal minPreBoilVolumeMl = 0.000001m;
    private const decimal maxPreBoilVolumeMl = 999_999_999_999.999999m;
    private const decimal minWhirlpoolTemperatureC = 0m;
    private const decimal maxWhirlpoolTemperatureC = 100m;

    private static readonly HashSet<string> knownNonHopIngredientKinds = new(StringComparer.Ordinal)
    {
        "Malt",
        "Yeast",
        "WaterAddition",
        "Adjunct",
        "FiningOrProcessingAid",
        "Other",
    };

    private sealed record ResolvedPreBoilInputs(
        decimal? BoilGravitySg,
        decimal? BoilGravityBrix,
        decimal? PreBoilVolumeMl,
        BrewSessionForecastAssumption? SelectedGravityAssumption,
        BrewSessionForecastAssumption? SelectedVolumeAssumption,
        bool GravityFromExplicit,
        bool GravityFromSelectedMeasurement
    );

    private static ResolvedPreBoilInputs ResolvePreBoilInputs(
        BrewSessionActualForecastQuery query,
        BrewSessionForecastSourceContext source,
        IBrewMeasurementCorrectionService? correctionService,
        List<string> diagnostics
    )
    {
        if (query.BoilGravitySg.HasValue || query.BoilGravityBrix.HasValue)
        {
            return new ResolvedPreBoilInputs(
                query.BoilGravitySg,
                query.BoilGravityBrix,
                query.PreBoilVolumeMl,
                SelectedGravityAssumption: null,
                SelectedVolumeAssumption: null,
                GravityFromExplicit: true,
                GravityFromSelectedMeasurement: false
            );
        }

        decimal? selectedGravSg = null;
        decimal? selectedGravBrix = null;
        BrewSessionForecastAssumption? selectedGravAssumption = null;

        if (source.SelectedPreBoilGravity is { } selectedGrav)
        {
            if (
                TryResolveSelectedGravity(
                    selectedGrav,
                    correctionService,
                    diagnostics,
                    out selectedGravSg,
                    out selectedGravBrix,
                    out selectedGravAssumption
                )
            )
            {
                return new ResolvedPreBoilInputs(
                    selectedGravSg,
                    selectedGravBrix,
                    query.PreBoilVolumeMl,
                    selectedGravAssumption,
                    SelectedVolumeAssumption: null,
                    GravityFromExplicit: false,
                    GravityFromSelectedMeasurement: true
                );
            }
        }

        if (query.PreBoilVolumeMl.HasValue)
        {
            return new ResolvedPreBoilInputs(
                BoilGravitySg: null,
                BoilGravityBrix: null,
                PreBoilVolumeMl: query.PreBoilVolumeMl.Value,
                SelectedGravityAssumption: null,
                SelectedVolumeAssumption: null,
                GravityFromExplicit: false,
                GravityFromSelectedMeasurement: false
            );
        }

        if (
            source.SelectedPreBoilVolume is { } selectedVol
            && TryResolveSelectedVolume(
                selectedVol,
                correctionService,
                diagnostics,
                out var resolvedVolumeMl,
                out var selectedVolAssumption
            )
        )
        {
            return new ResolvedPreBoilInputs(
                BoilGravitySg: null,
                BoilGravityBrix: null,
                PreBoilVolumeMl: resolvedVolumeMl,
                SelectedGravityAssumption: null,
                SelectedVolumeAssumption: selectedVolAssumption,
                GravityFromExplicit: false,
                GravityFromSelectedMeasurement: false
            );
        }

        return new ResolvedPreBoilInputs(
            BoilGravitySg: null,
            BoilGravityBrix: null,
            PreBoilVolumeMl: null,
            SelectedGravityAssumption: null,
            SelectedVolumeAssumption: null,
            GravityFromExplicit: false,
            GravityFromSelectedMeasurement: false
        );
    }

    private static bool TryResolveSelectedGravity(
        BrewSessionForecastMeasurement selected,
        IBrewMeasurementCorrectionService? correctionService,
        List<string> diagnostics,
        out decimal? gravitySg,
        out decimal? gravityBrix,
        out BrewSessionForecastAssumption? assumption
    )
    {
        gravitySg = null;
        gravityBrix = null;
        assumption = null;

        if (!ValidateSelectedMeasurement(selected, "PreBoilGravity", diagnostics))
        {
            return false;
        }

        if (correctionService is null)
        {
            diagnostics.Add("SelectedMeasurementCorrectionServiceUnavailable:PreBoilGravity");
            return false;
        }

        var outcome = correctionService.ComputeCorrection(selected.Input, selectedOg: null);
        if (
            outcome is null
            || outcome.MeasurementRevisionId != selected.RevisionId
            || !string.Equals(outcome.State, "Calculated", StringComparison.Ordinal)
            || !outcome.CorrectedValue.HasValue
        )
        {
            diagnostics.Add("SelectedMeasurementCorrectionUnavailable:PreBoilGravity");
            if (!string.IsNullOrWhiteSpace(outcome?.UnavailableReason))
            {
                diagnostics.Add(
                    $"SelectedMeasurementCorrectionReason:PreBoilGravity:{outcome.UnavailableReason}"
                );
            }

            return false;
        }

        var correctedValue = outcome.CorrectedValue.Value;
        var notes = FormatSelectedMeasurementNotes(selected, outcome);
        if (string.Equals(outcome.CorrectedUnit, "SG", StringComparison.Ordinal))
        {
            if (correctedValue < minBoilGravitySg || correctedValue > maxBoilGravitySg)
            {
                diagnostics.Add("SelectedMeasurementOutOfRange:PreBoilGravity");
                return false;
            }

            gravitySg = correctedValue;
            assumption = new BrewSessionForecastAssumption(
                "BoilGravitySg",
                string.Create(CultureInfo.InvariantCulture, $"{correctedValue:0.############} SG"),
                "SelectedMeasurement",
                notes
            );
            return true;
        }

        if (string.Equals(outcome.CorrectedUnit, "Brix", StringComparison.Ordinal))
        {
            if (correctedValue < minBoilGravityBrix || correctedValue > maxBoilGravityBrix)
            {
                diagnostics.Add("SelectedMeasurementOutOfRange:PreBoilGravity");
                return false;
            }

            gravityBrix = correctedValue;
            assumption = new BrewSessionForecastAssumption(
                "BoilGravityBrix",
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{correctedValue:0.############} °Brix"
                ),
                "SelectedMeasurement",
                notes
            );
            return true;
        }

        diagnostics.Add("SelectedMeasurementUnsupportedUnit:PreBoilGravity");
        return false;
    }

    private static bool TryResolveSelectedVolume(
        BrewSessionForecastMeasurement selected,
        IBrewMeasurementCorrectionService? correctionService,
        List<string> diagnostics,
        out decimal? volumeMl,
        out BrewSessionForecastAssumption? assumption
    )
    {
        volumeMl = null;
        assumption = null;

        if (!ValidateSelectedMeasurement(selected, "PreBoilVolume", diagnostics))
        {
            return false;
        }

        if (correctionService is null)
        {
            diagnostics.Add("SelectedMeasurementCorrectionServiceUnavailable:PreBoilVolume");
            return false;
        }

        var outcome = correctionService.ComputeCorrection(selected.Input, selectedOg: null);
        if (
            outcome is null
            || outcome.MeasurementRevisionId != selected.RevisionId
            || !string.Equals(outcome.State, "Calculated", StringComparison.Ordinal)
            || !outcome.CorrectedValue.HasValue
        )
        {
            diagnostics.Add("SelectedMeasurementCorrectionUnavailable:PreBoilVolume");
            if (!string.IsNullOrWhiteSpace(outcome?.UnavailableReason))
            {
                diagnostics.Add(
                    $"SelectedMeasurementCorrectionReason:PreBoilVolume:{outcome.UnavailableReason}"
                );
            }

            return false;
        }

        if (!string.Equals(outcome.CorrectedUnit, "ml", StringComparison.Ordinal))
        {
            diagnostics.Add("SelectedMeasurementUnsupportedUnit:PreBoilVolume");
            return false;
        }

        var rawMl = outcome.CorrectedValue.Value;
        if (rawMl < minPreBoilVolumeMl || rawMl > maxPreBoilVolumeMl)
        {
            diagnostics.Add("SelectedMeasurementOutOfRange:PreBoilVolume");
            return false;
        }

        var normalizedMl = Math.Round(rawMl, 6, MidpointRounding.AwayFromZero);
        if (normalizedMl < minPreBoilVolumeMl || normalizedMl > maxPreBoilVolumeMl)
        {
            diagnostics.Add("SelectedMeasurementOutOfRange:PreBoilVolume");
            return false;
        }

        volumeMl = normalizedMl;
        assumption = new BrewSessionForecastAssumption(
            "PreBoilVolumeMl",
            string.Create(CultureInfo.InvariantCulture, $"{normalizedMl:0.######} ml"),
            "SelectedMeasurement",
            FormatSelectedMeasurementNotes(selected, outcome)
        );
        return true;
    }

    private static bool ValidateSelectedMeasurement(
        BrewSessionForecastMeasurement selected,
        string role,
        List<string> diagnostics
    )
    {
        if (
            selected.MeasurementId == Guid.Empty
            || selected.RevisionId == Guid.Empty
            || selected.Input is null
            || selected.Input.RevisionId != selected.RevisionId
        )
        {
            diagnostics.Add($"SelectedMeasurementInvalid:{role}");
            return false;
        }

        if (
            !BrewMeasurementRoleRules.IsCompatible(
                role,
                selected.Input.Kind,
                selected.Input.Stage,
                selected.Input.FermentationContext
            )
        )
        {
            diagnostics.Add($"SelectedMeasurementIncompatible:{role}");
            return false;
        }

        return true;
    }

    private static string FormatSelectedMeasurementNotes(
        BrewSessionForecastMeasurement selected,
        BrewMeasurementCorrectionOutcome outcome
    ) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"MeasurementId={selected.MeasurementId:D}; RevisionId={selected.RevisionId:D}; Formula={outcome.FormulaKey}@{outcome.FormulaVersion}; Raw={selected.Input.RawValue:0.############################} {selected.Input.RawUnit} ({selected.Input.Method})"
        );

    private static void AppendAppliedInputAssumptions(
        BrewSessionActualForecastQuery query,
        BrewSessionForecastSourceContext source,
        ResolvedPreBoilInputs resolved,
        bool hasUnknownExtractContribution,
        List<BrewSessionForecastAssumption> assumptions
    )
    {
        var hasResolvedGravity =
            resolved.GravityFromExplicit || resolved.GravityFromSelectedMeasurement;
        var supersededGravityNote = resolved.GravityFromExplicit
            ? "Superseded by explicit boil gravity"
            : "Superseded by selected pre-boil gravity";
        const string incompleteExtractPreBoilNote =
            "Not applied to derive boil gravity because fermentable extract contribution is incomplete.";

        if (query.BoilGravitySg.HasValue)
        {
            assumptions.Add(
                new BrewSessionForecastAssumption(
                    "BoilGravitySg",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{query.BoilGravitySg.Value:0.############################} SG"
                    ),
                    "ExplicitInput",
                    query.PreBoilVolumeMl.HasValue
                        ? "Explicit boil gravity takes precedence over PreBoilVolumeMl derivation"
                        : null
                )
            );
        }

        if (query.BoilGravityBrix.HasValue)
        {
            assumptions.Add(
                new BrewSessionForecastAssumption(
                    "BoilGravityBrix",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{query.BoilGravityBrix.Value:0.############################} °Brix"
                    ),
                    "ExplicitInput",
                    query.PreBoilVolumeMl.HasValue
                        ? "Explicit boil gravity takes precedence over PreBoilVolumeMl derivation"
                        : null
                )
            );
        }

        if (resolved.SelectedGravityAssumption is not null)
        {
            assumptions.Add(resolved.SelectedGravityAssumption);
        }

        if (query.PreBoilVolumeMl.HasValue)
        {
            assumptions.Add(
                new BrewSessionForecastAssumption(
                    "PreBoilVolumeMl",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{query.PreBoilVolumeMl.Value:0.######} ml"
                    ),
                    "ExplicitInput",
                    hasResolvedGravity ? supersededGravityNote
                        : hasUnknownExtractContribution ? incompleteExtractPreBoilNote
                        : "Used to derive boil gravity from known extract when available"
                )
            );
        }
        else if (resolved.SelectedVolumeAssumption is not null)
        {
            var selectedVol = resolved.SelectedVolumeAssumption;
            if (!hasResolvedGravity && hasUnknownExtractContribution)
            {
                selectedVol = selectedVol with
                {
                    Notes = $"{selectedVol.Notes}; {incompleteExtractPreBoilNote}",
                };
            }

            assumptions.Add(selectedVol);
        }

        if (query.YeastApparentAttenuationPercent.HasValue)
        {
            assumptions.Add(
                new BrewSessionForecastAssumption(
                    "YeastApparentAttenuationPercent",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{query.YeastApparentAttenuationPercent.Value:0.######}%"
                    ),
                    "ExplicitInput",
                    source.YeastApparentAttenuationPercent.HasValue
                        ? "Overrides BrewPlanSnapshot yeast attenuation"
                        : null
                )
            );
        }
        else if (source.YeastApparentAttenuationPercent.HasValue)
        {
            assumptions.Add(
                new BrewSessionForecastAssumption(
                    "YeastApparentAttenuationPercent",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{source.YeastApparentAttenuationPercent.Value:0.######}%"
                    ),
                    "BrewPlanSnapshot"
                )
            );
        }
    }

    private static void AppendAssumptions(
        IReadOnlyList<CalculationAssumption> sourceAssumptions,
        List<BrewSessionForecastAssumption> target,
        string? skipParameterName = null,
        bool avoidDuplicates = false
    )
    {
        foreach (var assumption in sourceAssumptions)
        {
            if (
                skipParameterName is not null
                && string.Equals(
                    assumption.ParameterName,
                    skipParameterName,
                    StringComparison.Ordinal
                )
            )
            {
                continue;
            }

            var mapped = new BrewSessionForecastAssumption(
                assumption.ParameterName,
                assumption.ValueDescription,
                assumption.Source.ToString(),
                assumption.Basis
            );
            if (avoidDuplicates && target.Contains(mapped))
            {
                continue;
            }

            target.Add(mapped);
        }
    }

    private static void AppendDiagnosticCodes(
        IReadOnlyList<CalculationDiagnostic> sourceDiagnostics,
        List<string> target
    )
    {
        foreach (var diagnostic in sourceDiagnostics)
        {
            if (!string.IsNullOrWhiteSpace(diagnostic.Code))
            {
                target.Add(diagnostic.Code);
            }
        }
    }

    private static bool ShouldRetryWithoutDerivedBoilGravity(
        CalculationResult<RecipeSummaryData> summary,
        RecipeSummaryRequest request
    )
    {
        if (
            summary.Data is not null
            || request.BoilGravitySg.HasValue
            || request.BoilGravityBrix.HasValue
            || !request.PreBoilVolumeMl.HasValue
            || summary.Errors.Count == 0
        )
        {
            return false;
        }

        foreach (var error in summary.Errors)
        {
            if (
                !string.Equals(
                    error.Code,
                    DiagnosticCodes.OutOfRangeGravity,
                    StringComparison.Ordinal
                )
                || !string.Equals(
                    error.Field,
                    nameof(RecipeSummaryRequest.BoilGravitySg),
                    StringComparison.Ordinal
                )
            )
            {
                return false;
            }
        }

        return true;
    }

    private static decimal? ApplyBitternessResult(
        BitternessData? bitterness,
        HashSet<Guid> actualUsageIds,
        List<Guid> excludedIds,
        HashSet<Guid> excludedIdSet,
        bool hasRelevantHops,
        ref bool isBitternessIncomplete
    )
    {
        if (bitterness is null)
        {
            if (hasRelevantHops)
            {
                isBitternessIncomplete = true;
            }

            return null;
        }

        var hasExcludedBitternessHops = false;
        foreach (var exId in bitterness.ExcludedHopIds)
        {
            hasExcludedBitternessHops = true;
            if (Guid.TryParse(exId, out var parsed) && actualUsageIds.Contains(parsed))
            {
                AddUniqueId(excludedIds, excludedIdSet, parsed);
            }
        }

        if (
            hasRelevantHops
            && (hasExcludedBitternessHops || bitterness.TotalIbu.Status != MetricStatus.Calculated)
        )
        {
            isBitternessIncomplete = true;
        }

        return !isBitternessIncomplete ? GetKnownMetric(bitterness.TotalIbu) : null;
    }

    private static decimal? GetKnownMetric(CalculatedMetric<decimal> metric) =>
        metric.Status == MetricStatus.Calculated ? metric.Value : null;

    private static decimal? TryResolveMassG(BrewSessionForecastUsageInput usage)
    {
        if (string.Equals(usage.Unit, "g", StringComparison.Ordinal))
        {
            return usage.Amount;
        }

        if (
            string.Equals(usage.Unit, "ml", StringComparison.Ordinal) && usage.DensityGPerMl is > 0m
        )
        {
            var computed = decimal.Round(
                usage.Amount * usage.DensityGPerMl.Value,
                6,
                MidpointRounding.AwayFromZero
            );
            return computed > 0m ? computed : null;
        }

        return null;
    }

    private static string FormatReferenceProvenance(
        BrewSessionForecastUsageInput usage,
        Guid? canonicalId
    ) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{usage.OriginalName}; CanonicalIngredientId={canonicalId?.ToString("D") ?? "none"}; ReferenceId={usage.ReferenceId?.ToString("D") ?? "none"}; ReferenceRevision={usage.ReferenceRevisionNumber?.ToString(CultureInfo.InvariantCulture) ?? "none"}"
        );

    private static ExtractBasis? MapExtractBasis(string? basis) =>
        basis switch
        {
            "AsIs" => ExtractBasis.AsIs,
            "DryBasis" => ExtractBasis.DryBasis,
            _ => null,
        };

    private static HopForm? ParseHopForm(string? form) => BrewSessionHopForm.Parse(form);

    private static int? ResolveBoilDurationSeconds(BrewSessionForecastUsageInput usage)
    {
        if (usage.PlannedDurationSeconds is < 0)
        {
            return null;
        }

        if (
            !usage.PlannedDurationSeconds.HasValue
            && (
                usage.PlannedRelativeOffsetSeconds is < 0
                || usage.PlannedTotalBoilDurationSeconds is < 0
            )
        )
        {
            return null;
        }

        var resolved = HopStepTiming.ResolveDurationSeconds(
            usage.PlannedDurationSeconds,
            usage.PlannedRelativeOffsetSeconds,
            usage.PlannedTotalBoilDurationSeconds
        );
        return resolved is >= 0 ? resolved : null;
    }

    private static string? ResolveEffectiveFermentableKind(BrewSessionForecastUsageInput usage)
    {
        if (usage.IngredientKind is not null)
        {
            return usage.IngredientKind;
        }

        if (
            usage.CurrentCanonicalIngredientId.HasValue
            && (
                string.Equals(
                    usage.CurrentCanonicalIngredientKind,
                    "Malt",
                    StringComparison.Ordinal
                )
                || string.Equals(
                    usage.CurrentCanonicalIngredientKind,
                    "Adjunct",
                    StringComparison.Ordinal
                )
            )
        )
        {
            return usage.CurrentCanonicalIngredientKind;
        }

        return null;
    }
}
