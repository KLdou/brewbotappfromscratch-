using System.Globalization;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewActualResultWriter
{
    private CommandResult<BrewActualResultWriteReceipt> ValidateSnapshotAndStage(
        BrewActualResultWriteContext context,
        SessionRootProjection session,
        FrozenPlanChainProjection planChain,
        BrewActualResultBoilStep? boilStepFact,
        LoadedMeasurementsResult loadedMeasurements,
        LoadedUsagesResult loadedUsages,
        BrewActualResultSnapshot snapshot,
        CancellationToken cancellationToken
    )
    {
        if (
            string.IsNullOrWhiteSpace(snapshot.EngineVersion)
            || !string.Equals(snapshot.EfficiencySource, "Unknown", StringComparison.Ordinal)
            || snapshot.EffectiveEfficiencyPercent.HasValue
            || snapshot.EffectiveEfficiencyBasis is not null
            || snapshot.PredictedIntoFermenterMl.HasValue
            || snapshot.ColorEbc.HasValue
            || snapshot.MeasurementInputs is null
            || snapshot.UsageInputs is null
            || !AreValidMissingInputCodes(snapshot.MissingInputCodes)
            || snapshot.MeasurementInputs.Count != loadedMeasurements.Selections.Count
        )
        {
            return InvalidData<BrewActualResultWriteReceipt>("CalculationSnapshot");
        }

        if (!MatchesLoadedBoilStep(boilStepFact, snapshot))
        {
            return InvalidData<BrewActualResultWriteReceipt>("BoilStep");
        }

        var expectedSelectionsByRole = loadedMeasurements.Selections.ToDictionary(
            s => s.Role,
            StringComparer.Ordinal
        );
        expectedSelectionsByRole.TryGetValue("OG", out var selectedOgSelection);
        var seenRoles = new HashSet<string>(StringComparer.Ordinal);

        var newCorrectionRows = new List<MeasurementCorrectionRow>();
        var createdCorrectionIds = new List<Guid>();
        var measurementInputRows = new List<CalculationMeasurementInputRow>(
            snapshot.MeasurementInputs.Count
        );
        var measurementInputReceipts = new List<BrewActualResultMeasurementInputReceipt>(
            snapshot.MeasurementInputs.Count
        );

        var calculationId = Guid.NewGuid();

        foreach (var mi in snapshot.MeasurementInputs)
        {
            if (
                string.IsNullOrWhiteSpace(mi.Role)
                || !seenRoles.Add(mi.Role)
                || !expectedSelectionsByRole.TryGetValue(mi.Role, out var expectedSelection)
                || mi.MeasurementId != expectedSelection.MeasurementId
                || mi.MeasurementRevisionId != expectedSelection.CurrentRevisionId
                || mi.CorrectionOutcome is null
                || mi.CorrectionOutcome.MeasurementRevisionId != expectedSelection.CurrentRevisionId
                || string.IsNullOrWhiteSpace(mi.CorrectionOutcome.FormulaKey)
                || string.IsNullOrWhiteSpace(mi.CorrectionOutcome.FormulaVersion)
                || string.IsNullOrWhiteSpace(mi.CorrectionOutcome.State)
                || !IsValidOriginalExtractDependency(
                    expectedSelection,
                    selectedOgSelection,
                    mi.CorrectionOutcome
                )
            )
            {
                return InvalidData<BrewActualResultWriteReceipt>("MeasurementInputs");
            }

            Guid resolvedCorrectionId;
            bool correctionWasCreated;

            if (mi.CorrectionId.HasValue)
            {
                if (
                    mi.CorrectionId.Value == Guid.Empty
                    || !loadedMeasurements.CorrectionsByKey.TryGetValue(
                        (mi.MeasurementRevisionId, mi.CorrectionId.Value),
                        out var existingCorrection
                    )
                    || !MatchesCorrectionOutcome(existingCorrection, mi.CorrectionOutcome)
                )
                {
                    return InvalidData<BrewActualResultWriteReceipt>("MeasurementInputs");
                }

                resolvedCorrectionId = mi.CorrectionId.Value;
                correctionWasCreated = false;
            }
            else
            {
                var outcome = mi.CorrectionOutcome;
                if (
                    outcome.OriginalExtractRevisionId.HasValue
                    && outcome.OriginalExtractRevisionId.Value == Guid.Empty
                )
                {
                    return InvalidData<BrewActualResultWriteReceipt>("MeasurementInputs");
                }

                resolvedCorrectionId = Guid.NewGuid();
                correctionWasCreated = true;
                createdCorrectionIds.Add(resolvedCorrectionId);
                newCorrectionRows.Add(
                    MeasurementCorrectionRowFactory.Create(
                        resolvedCorrectionId,
                        context.OwnerId,
                        context.BrewSessionId,
                        outcome,
                        context.OperationAtUtc
                    )
                );
            }

            var inputRowId = Guid.NewGuid();
            measurementInputRows.Add(
                new CalculationMeasurementInputRow
                {
                    Id = inputRowId,
                    UserId = context.OwnerId,
                    CalculationId = calculationId,
                    BrewSessionId = context.BrewSessionId,
                    Role = mi.Role,
                    MeasurementRevisionId = mi.MeasurementRevisionId,
                    CorrectionId = resolvedCorrectionId,
                    CreatedAt = context.OperationAtUtc,
                }
            );
            measurementInputReceipts.Add(
                new BrewActualResultMeasurementInputReceipt(
                    InputId: inputRowId,
                    Role: mi.Role,
                    MeasurementId: mi.MeasurementId,
                    MeasurementRevisionId: mi.MeasurementRevisionId,
                    CorrectionId: resolvedCorrectionId,
                    CorrectionWasCreated: correctionWasCreated
                )
            );
        }

        var seenUsageIds = new HashSet<Guid>();
        var seenUsageRevisionIds = new HashSet<Guid>();
        var usageInputRows = new List<CalculationUsageInputRow>(snapshot.UsageInputs.Count);
        var usageInputReceipts = new List<BrewActualResultUsageInputReceipt>(
            snapshot.UsageInputs.Count
        );

        foreach (var ui in snapshot.UsageInputs)
        {
            if (
                ui.UsageId == Guid.Empty
                || ui.UsageRevisionId == Guid.Empty
                || !seenUsageIds.Add(ui.UsageId)
                || !seenUsageRevisionIds.Add(ui.UsageRevisionId)
                || !loadedUsages.ActiveRevisionInfoByUsageId.TryGetValue(
                    ui.UsageId,
                    out var expectedRevisionInfo
                )
                || !MatchesExpectedUsageInput(ui, expectedRevisionInfo)
            )
            {
                return InvalidData<BrewActualResultWriteReceipt>("UsageInputs");
            }

            var inputRowId = Guid.NewGuid();
            usageInputRows.Add(
                new CalculationUsageInputRow
                {
                    Id = inputRowId,
                    UserId = context.OwnerId,
                    CalculationId = calculationId,
                    BrewSessionId = context.BrewSessionId,
                    UsageRevisionId = ui.UsageRevisionId,
                    CanonicalAtCalculationId = ui.CanonicalAtCalculationId,
                    IngredientReferenceId = ui.IngredientReferenceId,
                    EffectiveExtractAsIsPercent = ui.EffectiveExtractAsIsPercent,
                    EffectiveExtractAsIsPercentSource = ui.EffectiveExtractAsIsPercentSource,
                    EffectiveAlphaAcidPercent = ui.EffectiveAlphaAcidPercent,
                    EffectiveAlphaAcidPercentSource = ui.EffectiveAlphaAcidPercentSource,
                    EffectiveColorEbc = ui.EffectiveColorEbc,
                    EffectiveColorEbcSource = ui.EffectiveColorEbcSource,
                    CreatedAt = context.OperationAtUtc,
                }
            );
            usageInputReceipts.Add(
                new BrewActualResultUsageInputReceipt(
                    InputId: inputRowId,
                    UsageId: ui.UsageId,
                    UsageRevisionId: ui.UsageRevisionId
                )
            );
        }

        var calculationRow = new BrewCalculationRow
        {
            Id = calculationId,
            UserId = context.OwnerId,
            BrewPlanId = session.BrewPlanId,
            PlanRevisionId = session.PlanRevisionId,
            BrewSessionId = context.BrewSessionId,
            Scope = "ActualResult",
            PlanVersion = planChain.PlanConcurrencyVersion,
            SessionVersion = context.SessionConcurrencyVersion,
            CalculationPolicyId = null,
            EngineVersion = snapshot.EngineVersion,
            IbuMethod = snapshot.IbuMethod,
            IbuFormulaVersion = snapshot.IbuFormulaVersion,
            AbvMethod = snapshot.AbvMethod,
            AbvFormulaVersion = snapshot.AbvFormulaVersion,
            EffectiveEfficiencyPercent = snapshot.EffectiveEfficiencyPercent,
            EffectiveEfficiencyBasis = snapshot.EffectiveEfficiencyBasis,
            EfficiencySource = snapshot.EfficiencySource,
            PreBoilMl = snapshot.PreBoilMl,
            PostBoilMl = snapshot.PostBoilMl,
            IntoFermenterMl = snapshot.IntoFermenterMl,
            PackagedMl = snapshot.PackagedMl,
            PredictedIntoFermenterMl = snapshot.PredictedIntoFermenterMl,
            Ibu = snapshot.Ibu,
            ColorEbc = snapshot.ColorEbc,
            OgBrix = snapshot.OgBrix,
            FgBrix = snapshot.FgBrix,
            AbvPercent = snapshot.AbvPercent,
            MissingInputCodes = snapshot.MissingInputCodes.ToArray(),
            CreatedAt = context.OperationAtUtc,
            BoilStepId = snapshot.BoilStepId,
            BoilStepVersion = snapshot.BoilStepVersion,
            BoilStepStatus = snapshot.BoilStepStatus,
            BoilStartedAt = snapshot.BoilStartedAt,
            BoilEndedAt = snapshot.BoilEndedAt,
        };

        // Final cancellation gate immediately before staging any rows in IUnitOfWork
        cancellationToken.ThrowIfCancellationRequested();

        foreach (var corrRow in newCorrectionRows)
        {
            this.unitOfWork.Add(corrRow);
        }

        this.unitOfWork.Add(calculationRow);

        foreach (var miRow in measurementInputRows)
        {
            this.unitOfWork.Add(miRow);
        }

        foreach (var uiRow in usageInputRows)
        {
            this.unitOfWork.Add(uiRow);
        }

        return CommandResult<BrewActualResultWriteReceipt>.Success(
            new BrewActualResultWriteReceipt(
                CalculationId: calculationId,
                Snapshot: snapshot,
                CreatedCorrectionIds: createdCorrectionIds,
                MeasurementInputs: measurementInputReceipts,
                UsageInputs: usageInputReceipts
            )
        );
    }

    private static bool MatchesExpectedUsageInput(
        BrewActualResultUsageInput input,
        ActiveUsageRevisionInfo expectedRevision
    )
    {
        var hasValidAa =
            expectedRevision.AlphaAcidPercent is >= 0m and <= 100m
            && FitsNumeric18_6(expectedRevision.AlphaAcidPercent.Value);
        var expectedAlphaAcid = hasValidAa ? expectedRevision.AlphaAcidPercent : null;
        var expectedAlphaAcidSource = hasValidAa ? "Snapshot" : "Unknown";

        return input.UsageRevisionId == expectedRevision.RevisionId
            && input.CanonicalAtCalculationId == expectedRevision.CanonicalAtUseId
            && input.IngredientReferenceId is null
            && !input.EffectiveExtractAsIsPercent.HasValue
            && string.Equals(
                input.EffectiveExtractAsIsPercentSource,
                "Unknown",
                StringComparison.Ordinal
            )
            && input.EffectiveAlphaAcidPercent == expectedAlphaAcid
            && string.Equals(
                input.EffectiveAlphaAcidPercentSource,
                expectedAlphaAcidSource,
                StringComparison.Ordinal
            )
            && !input.EffectiveColorEbc.HasValue
            && string.Equals(input.EffectiveColorEbcSource, "Unknown", StringComparison.Ordinal);
    }

    private static bool FitsNumeric18_6(decimal value)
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

    private static bool AreValidMissingInputCodes(IReadOnlyList<string>? codes)
    {
        if (codes is null)
        {
            return false;
        }

        if (codes.Count == 0)
        {
            return true;
        }

        var seen = new HashSet<string>(codes.Count, StringComparer.Ordinal);
        foreach (var code in codes)
        {
            if (string.IsNullOrWhiteSpace(code) || !seen.Add(code))
            {
                return false;
            }
        }

        return true;
    }

    private static bool MatchesLoadedBoilStep(
        BrewActualResultBoilStep? boilStepFact,
        BrewActualResultSnapshot snapshot
    )
    {
        if (boilStepFact is null)
        {
            return snapshot.BoilStepId is null
                && snapshot.BoilStepVersion is null
                && snapshot.BoilStepStatus is null
                && snapshot.BoilStartedAt is null
                && snapshot.BoilEndedAt is null;
        }

        var expectedStartUtc = boilStepFact.ActualStartAt?.ToUniversalTime();
        var expectedEndUtc = boilStepFact.ActualEndAt?.ToUniversalTime();

        return snapshot.BoilStepId == boilStepFact.StepId
            && snapshot.BoilStepVersion == boilStepFact.ConcurrencyVersion
            && string.Equals(snapshot.BoilStepStatus, boilStepFact.Status, StringComparison.Ordinal)
            && snapshot.BoilStartedAt == expectedStartUtc
            && (
                !snapshot.BoilStartedAt.HasValue
                || snapshot.BoilStartedAt.Value.Offset == TimeSpan.Zero
            )
            && snapshot.BoilEndedAt == expectedEndUtc
            && (
                !snapshot.BoilEndedAt.HasValue || snapshot.BoilEndedAt.Value.Offset == TimeSpan.Zero
            );
    }

    private static bool IsValidOriginalExtractDependency(
        BrewActualResultSelection selection,
        BrewActualResultSelection? selectedOgSelection,
        BrewMeasurementCorrectionOutcome outcome
    )
    {
        if (!outcome.OriginalExtractRevisionId.HasValue)
        {
            return !outcome.OriginalExtractBrix.HasValue;
        }

        var isDependentFg =
            string.Equals(selection.Role, "FG", StringComparison.Ordinal)
            && string.Equals(
                selection.CurrentRevision.Method,
                "Refractometer",
                StringComparison.Ordinal
            )
            && string.Equals(
                selection.CurrentRevision.FermentationContext,
                "AlcoholPresent",
                StringComparison.Ordinal
            );

        return isDependentFg
            && selectedOgSelection is not null
            && outcome.OriginalExtractRevisionId.Value == selectedOgSelection.CurrentRevisionId;
    }

    private static bool MatchesCorrectionOutcome(
        BrewMeasurementCorrection candidate,
        BrewMeasurementCorrectionOutcome outcome
    ) =>
        candidate.MeasurementRevisionId == outcome.MeasurementRevisionId
        && string.Equals(candidate.FormulaKey, outcome.FormulaKey, StringComparison.Ordinal)
        && string.Equals(candidate.FormulaVersion, outcome.FormulaVersion, StringComparison.Ordinal)
        && string.Equals(candidate.State, outcome.State, StringComparison.Ordinal)
        && candidate.CorrectedValue == outcome.CorrectedValue
        && string.Equals(candidate.CorrectedUnit, outcome.CorrectedUnit, StringComparison.Ordinal)
        && candidate.OriginalExtractRevisionId == outcome.OriginalExtractRevisionId
        && candidate.OriginalExtractBrix == outcome.OriginalExtractBrix
        && string.Equals(
            candidate.UnavailableReason,
            outcome.UnavailableReason,
            StringComparison.Ordinal
        );
}
