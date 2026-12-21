using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Recipes;

namespace BrewBotApp.Application.BrewMeasurements;

public sealed partial class BrewActualResultCalculator
{
    private const string expectedIbuFormulaKey = "tinseth_ibu";
    private const string snapshotSource = "Snapshot";

    private static readonly HashSet<string> knownNonHopIngredientKinds = new(StringComparer.Ordinal)
    {
        "Malt",
        "Yeast",
        "WaterAddition",
        "Adjunct",
        "FiningOrProcessingAid",
        "Other",
    };

    private (
        decimal? Ibu,
        string? IbuMethod,
        string? IbuFormulaVersion,
        BrewActualResultUsageInput[] UsageInputs
    ) EvaluateBitterness(
        BrewActualResultBoilStep? boilStep,
        IReadOnlyList<BrewActualResultUsage> usages,
        Dictionary<string, BrewActualResultMeasurementInput> inputsByRole,
        decimal? postBoilMl,
        HashSet<string> missingCodes
    )
    {
        var hasPreBoilGravity = TryExtractGravityScale(
            inputsByRole,
            "PreBoilGravity",
            "PRE_BOIL_GRAVITY_MISSING",
            "PRE_BOIL_GRAVITY_CORRECTION_UNAVAILABLE",
            missingCodes,
            out var preBoilSg,
            out var preBoilBrix
        );

        var hasPositivePostBoil = postBoilMl is > 0m;
        if (postBoilMl is <= 0m)
        {
            missingCodes.Add("POST_BOIL_VOLUME_NOT_POSITIVE");
        }

        var boilStepEligible = EvaluateBoilStepEligibility(boilStep, missingCodes);
        var usageInputs = new List<BrewActualResultUsageInput>();
        var hopAdditions = new List<HopAdditionInput>();
        var hasClarificationOrIncompleteUsage = false;

        foreach (var usage in usages.OrderBy(u => u.UsageId.ToString("D"), StringComparer.Ordinal))
        {
            if (usage.IsVoid)
            {
                continue;
            }

            if (
                usage.IngredientKind is not null
                && knownNonHopIngredientKinds.Contains(usage.IngredientKind)
            )
            {
                continue;
            }

            if (!string.Equals(usage.IngredientKind, "Hop", StringComparison.Ordinal))
            {
                usageInputs.Add(CreateUsageInput(usage));
                missingCodes.Add($"USAGE_INGREDIENT_KIND_UNKNOWN:{usage.UsageId:D}");
                hasClarificationOrIncompleteUsage = true;
                continue;
            }

            if (boilStep is null)
            {
                continue;
            }

            if (!boilStepEligible)
            {
                if (usage.EventStepId == boilStep.StepId)
                {
                    usageInputs.Add(CreateUsageInput(usage));
                    if (!usage.OccurredAt.HasValue)
                    {
                        missingCodes.Add($"USAGE_OCCURRED_AT_MISSING:{usage.UsageId:D}");
                    }

                    hasClarificationOrIncompleteUsage = true;
                }

                continue;
            }

            var startUtc = boilStep.ActualStartAt!.Value.ToUniversalTime();
            var endUtc = boilStep.ActualEndAt!.Value.ToUniversalTime();

            if (!usage.OccurredAt.HasValue)
            {
                usageInputs.Add(CreateUsageInput(usage));
                missingCodes.Add($"USAGE_OCCURRED_AT_MISSING:{usage.UsageId:D}");
                hasClarificationOrIncompleteUsage = true;
                continue;
            }

            var occurredUtc = usage.OccurredAt.Value.ToUniversalTime();
            var inWindow = occurredUtc >= startUtc && occurredUtc <= endUtc;

            if (inWindow)
            {
                if (usage.EventStepId.HasValue && usage.EventStepId.Value != boilStep.StepId)
                {
                    usageInputs.Add(CreateUsageInput(usage));
                    missingCodes.Add($"USAGE_BOIL_STEP_CONFLICT:{usage.UsageId:D}");
                    hasClarificationOrIncompleteUsage = true;
                    continue;
                }

                usageInputs.Add(CreateUsageInput(usage));
                var hopComplete = TryBuildHopAddition(
                    usage,
                    endUtc - occurredUtc,
                    missingCodes,
                    out var hopAddition
                );
                if (hopComplete && hopAddition is not null)
                {
                    hopAdditions.Add(hopAddition);
                }
                else
                {
                    hasClarificationOrIncompleteUsage = true;
                }
            }
            else if (usage.EventStepId == boilStep.StepId)
            {
                usageInputs.Add(CreateUsageInput(usage));
                missingCodes.Add($"USAGE_BOIL_STEP_CONFLICT:{usage.UsageId:D}");
                hasClarificationOrIncompleteUsage = true;
            }
        }

        var orderedUsageInputs = usageInputs.ToArray();

        if (!boilStepEligible)
        {
            return (null, null, null, orderedUsageInputs);
        }

        if (hopAdditions.Count == 0 && !hasClarificationOrIncompleteUsage)
        {
            missingCodes.Add("BOIL_HOPS_MISSING");
            return (null, null, null, orderedUsageInputs);
        }

        if (!hasPreBoilGravity || !hasPositivePostBoil || hasClarificationOrIncompleteUsage)
        {
            return (null, null, null, orderedUsageInputs);
        }

        CalculationResult<BitternessData> result;
        try
        {
            result = this.recipeCalculator.CalculateBitterness(
                new BitternessRequest(
                    BatchVolumeMl: postBoilMl!.Value,
                    HopAdditions: hopAdditions,
                    BoilGravitySg: preBoilSg,
                    BoilGravityBrix: preBoilBrix,
                    IbuMethod: IbuMethod.Tinseth
                )
            );
        }
        catch (OverflowException)
        {
            missingCodes.Add("IBU_CALCULATION_UNAVAILABLE");
            return (null, null, null, orderedUsageInputs);
        }

        if (
            result.Status != CalculationStatus.Success
            || result.Data is null
            || result.Data.ExcludedHopIds.Count > 0
            || result.Data.TotalIbu.Status != MetricStatus.Calculated
            || !result.Data.TotalIbu.Value.HasValue
            || !string.Equals(result.Data.TotalIbu.Unit, "IBU", StringComparison.Ordinal)
            || result.Data.TotalIbu.Formula is null
            || !string.Equals(
                result.Data.TotalIbu.Formula.FormulaKey,
                expectedIbuFormulaKey,
                StringComparison.Ordinal
            )
            || string.IsNullOrWhiteSpace(result.Data.TotalIbu.Formula.FormulaVersion)
        )
        {
            missingCodes.Add("IBU_CALCULATION_UNAVAILABLE");
            return (null, null, null, orderedUsageInputs);
        }

        var ibu = result.Data.TotalIbu.Value.Value;
        if (ibu < 0m || !FitsNumeric18_6(ibu))
        {
            missingCodes.Add("IBU_UNREPRESENTABLE");
            return (null, null, null, orderedUsageInputs);
        }

        return (
            ibu,
            result.Data.TotalIbu.Formula.FormulaKey,
            result.Data.TotalIbu.Formula.FormulaVersion,
            orderedUsageInputs
        );
    }

    private static bool EvaluateBoilStepEligibility(
        BrewActualResultBoilStep? boilStep,
        HashSet<string> missingCodes
    )
    {
        if (boilStep is null)
        {
            missingCodes.Add("BOIL_STEP_MISSING");
            return false;
        }

        var eligible = true;
        if (!string.Equals(boilStep.Kind, "Timed", StringComparison.Ordinal))
        {
            missingCodes.Add("BOIL_STEP_NOT_TIMED");
            eligible = false;
        }

        if (!string.Equals(boilStep.Status, "Completed", StringComparison.Ordinal))
        {
            missingCodes.Add("BOIL_STEP_NOT_COMPLETED");
            eligible = false;
        }

        if (!boilStep.ActualStartAt.HasValue || !boilStep.ActualEndAt.HasValue)
        {
            missingCodes.Add("BOIL_STEP_BOUNDS_MISSING");
            eligible = false;
        }
        else if (boilStep.ActualStartAt.Value >= boilStep.ActualEndAt.Value)
        {
            missingCodes.Add("BOIL_STEP_DURATION_NOT_POSITIVE");
            eligible = false;
        }

        return eligible;
    }

    private static bool TryBuildHopAddition(
        BrewActualResultUsage usage,
        TimeSpan boilTime,
        HashSet<string> missingCodes,
        out HopAdditionInput? addition
    )
    {
        var valid = true;

        if (!string.Equals(usage.Unit, "g", StringComparison.Ordinal) || usage.Amount <= 0m)
        {
            missingCodes.Add($"USAGE_MASS_INVALID:{usage.UsageId:D}");
            valid = false;
        }

        var parsedForm = BrewSessionHopForm.Parse(usage.Form);
        if (!parsedForm.HasValue)
        {
            missingCodes.Add($"USAGE_HOP_FORM_UNKNOWN:{usage.UsageId:D}");
            valid = false;
        }

        if (!IsValidAlphaAcid(usage.AlphaAcidPercent))
        {
            missingCodes.Add($"USAGE_ALPHA_ACID_MISSING:{usage.UsageId:D}");
            valid = false;
        }

        if (!valid)
        {
            addition = null;
            return false;
        }

        addition = new HopAdditionInput(
            Id: usage.UsageId.ToString("D"),
            Name: string.IsNullOrWhiteSpace(usage.OriginalName)
                ? usage.UsageId.ToString("D")
                : usage.OriginalName,
            MassG: usage.Amount,
            AlphaAcidPercent: usage.AlphaAcidPercent!.Value,
            BoilTime: boilTime,
            HopForm: parsedForm!.Value,
            CustomUtilizationMultiplier: null,
            WhirlpoolTime: null,
            WhirlpoolTemperatureC: null
        );
        return true;
    }

    private static bool IsValidAlphaAcid(decimal? alphaAcidPercent) =>
        alphaAcidPercent is >= 0m and <= 100m && FitsNumeric18_6(alphaAcidPercent.Value);

    private static BrewActualResultUsageInput CreateUsageInput(BrewActualResultUsage usage)
    {
        var hasValidAa = IsValidAlphaAcid(usage.AlphaAcidPercent);
        return new BrewActualResultUsageInput(
            UsageId: usage.UsageId,
            UsageRevisionId: usage.RevisionId,
            CanonicalAtCalculationId: usage.CanonicalAtUseId,
            IngredientReferenceId: null,
            EffectiveExtractAsIsPercent: null,
            EffectiveExtractAsIsPercentSource: unknownSource,
            EffectiveAlphaAcidPercent: hasValidAa ? usage.AlphaAcidPercent : null,
            EffectiveAlphaAcidPercentSource: hasValidAa ? snapshotSource : unknownSource,
            EffectiveColorEbc: null,
            EffectiveColorEbcSource: unknownSource
        );
    }
}
