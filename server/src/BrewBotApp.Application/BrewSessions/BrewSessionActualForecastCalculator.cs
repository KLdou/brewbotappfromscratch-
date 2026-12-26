using System.Globalization;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Recipes;

namespace BrewBotApp.Application.BrewSessions;

public static class BrewSessionActualForecastCalculator
{
    public static BrewSessionActualForecast Compute(
        BrewSessionForecastSourceContext source,
        BrewSessionActualForecastQuery query,
        IBrewRecipeAndBatchCalculator recipeCalculator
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
                diagnostics,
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
        var hops = new List<HopAdditionInput>();
        var isBitternessIncomplete = false;

        foreach (var usage in source.Usages)
        {
            if (
                string.Equals(usage.IngredientKind, "Malt", StringComparison.Ordinal)
                || (
                    string.Equals(usage.IngredientKind, "Adjunct", StringComparison.Ordinal)
                    && (usage.ExtractPercent.HasValue || usage.ReferenceExtractPercent.HasValue)
                )
            )
            {
                var massG = TryResolveMassG(usage);
                if (!massG.HasValue || massG.Value <= 0m)
                {
                    excludedIds.Add(usage.UsageId);
                    continue;
                }

                var extract = usage.ExtractPercent ?? usage.ReferenceExtractPercent;
                var extractBasisRaw = usage.ExtractPercent.HasValue
                    ? usage.ExtractBasis
                    : usage.ReferenceExtractBasis;
                var color = usage.ColorEbc ?? usage.ReferenceColorEbc;

                if (!usage.ExtractPercent.HasValue && usage.ReferenceExtractPercent.HasValue)
                {
                    assumptions.Add(
                        new BrewSessionForecastAssumption(
                            $"Extract:{usage.UsageId}",
                            $"{usage.ReferenceExtractPercent.Value}%",
                            "CanonicalReference",
                            usage.OriginalName
                        )
                    );
                }

                fermentables.Add(
                    new FermentableInput(
                        usage.UsageId.ToString("D"),
                        usage.OriginalName,
                        massG.Value,
                        extract,
                        MapExtractBasis(extractBasisRaw),
                        usage.MoisturePercent,
                        color,
                        AffectedByMashEfficiency: string.Equals(
                            usage.IngredientKind,
                            "Malt",
                            StringComparison.Ordinal
                        ) || string.Equals(usage.PlanStage, "Mash", StringComparison.Ordinal)
                    )
                );
            }
            else if (string.Equals(usage.IngredientKind, "Hop", StringComparison.Ordinal))
            {
                var massG = TryResolveMassG(usage);
                if (!massG.HasValue || massG.Value <= 0m)
                {
                    excludedIds.Add(usage.UsageId);
                    continue;
                }

                if (!usage.AlphaAcidPercent.HasValue)
                {
                    isBitternessIncomplete = true;
                    diagnostics.Add($"UnknownHopAlphaAcid:{usage.UsageId}");
                }

                var isWhirlpool = string.Equals(
                    usage.PlanStage,
                    "Whirlpool",
                    StringComparison.Ordinal
                );
                var boilSeconds = ResolveBoilDurationSeconds(usage);
                if (boilSeconds is null && !isWhirlpool)
                {
                    isBitternessIncomplete = true;
                    diagnostics.Add($"MissingHopTiming:{usage.UsageId}");
                }

                if (isWhirlpool)
                {
                    var wpSeconds = usage.PlannedDurationSeconds ?? 0;
                    if (wpSeconds <= 0)
                    {
                        isBitternessIncomplete = true;
                    }

                    hops.Add(
                        new HopAdditionInput(
                            usage.UsageId.ToString("D"),
                            usage.OriginalName,
                            massG.Value,
                            usage.AlphaAcidPercent,
                            TimeSpan.Zero,
                            ParseHopForm(usage.Form),
                            WhirlpoolTime: TimeSpan.FromSeconds(Math.Max(0, wpSeconds)),
                            WhirlpoolTemperatureC: usage.PlannedWhirlpoolTemperatureC ?? 85m
                        )
                    );
                }
                else
                {
                    hops.Add(
                        new HopAdditionInput(
                            usage.UsageId.ToString("D"),
                            usage.OriginalName,
                            massG.Value,
                            usage.AlphaAcidPercent,
                            TimeSpan.FromSeconds(Math.Max(0, boilSeconds ?? 0)),
                            ParseHopForm(usage.Form)
                        )
                    );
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

            foreach (var w in batchRecalc.Warnings)
            {
                diagnostics.Add(w.Code);
            }

            if (batchRecalc.Data is { } recalcData)
            {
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
                    if (Guid.TryParse(exId, out var parsed) && !excludedIds.Contains(parsed))
                    {
                        excludedIds.Add(parsed);
                    }
                }
            }
        }

        if (isMashExtractionMissingLoss)
        {
            diagnostics.Add("MashExtractionRequiresKettleLossForFermenterVolume");
        }

        var summaryVolumeMl = predictedIntoFermenterMl ?? normalizedTargetIntoFermenterMl;
        decimal? predictedFgSg = null;
        decimal? predictedFgBrix = null;
        decimal? predictedAbv = null;
        decimal? predictedColor = null;
        decimal? predictedIbu = null;

        if (fermentables.Count > 0 || hops.Count > 0)
        {
            if (!isMashExtractionMissingLoss && summaryVolumeMl is > 0m)
            {
                var summary = recipeCalculator.CalculateRecipeSummary(
                    new RecipeSummaryRequest(
                        TargetVolumeMl: summaryVolumeMl.Value,
                        Fermentables: fermentables,
                        HopAdditions: hops,
                        EfficiencyPercent: effectiveEff,
                        EfficiencyBasis: effBasisEnum,
                        EfficiencySource: effAssumptionSource,
                        KettleLossMl: kettleLossMl,
                        YeastApparentAttenuationPercent: source.YeastApparentAttenuationPercent,
                        IbuMethod: ibuMethodEnum
                    )
                );

                foreach (var a in summary.Assumptions)
                {
                    assumptions.Add(
                        new BrewSessionForecastAssumption(
                            a.ParameterName,
                            a.ValueDescription,
                            a.Source.ToString(),
                            a.Basis
                        )
                    );
                }

                foreach (var w in summary.Warnings)
                {
                    diagnostics.Add(w.Code);
                }

                if (summary.Data is { } summaryData)
                {
                    if (summaryData.Color is not null)
                    {
                        predictedColor = GetKnownMetric(summaryData.Color.Ebc);
                    }

                    if (summaryData.Bitterness is not null && !isBitternessIncomplete)
                    {
                        predictedIbu = GetKnownMetric(summaryData.Bitterness.TotalIbu);
                    }

                    if (summaryData.FermentationAndAlcohol is { } fa)
                    {
                        predictedFgSg = GetKnownMetric(fa.PredictedFinalGravitySg);
                        predictedFgBrix = GetKnownMetric(fa.PredictedFinalGravityBrix);
                        predictedAbv = GetKnownMetric(fa.AbvPercent);
                    }
                }
            }
            else if (!isMashExtractionMissingLoss)
            {
                diagnostics.Add("SummaryVolumeUnavailable");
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
                        $"Converted {targetVolumeMl.Value:0.######} ml PostBoil to {converted:0.######} ml IntoFermenter by subtracting {kettleLossMl.Value:0.######} ml KettleLossMl."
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
        if (
            usage.PlannedTotalBoilDurationSeconds.HasValue
            && usage.PlannedRelativeOffsetSeconds.HasValue
        )
        {
            return Math.Max(
                0,
                usage.PlannedTotalBoilDurationSeconds.Value
                    - usage.PlannedRelativeOffsetSeconds.Value
            );
        }

        return usage.PlannedDurationSeconds;
    }
}
