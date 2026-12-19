using System.Globalization;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;

namespace BrewBotApp.Application.BrewMeasurements;

public sealed partial class BrewActualResultCalculator(
    IBrewMeasurementCorrectionService correctionService,
    IMeasurementCorrectionCalculator measurementCalculator,
    IBrewRecipeAndBatchCalculator recipeCalculator
) : IBrewActualResultCalculator
{
    public const string CurrentEngineVersion = "1.0.0";
    private const string unknownSource = "Unknown";

    private static readonly HashSet<string> validBoilStepStatuses = new(StringComparer.Ordinal)
    {
        "Pending",
        "Active",
        "Completed",
        "Skipped",
        "Cancelled",
    };

    private readonly IBrewMeasurementCorrectionService correctionService =
        correctionService ?? throw new ArgumentNullException(nameof(correctionService));
    private readonly IMeasurementCorrectionCalculator measurementCalculator =
        measurementCalculator ?? throw new ArgumentNullException(nameof(measurementCalculator));
    private readonly IBrewRecipeAndBatchCalculator recipeCalculator =
        recipeCalculator ?? throw new ArgumentNullException(nameof(recipeCalculator));

    public CommandResult<BrewActualResultSnapshot> Calculate(BrewActualResultFacts facts)
    {
        if (!ValidateFacts(facts, out var invalidField))
        {
            return CommandResult<BrewActualResultSnapshot>.Failure(
                new CommandError(CommandFailureKind.InvalidData, invalidField)
            );
        }

        var missingCodes = new HashSet<string>(StringComparer.Ordinal);
        var selectionsByRole = facts.Selections.ToDictionary(s => s.Role, StringComparer.Ordinal);

        var measurementInputs = this.EvaluateSelections(selectionsByRole);
        var inputsByRole = measurementInputs.ToDictionary(i => i.Role, StringComparer.Ordinal);

        var (preBoilMl, postBoilMl, intoFermenterMl, packagedMl) = ExtractVolumes(
            inputsByRole,
            missingCodes
        );
        var (ogBrix, fgBrix, abvPercent, abvMethod, abvFormulaVersion) =
            this.EvaluateGravityAndAlcohol(inputsByRole, missingCodes);
        var (ibu, ibuMethod, ibuFormulaVersion, usageInputs) = this.EvaluateBitterness(
            facts.BoilStep,
            facts.Usages,
            inputsByRole,
            postBoilMl,
            missingCodes
        );

        var sortedMissingCodes = missingCodes.OrderBy(c => c, StringComparer.Ordinal).ToArray();

        var snapshot = new BrewActualResultSnapshot(
            EngineVersion: CurrentEngineVersion,
            EffectiveEfficiencyPercent: null,
            EffectiveEfficiencyBasis: null,
            EfficiencySource: unknownSource,
            PreBoilMl: preBoilMl,
            PostBoilMl: postBoilMl,
            IntoFermenterMl: intoFermenterMl,
            PackagedMl: packagedMl,
            PredictedIntoFermenterMl: null,
            Ibu: ibu,
            IbuMethod: ibuMethod,
            IbuFormulaVersion: ibuFormulaVersion,
            ColorEbc: null,
            OgBrix: ogBrix,
            FgBrix: fgBrix,
            AbvPercent: abvPercent,
            AbvMethod: abvMethod,
            AbvFormulaVersion: abvFormulaVersion,
            BoilStepId: facts.BoilStep?.StepId,
            BoilStepVersion: facts.BoilStep?.ConcurrencyVersion,
            BoilStepStatus: facts.BoilStep?.Status,
            BoilStartedAt: facts.BoilStep?.ActualStartAt?.ToUniversalTime(),
            BoilEndedAt: facts.BoilStep?.ActualEndAt?.ToUniversalTime(),
            MissingInputCodes: sortedMissingCodes,
            MeasurementInputs: measurementInputs,
            UsageInputs: usageInputs
        );

        return CommandResult<BrewActualResultSnapshot>.Success(snapshot);
    }

    private static bool ValidateFacts(BrewActualResultFacts? facts, out string? invalidField)
    {
        if (facts is null)
        {
            invalidField = nameof(facts);
            return false;
        }

        if (facts.UserId == Guid.Empty)
        {
            invalidField = nameof(facts.UserId);
            return false;
        }

        if (facts.BrewSessionId == Guid.Empty)
        {
            invalidField = nameof(facts.BrewSessionId);
            return false;
        }

        if (facts.Selections is null)
        {
            invalidField = nameof(facts.Selections);
            return false;
        }

        if (facts.Usages is null)
        {
            invalidField = nameof(facts.Usages);
            return false;
        }

        if (!ValidateSelections(facts, out invalidField))
        {
            return false;
        }

        if (!ValidateBoilStep(facts, out invalidField))
        {
            return false;
        }

        if (!ValidateUsages(facts, out invalidField))
        {
            return false;
        }

        invalidField = null;
        return true;
    }

    private static bool ValidateSelections(BrewActualResultFacts facts, out string? invalidField)
    {
        var seenRoles = new HashSet<string>(StringComparer.Ordinal);
        var seenMeasurementIds = new HashSet<Guid>();
        var seenRevisionIds = new HashSet<Guid>();
        var seenCorrections = new Dictionary<Guid, BrewMeasurementCorrection>();

        foreach (var sel in facts.Selections)
        {
            if (sel is null)
            {
                invalidField = nameof(facts.Selections);
                return false;
            }

            if (sel.UserId != facts.UserId || sel.BrewSessionId != facts.BrewSessionId)
            {
                invalidField = nameof(facts.Selections);
                return false;
            }

            if (
                sel.MeasurementId == Guid.Empty
                || sel.CurrentRevisionId == Guid.Empty
                || sel.CurrentRevision is null
                || sel.CurrentRevision.RevisionId != sel.CurrentRevisionId
                || sel.CurrentRevisionIsVoid
            )
            {
                invalidField = nameof(facts.Selections);
                return false;
            }

            if (
                (
                    sel.PreviousCalculationCorrectionId.HasValue
                    && sel.PreviousCalculationCorrectionId.Value == Guid.Empty
                )
                || (
                    sel.OperationCreatedCorrectionId.HasValue
                    && sel.OperationCreatedCorrectionId.Value == Guid.Empty
                )
            )
            {
                invalidField = nameof(facts.Selections);
                return false;
            }

            if (!IsCompatibleRole(sel.Role, sel.CurrentRevision))
            {
                invalidField = nameof(sel.Role);
                return false;
            }

            if (
                !seenRoles.Add(sel.Role)
                || !seenMeasurementIds.Add(sel.MeasurementId)
                || !seenRevisionIds.Add(sel.CurrentRevisionId)
            )
            {
                invalidField = nameof(facts.Selections);
                return false;
            }

            if (sel.CandidateCorrections is null)
            {
                invalidField = nameof(sel.CandidateCorrections);
                return false;
            }

            foreach (var candidate in sel.CandidateCorrections)
            {
                if (
                    candidate is null
                    || candidate.CorrectionId == Guid.Empty
                    || candidate.MeasurementRevisionId == Guid.Empty
                )
                {
                    invalidField = nameof(sel.CandidateCorrections);
                    return false;
                }

                if (seenCorrections.TryGetValue(candidate.CorrectionId, out var existing))
                {
                    if (!AreCorrectionsIdentical(existing, candidate))
                    {
                        invalidField = nameof(sel.CandidateCorrections);
                        return false;
                    }
                }
                else
                {
                    seenCorrections.Add(candidate.CorrectionId, candidate);
                }
            }
        }

        invalidField = null;
        return true;
    }

    private static bool ValidateBoilStep(BrewActualResultFacts facts, out string? invalidField)
    {
        var step = facts.BoilStep;
        if (step is null)
        {
            invalidField = null;
            return true;
        }

        if (
            step.UserId != facts.UserId
            || step.BrewSessionId != facts.BrewSessionId
            || step.StepId == Guid.Empty
            || step.ConcurrencyVersion < 1
            || string.IsNullOrWhiteSpace(step.Kind)
            || !validBoilStepStatuses.Contains(step.Status)
        )
        {
            invalidField = nameof(facts.BoilStep);
            return false;
        }

        if (
            HasSubMicrosecondPrecision(step.ActualStartAt)
            || HasSubMicrosecondPrecision(step.ActualEndAt)
        )
        {
            invalidField = nameof(facts.BoilStep);
            return false;
        }

        if (
            step.ActualStartAt.HasValue
            && step.ActualEndAt.HasValue
            && step.ActualStartAt.Value > step.ActualEndAt.Value
        )
        {
            invalidField = nameof(facts.BoilStep);
            return false;
        }

        invalidField = null;
        return true;
    }

    private static bool ValidateUsages(BrewActualResultFacts facts, out string? invalidField)
    {
        var seenUsageIds = new HashSet<Guid>();
        var seenRevisionIds = new HashSet<Guid>();

        foreach (var usage in facts.Usages)
        {
            if (usage is null)
            {
                invalidField = nameof(facts.Usages);
                return false;
            }

            if (usage.UserId != facts.UserId || usage.BrewSessionId != facts.BrewSessionId)
            {
                invalidField = nameof(facts.Usages);
                return false;
            }

            if (
                usage.UsageId == Guid.Empty
                || usage.CurrentRevisionId == Guid.Empty
                || usage.RevisionId == Guid.Empty
                || usage.CurrentRevisionId != usage.RevisionId
            )
            {
                invalidField = nameof(facts.Usages);
                return false;
            }

            if (
                (usage.CanonicalAtUseId.HasValue && usage.CanonicalAtUseId.Value == Guid.Empty)
                || (usage.EventStepId.HasValue && usage.EventStepId.Value == Guid.Empty)
            )
            {
                invalidField = nameof(facts.Usages);
                return false;
            }

            if (HasSubMicrosecondPrecision(usage.OccurredAt))
            {
                invalidField = nameof(facts.Usages);
                return false;
            }

            if (!seenUsageIds.Add(usage.UsageId) || !seenRevisionIds.Add(usage.RevisionId))
            {
                invalidField = nameof(facts.Usages);
                return false;
            }
        }

        invalidField = null;
        return true;
    }

    private static bool IsCompatibleRole(string role, BrewMeasurementCorrectionInput rev)
    {
        if (string.Equals(role, "PreBoilGravity", StringComparison.Ordinal))
        {
            return string.Equals(rev.Kind, "Density", StringComparison.Ordinal)
                && string.Equals(rev.Stage, "PreBoil", StringComparison.Ordinal)
                && string.Equals(
                    rev.FermentationContext,
                    "BeforeAlcohol",
                    StringComparison.Ordinal
                );
        }

        return BrewMeasurementRoleRules.IsCompatible(
            role,
            rev.Kind,
            rev.Stage,
            rev.FermentationContext
        );
    }

    private static bool HasSubMicrosecondPrecision(DateTimeOffset? value) =>
        value.HasValue && value.Value.UtcTicks % 10L != 0L;

    internal static bool FitsNumeric18_6(decimal value)
    {
        var absText = Math.Abs(value).ToString(CultureInfo.InvariantCulture);
        var dotIndex = absText.IndexOf('.', StringComparison.Ordinal);
        string intPart;
        string fracPart;
        if (dotIndex < 0)
        {
            intPart = absText;
            fracPart = string.Empty;
        }
        else
        {
            intPart = absText[..dotIndex];
            fracPart = absText[(dotIndex + 1)..].TrimEnd('0');
        }

        intPart = intPart.TrimStart('0');
        return fracPart.Length <= 6 && intPart.Length <= 12;
    }
}
