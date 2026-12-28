using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewActualResultWriteRepository
{
    private async Task<(
        BrewActualResultCommandResult? Payload,
        CommandError? Error
    )> LoadAndVerifyReplayAsync(
        Guid ownerId,
        Guid operationId,
        DateTimeOffset committedAt,
        RecalculateBrewActualResultCommand command,
        CancellationToken cancellationToken
    )
    {
        var audits = await BuildOperationAuditsQueryable(
                this.unitOfWork.GetTable<DomainAuditRow>(),
                ownerId,
                operationId
            )
            .ToListAsync(cancellationToken);

        try
        {
            var committedUtc = committedAt.ToUniversalTime();
            var (mainRow, linkRows, partitionError) = PartitionAndValidateAudits(
                audits,
                committedUtc
            );
            if (partitionError is not null || mainRow is null || linkRows is null)
            {
                return (null, partitionError ?? ReplayInvalidData());
            }

            if (
                !BrewActualResultAuditSnapshots.TryParseRecalculateAudit(
                    mainRow.Details,
                    committedAt,
                    out var parsed
                )
                || parsed is null
                || parsed.CalculationId != mainRow.EntityId
                || parsed.BrewSessionId != command.BrewSessionId
                || parsed.ExpectedSessionConcurrencyVersion
                    != command.ExpectedSessionConcurrencyVersion
                || parsed.SessionConcurrencyVersion
                    != command.ExpectedSessionConcurrencyVersion + 1L
            )
            {
                return (null, ReplayInvalidData());
            }

            if (linkRows.Count != parsed.CreatedCorrectionIds.Count)
            {
                return (null, ReplayInvalidData());
            }

            var expectedCreatedCorrectionSet = parsed.CreatedCorrectionIds.ToHashSet();
            var actualLinkEntitySet = linkRows.Select(l => l.EntityId).ToHashSet();
            if (
                expectedCreatedCorrectionSet.Count != parsed.CreatedCorrectionIds.Count
                || !expectedCreatedCorrectionSet.SetEquals(actualLinkEntitySet)
            )
            {
                return (null, ReplayInvalidData());
            }

            var calc = await BuildReplayCalculationQueryable(
                    this.unitOfWork.GetTable<BrewCalculationRow>(),
                    ownerId,
                    parsed.CalculationId
                )
                .SingleOrDefaultAsync(cancellationToken);

            if (
                calc is null
                || !DoesCalculationMatchAudit(calc, ownerId, command, committedUtc, parsed)
            )
            {
                return (null, ReplayInvalidData());
            }

            var measRows = await BuildReplayMeasurementInputsBatchQueryable(
                    this.unitOfWork.GetTable<CalculationMeasurementInputRow>(),
                    this.unitOfWork.GetTable<MeasurementRevisionRow>(),
                    this.unitOfWork.GetTable<MeasurementCorrectionRow>(),
                    ownerId,
                    parsed.CalculationId
                )
                .ToListAsync(cancellationToken);

            if (
                !TryBuildMeasurementInputs(
                    measRows,
                    ownerId,
                    command.BrewSessionId,
                    parsed.CalculationId,
                    committedUtc,
                    parsed.SchemaVersion,
                    parsed.MeasurementInputs,
                    expectedCreatedCorrectionSet,
                    out var measurementInputs,
                    out var matchedCorrectionIds
                )
            )
            {
                return (null, ReplayInvalidData());
            }

            if (!expectedCreatedCorrectionSet.IsSubsetOf(matchedCorrectionIds))
            {
                return (null, ReplayInvalidData());
            }

            if (parsed.CreatedCorrectionIds.Count > 0)
            {
                var createdCorrectionRows = await BuildCreatedCorrectionsBatchQueryable(
                        this.unitOfWork.GetTable<MeasurementCorrectionRow>(),
                        ownerId,
                        command.BrewSessionId,
                        parsed.CreatedCorrectionIds
                    )
                    .ToListAsync(cancellationToken);

                if (
                    createdCorrectionRows.Count != parsed.CreatedCorrectionIds.Count
                    || createdCorrectionRows.Any(c =>
                        c.UserId != ownerId
                        || c.BrewSessionId != command.BrewSessionId
                        || c.MeasurementRevisionId == Guid.Empty
                        || c.CreatedAt.ToUniversalTime() != committedUtc
                    )
                    || !createdCorrectionRows
                        .Select(c => c.Id)
                        .ToHashSet()
                        .SetEquals(expectedCreatedCorrectionSet)
                )
                {
                    return (null, ReplayInvalidData());
                }
            }

            var usageRows = await BuildReplayUsageInputsBatchQueryable(
                    this.unitOfWork.GetTable<CalculationUsageInputRow>(),
                    this.unitOfWork.GetTable<BrewUsageRevisionRow>(),
                    ownerId,
                    parsed.CalculationId
                )
                .ToListAsync(cancellationToken);

            if (
                !TryBuildUsageInputs(
                    usageRows,
                    ownerId,
                    command.BrewSessionId,
                    parsed.CalculationId,
                    parsed.SchemaVersion,
                    parsed.UsageInputs,
                    out var usageInputs
                )
            )
            {
                return (null, ReplayInvalidData());
            }

            var snapshot = new BrewActualResultSnapshot(
                EngineVersion: calc.EngineVersion,
                EffectiveEfficiencyPercent: calc.EffectiveEfficiencyPercent,
                EffectiveEfficiencyBasis: calc.EffectiveEfficiencyBasis,
                EfficiencySource: calc.EfficiencySource,
                PreBoilMl: calc.PreBoilMl,
                PostBoilMl: calc.PostBoilMl,
                IntoFermenterMl: calc.IntoFermenterMl,
                PackagedMl: calc.PackagedMl,
                PredictedIntoFermenterMl: calc.PredictedIntoFermenterMl,
                Ibu: calc.Ibu,
                IbuMethod: calc.IbuMethod,
                IbuFormulaVersion: calc.IbuFormulaVersion,
                ColorEbc: calc.ColorEbc,
                OgBrix: calc.OgBrix,
                FgBrix: calc.FgBrix,
                AbvPercent: calc.AbvPercent,
                AbvMethod: calc.AbvMethod,
                AbvFormulaVersion: calc.AbvFormulaVersion,
                BoilStepId: calc.BoilStepId,
                BoilStepVersion: calc.BoilStepVersion,
                BoilStepStatus: calc.BoilStepStatus,
                BoilStartedAt: calc.BoilStartedAt?.ToUniversalTime(),
                BoilEndedAt: calc.BoilEndedAt?.ToUniversalTime(),
                MissingInputCodes: calc.MissingInputCodes.ToArray(),
                MeasurementInputs: measurementInputs,
                UsageInputs: usageInputs
            );

            var payload = new BrewActualResultCommandResult(
                BrewSessionId: command.BrewSessionId,
                SessionConcurrencyVersion: calc.SessionVersion!.Value,
                OperationId: operationId,
                CommittedAt: committedAt,
                WasReplayed: true,
                CalculationId: calc.Id,
                PreviousCalculationId: parsed.PreviousCalculationId,
                Snapshot: snapshot,
                CreatedCorrectionIds: parsed.CreatedCorrectionIds
            );

            return (payload, null);
        }
        finally
        {
            foreach (var row in audits)
            {
                row.Details?.Dispose();
            }
        }
    }

    private static (
        OperationActualResultAuditRowProjection? MainRow,
        List<OperationActualResultAuditRowProjection>? LinkRows,
        CommandError? Error
    ) PartitionAndValidateAudits(
        IReadOnlyList<OperationActualResultAuditRowProjection> audits,
        DateTimeOffset committedUtc
    )
    {
        OperationActualResultAuditRowProjection? mainRow = null;
        var linkRows = new List<OperationActualResultAuditRowProjection>();
        var seenLinkEntityIds = new HashSet<Guid>();

        foreach (var row in audits)
        {
            if (
                string.Equals(row.EntityKind, auditEntityKind, StringComparison.Ordinal)
                && string.Equals(row.Action, operationKind, StringComparison.Ordinal)
            )
            {
                if (
                    mainRow is not null
                    || row.EntityId == Guid.Empty
                    || row.CreatedAt.ToUniversalTime() != committedUtc
                )
                {
                    return (null, null, ReplayInvalidData());
                }

                mainRow = row;
                continue;
            }

            if (
                !string.Equals(
                    row.EntityKind,
                    BrewMeasurementCorrectionAuditLinks.EntityKind,
                    StringComparison.Ordinal
                )
                || !string.Equals(
                    row.Action,
                    BrewMeasurementCorrectionAuditLinks.CreatedAction,
                    StringComparison.Ordinal
                )
                || row.Details is not null
                || row.EntityId == Guid.Empty
                || row.CreatedAt.ToUniversalTime() != committedUtc
                || !seenLinkEntityIds.Add(row.EntityId)
            )
            {
                return (null, null, ReplayInvalidData());
            }

            linkRows.Add(row);
        }

        if (mainRow is null)
        {
            return (null, null, ReplayInvalidData());
        }

        return (mainRow, linkRows, null);
    }

    private static bool DoesCalculationMatchAudit(
        ReplayCalculationProjection calc,
        Guid ownerId,
        RecalculateBrewActualResultCommand command,
        DateTimeOffset committedUtc,
        BrewActualResultAuditSnapshots.ParsedRecalculateAudit parsed
    )
    {
        if (
            calc.Id != parsed.CalculationId
            || calc.UserId != ownerId
            || calc.BrewPlanId == Guid.Empty
            || calc.PlanRevisionId == Guid.Empty
            || calc.BrewSessionId != command.BrewSessionId
            || !string.Equals(calc.Scope, "ActualResult", StringComparison.Ordinal)
            || calc.PlanVersion < 1L
            || calc.SessionVersion != command.ExpectedSessionConcurrencyVersion + 1L
            || calc.CreatedAt.ToUniversalTime() != committedUtc
            || !string.Equals(calc.EngineVersion, parsed.EngineVersion, StringComparison.Ordinal)
            || !string.Equals(
                calc.EfficiencySource,
                parsed.EfficiencySource,
                StringComparison.Ordinal
            )
            || calc.EffectiveEfficiencyPercent != parsed.EffectiveEfficiencyPercent
            || !string.Equals(
                calc.EffectiveEfficiencyBasis,
                parsed.EffectiveEfficiencyBasis,
                StringComparison.Ordinal
            )
            || calc.PreBoilMl != parsed.PreBoilMl
            || calc.PostBoilMl != parsed.PostBoilMl
            || calc.IntoFermenterMl != parsed.IntoFermenterMl
            || calc.PackagedMl != parsed.PackagedMl
            || calc.PredictedIntoFermenterMl != parsed.PredictedIntoFermenterMl
            || calc.Ibu != parsed.Ibu
            || !string.Equals(calc.IbuMethod, parsed.IbuMethod, StringComparison.Ordinal)
            || !string.Equals(
                calc.IbuFormulaVersion,
                parsed.IbuFormulaVersion,
                StringComparison.Ordinal
            )
            || calc.ColorEbc != parsed.ColorEbc
            || calc.OgBrix != parsed.OgBrix
            || calc.FgBrix != parsed.FgBrix
            || calc.AbvPercent != parsed.AbvPercent
            || !string.Equals(calc.AbvMethod, parsed.AbvMethod, StringComparison.Ordinal)
            || !string.Equals(
                calc.AbvFormulaVersion,
                parsed.AbvFormulaVersion,
                StringComparison.Ordinal
            )
            || calc.BoilStepId != parsed.BoilStepId
            || calc.BoilStepVersion != parsed.BoilStepVersion
            || !string.Equals(calc.BoilStepStatus, parsed.BoilStepStatus, StringComparison.Ordinal)
            || calc.BoilStartedAt?.ToUniversalTime() != parsed.BoilStartedAt
            || calc.BoilEndedAt?.ToUniversalTime() != parsed.BoilEndedAt
            || calc.MissingInputCodes is null
            || calc.MissingInputCodes.Any(string.IsNullOrWhiteSpace)
            || !calc.MissingInputCodes.SequenceEqual(
                parsed.MissingInputCodes,
                StringComparer.Ordinal
            )
        )
        {
            return false;
        }

        if (calc.BoilStepId is null)
        {
            return calc.BoilStepVersion is null
                && calc.BoilStepStatus is null
                && calc.BoilStartedAt is null
                && calc.BoilEndedAt is null;
        }

        return calc.BoilStepId != Guid.Empty
            && calc.BoilStepVersion >= 1L
            && !string.IsNullOrWhiteSpace(calc.BoilStepStatus)
            && (
                !calc.BoilStartedAt.HasValue
                || !calc.BoilEndedAt.HasValue
                || calc.BoilStartedAt.Value.ToUniversalTime()
                    <= calc.BoilEndedAt.Value.ToUniversalTime()
            );
    }

    private static bool TryBuildMeasurementInputs(
        IReadOnlyList<ReplayMeasurementInputProjection> rows,
        Guid ownerId,
        Guid sessionId,
        Guid calculationId,
        DateTimeOffset committedUtc,
        int schemaVersion,
        IReadOnlyList<BrewActualResultAuditSnapshots.AuditMeasurementInputKey> expectedKeys,
        HashSet<Guid> expectedCreatedCorrectionIds,
        out BrewActualResultMeasurementInput[] inputs,
        out HashSet<Guid> matchedCorrectionIds
    )
    {
        inputs = [];
        matchedCorrectionIds = new HashSet<Guid>();

        if (rows.Count != expectedKeys.Count)
        {
            return false;
        }

        var expectedByRole = expectedKeys.ToDictionary(k => k.Role, StringComparer.Ordinal);
        var seenRoles = new HashSet<string>(StringComparer.Ordinal);
        var seenMeasurementIds = new HashSet<Guid>();
        var seenRevisionIds = new HashSet<Guid>();
        var built = new List<BrewActualResultMeasurementInput>(rows.Count);

        foreach (var row in rows)
        {
            if (
                row.Id == Guid.Empty
                || row.UserId != ownerId
                || row.CalculationId != calculationId
                || row.BrewSessionId != sessionId
                || string.IsNullOrWhiteSpace(row.Role)
                || !seenRoles.Add(row.Role)
                || row.MeasurementRevisionId == Guid.Empty
                || !seenRevisionIds.Add(row.MeasurementRevisionId)
                || !row.CorrectionId.HasValue
                || row.CorrectionId.Value == Guid.Empty
                || row.MatchedRevisionId != row.MeasurementRevisionId
                || !row.RevisionMeasurementId.HasValue
                || row.RevisionMeasurementId.Value == Guid.Empty
                || !seenMeasurementIds.Add(row.RevisionMeasurementId.Value)
                || !row.RevisionNumber.HasValue
                || row.RevisionNumber.Value < 1
                || row.RevisionIsVoid != false
                || row.MatchedCorrectionId != row.CorrectionId.Value
                || string.IsNullOrWhiteSpace(row.CorrectionFormulaKey)
                || string.IsNullOrWhiteSpace(row.CorrectionFormulaVersion)
                || !row.CorrectionCreatedAt.HasValue
            )
            {
                return false;
            }

            if (
                !expectedByRole.TryGetValue(row.Role, out var expectedKey)
                || expectedKey.MeasurementId != row.RevisionMeasurementId.Value
                || expectedKey.MeasurementRevisionId != row.MeasurementRevisionId
                || expectedKey.CorrectionId != row.CorrectionId.Value
            )
            {
                return false;
            }

            if (
                expectedCreatedCorrectionIds.Contains(row.CorrectionId.Value)
                && row.CorrectionCreatedAt.Value.ToUniversalTime() != committedUtc
            )
            {
                return false;
            }

            if (!IsValidCorrectionRowState(row))
            {
                return false;
            }

            decimal? derivedExtractBrix = null;
            if (schemaVersion == BrewActualResultAuditSnapshots.CurrentSchemaVersion)
            {
                if (
                    expectedKey.Outcome is null
                    || !DoesCorrectionRowMatchAuditOutcome(row, expectedKey.Outcome)
                )
                {
                    return false;
                }

                derivedExtractBrix = expectedKey.Outcome.DerivedExtractBrix;
            }
            else if (expectedKey.Outcome is not null)
            {
                return false;
            }

            matchedCorrectionIds.Add(row.CorrectionId.Value);
            built.Add(
                new BrewActualResultMeasurementInput(
                    Role: row.Role,
                    MeasurementId: row.RevisionMeasurementId.Value,
                    MeasurementRevisionId: row.MeasurementRevisionId,
                    CorrectionId: row.CorrectionId.Value,
                    CorrectionOutcome: new BrewMeasurementCorrectionOutcome(
                        MeasurementRevisionId: row.MeasurementRevisionId,
                        FormulaKey: row.CorrectionFormulaKey!,
                        FormulaVersion: row.CorrectionFormulaVersion!,
                        State: row.CorrectionState!,
                        CorrectedValue: row.CorrectionCorrectedValue,
                        CorrectedUnit: row.CorrectionCorrectedUnit,
                        OriginalExtractRevisionId: row.CorrectionOriginalExtractRevisionId,
                        OriginalExtractBrix: row.CorrectionOriginalExtractBrix,
                        UnavailableReason: row.CorrectionUnavailableReason,
                        DerivedExtractBrix: derivedExtractBrix
                    )
                )
            );
        }

        if (
            schemaVersion == BrewActualResultAuditSnapshots.CurrentSchemaVersion
            && !HasConsistentOriginalExtractDependency(built)
        )
        {
            return false;
        }

        inputs = built.OrderBy(i => i.Role, StringComparer.Ordinal).ToArray();
        return true;
    }

    private static bool HasConsistentOriginalExtractDependency(
        IReadOnlyList<BrewActualResultMeasurementInput> built
    )
    {
        BrewActualResultMeasurementInput? fg = null;
        BrewActualResultMeasurementInput? og = null;

        foreach (var input in built)
        {
            if (string.Equals(input.Role, "FG", StringComparison.Ordinal))
            {
                fg = input;
            }
            else if (string.Equals(input.Role, "OG", StringComparison.Ordinal))
            {
                og = input;
            }
        }

        if (
            fg is null
            || !fg.CorrectionOutcome.OriginalExtractRevisionId.HasValue
            || !fg.CorrectionOutcome.OriginalExtractBrix.HasValue
        )
        {
            return true;
        }

        return og is not null
            && og.MeasurementRevisionId == fg.CorrectionOutcome.OriginalExtractRevisionId.Value
            && og.CorrectionOutcome.DerivedExtractBrix.HasValue
            && og.CorrectionOutcome.DerivedExtractBrix.Value
                == fg.CorrectionOutcome.OriginalExtractBrix.Value;
    }

    private static bool DoesCorrectionRowMatchAuditOutcome(
        ReplayMeasurementInputProjection row,
        BrewMeasurementCorrectionOutcome expected
    ) =>
        expected.MeasurementRevisionId == row.MeasurementRevisionId
        && string.Equals(row.CorrectionFormulaKey, expected.FormulaKey, StringComparison.Ordinal)
        && string.Equals(
            row.CorrectionFormulaVersion,
            expected.FormulaVersion,
            StringComparison.Ordinal
        )
        && string.Equals(row.CorrectionState, expected.State, StringComparison.Ordinal)
        && row.CorrectionCorrectedValue == expected.CorrectedValue
        && string.Equals(
            row.CorrectionCorrectedUnit,
            expected.CorrectedUnit,
            StringComparison.Ordinal
        )
        && row.CorrectionOriginalExtractRevisionId == expected.OriginalExtractRevisionId
        && row.CorrectionOriginalExtractBrix == expected.OriginalExtractBrix
        && string.Equals(
            row.CorrectionUnavailableReason,
            expected.UnavailableReason,
            StringComparison.Ordinal
        );

    private static bool IsValidCorrectionRowState(ReplayMeasurementInputProjection row)
    {
        if (string.Equals(row.CorrectionState, "Calculated", StringComparison.Ordinal))
        {
            return row.CorrectionCorrectedValue.HasValue
                && !string.IsNullOrWhiteSpace(row.CorrectionCorrectedUnit)
                && row.CorrectionUnavailableReason is null;
        }

        if (string.Equals(row.CorrectionState, "Unavailable", StringComparison.Ordinal))
        {
            return !row.CorrectionCorrectedValue.HasValue
                && row.CorrectionCorrectedUnit is null
                && !string.IsNullOrWhiteSpace(row.CorrectionUnavailableReason);
        }

        return false;
    }

    private static bool TryBuildUsageInputs(
        IReadOnlyList<ReplayUsageInputProjection> rows,
        Guid ownerId,
        Guid sessionId,
        Guid calculationId,
        int schemaVersion,
        IReadOnlyList<BrewActualResultAuditSnapshots.AuditUsageInputKey> expectedKeys,
        out BrewActualResultUsageInput[] inputs
    )
    {
        inputs = [];
        if (rows.Count != expectedKeys.Count)
        {
            return false;
        }

        var expectedByUsageId = expectedKeys.ToDictionary(k => k.UsageId);
        var seenUsageIds = new HashSet<Guid>();
        var seenRevisionIds = new HashSet<Guid>();
        var built = new List<BrewActualResultUsageInput>(rows.Count);

        foreach (var row in rows)
        {
            if (
                row.Id == Guid.Empty
                || row.UserId != ownerId
                || row.CalculationId != calculationId
                || row.BrewSessionId != sessionId
                || row.UsageRevisionId == Guid.Empty
                || !seenRevisionIds.Add(row.UsageRevisionId)
                || row.MatchedRevisionId != row.UsageRevisionId
                || !row.UsageId.HasValue
                || row.UsageId.Value == Guid.Empty
                || !seenUsageIds.Add(row.UsageId.Value)
                || !row.RevisionNumber.HasValue
                || row.RevisionNumber.Value < 1
                || row.RevisionIsVoid != false
                || string.IsNullOrWhiteSpace(row.EffectiveExtractAsIsPercentSource)
                || string.IsNullOrWhiteSpace(row.EffectiveAlphaAcidPercentSource)
                || string.IsNullOrWhiteSpace(row.EffectiveColorEbcSource)
            )
            {
                return false;
            }

            if (
                !expectedByUsageId.TryGetValue(row.UsageId.Value, out var expectedKey)
                || expectedKey.UsageRevisionId != row.UsageRevisionId
            )
            {
                return false;
            }

            if (schemaVersion == BrewActualResultAuditSnapshots.CurrentSchemaVersion)
            {
                if (
                    expectedKey.Values is null
                    || !DoesUsageRowMatchAuditValues(row, expectedKey.Values)
                )
                {
                    return false;
                }
            }
            else if (expectedKey.Values is not null)
            {
                return false;
            }

            built.Add(
                new BrewActualResultUsageInput(
                    UsageId: row.UsageId.Value,
                    UsageRevisionId: row.UsageRevisionId,
                    CanonicalAtCalculationId: row.CanonicalAtCalculationId,
                    IngredientReferenceId: row.IngredientReferenceId,
                    EffectiveExtractAsIsPercent: row.EffectiveExtractAsIsPercent,
                    EffectiveExtractAsIsPercentSource: row.EffectiveExtractAsIsPercentSource,
                    EffectiveAlphaAcidPercent: row.EffectiveAlphaAcidPercent,
                    EffectiveAlphaAcidPercentSource: row.EffectiveAlphaAcidPercentSource,
                    EffectiveColorEbc: row.EffectiveColorEbc,
                    EffectiveColorEbcSource: row.EffectiveColorEbcSource
                )
            );
        }

        inputs = built.OrderBy(i => i.UsageId.ToString("D"), StringComparer.Ordinal).ToArray();
        return true;
    }

    private static bool DoesUsageRowMatchAuditValues(
        ReplayUsageInputProjection row,
        BrewActualResultAuditSnapshots.AuditUsageInputValues expected
    ) =>
        row.CanonicalAtCalculationId == expected.CanonicalAtCalculationId
        && row.IngredientReferenceId == expected.IngredientReferenceId
        && row.EffectiveExtractAsIsPercent == expected.EffectiveExtractAsIsPercent
        && string.Equals(
            row.EffectiveExtractAsIsPercentSource,
            expected.EffectiveExtractAsIsPercentSource,
            StringComparison.Ordinal
        )
        && row.EffectiveAlphaAcidPercent == expected.EffectiveAlphaAcidPercent
        && string.Equals(
            row.EffectiveAlphaAcidPercentSource,
            expected.EffectiveAlphaAcidPercentSource,
            StringComparison.Ordinal
        )
        && row.EffectiveColorEbc == expected.EffectiveColorEbc
        && string.Equals(
            row.EffectiveColorEbcSource,
            expected.EffectiveColorEbcSource,
            StringComparison.Ordinal
        );

    private static CommandError ReplayInvalidData() =>
        new(CommandFailureKind.InvalidData, "IdempotencyKey");
}
