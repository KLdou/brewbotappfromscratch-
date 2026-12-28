using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewMeasurementWriteRepository
{
    private async Task<(
        BrewMeasurementSelectionResult? Payload,
        CommandError? Error
    )> LoadAndVerifySelectionReplayAsync(
        Guid ownerId,
        Guid operationId,
        DateTimeOffset committedAt,
        ChangeBrewMeasurementSelectionCommand command,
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
            var (mainRow, linkRows, auditShapeError) = PartitionAndValidateOperationAudits(
                audits,
                selectionChangeOperationKind,
                command.MeasurementId,
                committedUtc
            );
            if (auditShapeError is not null)
            {
                return (null, auditShapeError);
            }

            if (
                !BrewMeasurementSelectionAuditSnapshots.TryParseSelectionAudit(
                    mainRow!.Details,
                    operationId,
                    committedAt,
                    out var parsed
                )
                || parsed is null
                || parsed.Result.BrewSessionId != command.BrewSessionId
                || parsed.Result.MeasurementId != command.MeasurementId
                || parsed.Result.RevisionId != command.ExpectedCurrentRevisionId
                || !string.Equals(parsed.Result.Role, command.Role, StringComparison.Ordinal)
                || !string.Equals(parsed.Result.Action, command.Action, StringComparison.Ordinal)
                || parsed.Result.SessionConcurrencyVersion
                    != command.ExpectedSessionConcurrencyVersion + 1
                || parsed.WasConfirmed != (command.ConfirmedPreviewHash is not null)
                || !string.Equals(
                    parsed.ConfirmedPreviewHash,
                    command.ConfirmedPreviewHash,
                    StringComparison.Ordinal
                )
                || !DoesSelectionAuditMatchSemantics(parsed.Result, parsed.WasConfirmed, command)
                || !AreAuditLinksExact(
                    parsed.SchemaVersion,
                    parsed.CreatedCorrectionCount,
                    parsed.Result.Corrections,
                    linkRows!
                )
            )
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            var evidenceError = await this.ValidateSelectionOrCorrectionConfirmationEvidenceAsync(
                ownerId,
                operationId,
                committedUtc,
                command.ConfirmedPreviewHash,
                allowConfirmed: true,
                cancellationToken
            );
            if (evidenceError is not null)
            {
                return (null, evidenceError);
            }

            var revisionIds = new HashSet<Guid> { command.ExpectedCurrentRevisionId };
            if (parsed.Result.PreviousSelection is not null)
            {
                revisionIds.Add(parsed.Result.PreviousSelection.RevisionId);
            }

            if (parsed.Result.CurrentSelection is not null)
            {
                revisionIds.Add(parsed.Result.CurrentSelection.RevisionId);
            }

            foreach (var c in parsed.Result.Corrections)
            {
                revisionIds.Add(c.MeasurementRevisionId);
                if (c.OriginalExtractRevisionId.HasValue)
                {
                    revisionIds.Add(c.OriginalExtractRevisionId.Value);
                }
            }

            var (revisionsById, revErr) = await this.LoadAndValidateHistoricalRevisionsAsync(
                ownerId,
                command.BrewSessionId,
                revisionIds,
                cancellationToken
            );
            if (revErr is not null)
            {
                return (null, revErr);
            }

            var targetRev = revisionsById![command.ExpectedCurrentRevisionId];
            if (targetRev.MeasurementId != command.MeasurementId)
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            if (
                (
                    parsed.Result.PreviousSelection is not null
                    && !DoesSnapshotMatchHistoricalRevision(
                        parsed.Result.PreviousSelection,
                        revisionsById[parsed.Result.PreviousSelection.RevisionId]
                    )
                )
                || (
                    parsed.Result.CurrentSelection is not null
                    && !DoesSnapshotMatchHistoricalRevision(
                        parsed.Result.CurrentSelection,
                        revisionsById[parsed.Result.CurrentSelection.RevisionId]
                    )
                )
            )
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            var corrErr = await this.ValidateHistoricalCorrectionsAndSemanticsAsync(
                ownerId,
                command.BrewSessionId,
                committedUtc,
                parsed.Result.Corrections,
                revisionsById,
                cancellationToken
            );
            if (corrErr is not null)
            {
                return (null, corrErr);
            }

            if (
                !ValidateSelectionDependentCorrections(
                    command,
                    parsed.Result.Corrections,
                    revisionsById
                )
            )
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            return (parsed.Result, null);
        }
        finally
        {
            foreach (var row in audits)
            {
                row.Details?.Dispose();
            }
        }
    }

    private async Task<(
        BrewMeasurementCorrectionResult? Payload,
        CommandError? Error
    )> LoadAndVerifyCorrectionReplayAsync(
        Guid ownerId,
        Guid operationId,
        DateTimeOffset committedAt,
        CorrectBrewMeasurementCommand command,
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
            var (mainRow, linkRows, auditShapeError) = PartitionAndValidateOperationAudits(
                audits,
                correctOperationKind,
                command.MeasurementId,
                committedUtc
            );
            if (auditShapeError is not null)
            {
                return (null, auditShapeError);
            }

            if (
                !BrewMeasurementSelectionAuditSnapshots.TryParseCorrectionAudit(
                    mainRow!.Details,
                    operationId,
                    committedAt,
                    out var parsed
                )
                || parsed is null
                || parsed.Result.BrewSessionId != command.BrewSessionId
                || parsed.Result.MeasurementId != command.MeasurementId
                || parsed.Result.RevisionId != command.ExpectedCurrentRevisionId
                || parsed.Result.SessionConcurrencyVersion
                    != command.ExpectedSessionConcurrencyVersion + 1
                || parsed.Result.Corrections.Count != 1
                || parsed.Result.Corrections[0].MeasurementRevisionId
                    != command.ExpectedCurrentRevisionId
                || !AreAuditLinksExact(
                    parsed.SchemaVersion,
                    parsed.CreatedCorrectionCount,
                    parsed.Result.Corrections,
                    linkRows!
                )
            )
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            var evidenceError = await this.ValidateSelectionOrCorrectionConfirmationEvidenceAsync(
                ownerId,
                operationId,
                committedUtc,
                expectedConfirmedPreviewHash: null,
                allowConfirmed: false,
                cancellationToken
            );
            if (evidenceError is not null)
            {
                return (null, evidenceError);
            }

            var revisionIds = new HashSet<Guid> { command.ExpectedCurrentRevisionId };
            foreach (var c in parsed.Result.Corrections)
            {
                revisionIds.Add(c.MeasurementRevisionId);
                if (c.OriginalExtractRevisionId.HasValue)
                {
                    revisionIds.Add(c.OriginalExtractRevisionId.Value);
                }
            }

            var (revisionsById, revErr) = await this.LoadAndValidateHistoricalRevisionsAsync(
                ownerId,
                command.BrewSessionId,
                revisionIds,
                cancellationToken
            );
            if (revErr is not null)
            {
                return (null, revErr);
            }

            if (
                revisionsById![command.ExpectedCurrentRevisionId].MeasurementId
                != command.MeasurementId
            )
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            var corrErr = await this.ValidateHistoricalCorrectionsAndSemanticsAsync(
                ownerId,
                command.BrewSessionId,
                committedUtc,
                parsed.Result.Corrections,
                revisionsById,
                cancellationToken
            );
            if (corrErr is not null)
            {
                return (null, corrErr);
            }

            return (parsed.Result, null);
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
        OperationAuditRowProjection? MainRow,
        List<OperationAuditRowProjection>? LinkRows,
        CommandError? Error
    ) PartitionAndValidateOperationAudits(
        IReadOnlyList<OperationAuditRowProjection> audits,
        string expectedMainAction,
        Guid expectedMeasurementId,
        DateTimeOffset committedUtc
    )
    {
        OperationAuditRowProjection? mainRow = null;
        var linkRows = new List<OperationAuditRowProjection>();
        var seenLinkEntityIds = new HashSet<Guid>();

        foreach (var row in audits)
        {
            if (
                string.Equals(row.EntityKind, auditEntityKind, StringComparison.Ordinal)
                && string.Equals(row.Action, expectedMainAction, StringComparison.Ordinal)
            )
            {
                if (
                    mainRow is not null
                    || row.EntityId != expectedMeasurementId
                    || row.CreatedAt.ToUniversalTime() != committedUtc
                )
                {
                    return (
                        null,
                        null,
                        new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                    );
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
                return (
                    null,
                    null,
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            linkRows.Add(row);
        }

        if (mainRow is null)
        {
            return (null, null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
        }

        return (mainRow, linkRows, null);
    }

    private static bool AreAuditLinksExact(
        int schemaVersion,
        int? createdCorrectionCount,
        IReadOnlyList<BrewMeasurementCorrection> corrections,
        IReadOnlyList<OperationAuditRowProjection> linkRows
    )
    {
        if (schemaVersion == 1)
        {
            return !createdCorrectionCount.HasValue && linkRows.Count == 0;
        }

        if (
            schemaVersion != 2
            || createdCorrectionCount != corrections.Count
            || linkRows.Count != corrections.Count
        )
        {
            return false;
        }

        var expectedIds = corrections.Select(c => c.CorrectionId).ToHashSet();
        var actualIds = linkRows.Select(l => l.EntityId).ToHashSet();
        return expectedIds.Count == corrections.Count && expectedIds.SetEquals(actualIds);
    }

    private async Task<CommandError?> ValidateSelectionOrCorrectionConfirmationEvidenceAsync(
        Guid ownerId,
        Guid operationId,
        DateTimeOffset committedUtc,
        string? expectedConfirmedPreviewHash,
        bool allowConfirmed,
        CancellationToken cancellationToken
    )
    {
        var evidenceRows = await BuildOperationConfirmationEvidenceQueryable(
                this.unitOfWork.GetTable<DomainOperationRow>(),
                ownerId,
                operationId
            )
            .Take(2)
            .ToListAsync(cancellationToken);

        if (evidenceRows.Count != 1)
        {
            return new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey");
        }

        var ev = evidenceRows[0];
        var hasPreviewHash = ev.ConfirmedPreviewHash is not null;
        var hasConfirmedAt = ev.ConfirmedAt.HasValue;
        var hasSourceMessage = ev.HasConfirmationSourceMessageId;
        var hasCallbackDigest = ev.HasConfirmationCallbackDigest;
        var allEmpty =
            !hasPreviewHash && !hasConfirmedAt && !hasSourceMessage && !hasCallbackDigest;

        if (expectedConfirmedPreviewHash is null)
        {
            return allEmpty
                ? null
                : new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey");
        }

        // No legacy empty-columns exception for ChangeSelection (unlike pre-563514c Revise).
        var confirmedUtc = hasConfirmedAt ? ev.ConfirmedAt!.Value.ToUniversalTime() : default;
        if (
            !allowConfirmed
            || !hasPreviewHash
            || !string.Equals(
                ev.ConfirmedPreviewHash,
                expectedConfirmedPreviewHash,
                StringComparison.Ordinal
            )
            || !hasConfirmedAt
            || confirmedUtc > committedUtc
            || (committedUtc - confirmedUtc) >= confirmationLifetime
            || hasSourceMessage == hasCallbackDigest
            || (hasSourceMessage && ev.HasEmptyConfirmationSourceMessageId)
            || (hasCallbackDigest && !ev.HasValidConfirmationCallbackDigestLength)
        )
        {
            return new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey");
        }

        return null;
    }

    private async Task<(
        Dictionary<Guid, HistoricalRevisionSnapshotProjection>? ById,
        CommandError? Error
    )> LoadAndValidateHistoricalRevisionsAsync(
        Guid ownerId,
        Guid sessionId,
        IReadOnlyCollection<Guid> revisionIds,
        CancellationToken cancellationToken
    )
    {
        var rows = await BuildHistoricalRevisionsBatchQueryable(
                this.unitOfWork.GetTable<MeasurementRevisionRow>(),
                this.unitOfWork.GetTable<BrewMeasurementRow>(),
                ownerId,
                sessionId,
                revisionIds
            )
            .ToListAsync(cancellationToken);

        var byId = new Dictionary<Guid, HistoricalRevisionSnapshotProjection>(rows.Count);
        foreach (var row in rows)
        {
            if (
                !byId.TryAdd(row.RevisionId, row)
                || row.MeasurementKind is null
                || row.BrewSessionId != sessionId
                || row.RevisionNumber < 1
                || row.IsVoid
            )
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }
        }

        if (byId.Count != revisionIds.Count)
        {
            return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
        }

        return (byId, null);
    }

    private async Task<CommandError?> ValidateHistoricalCorrectionsAndSemanticsAsync(
        Guid ownerId,
        Guid sessionId,
        DateTimeOffset committedUtc,
        IReadOnlyList<BrewMeasurementCorrection> corrections,
        IReadOnlyDictionary<Guid, HistoricalRevisionSnapshotProjection> revisionsById,
        CancellationToken cancellationToken
    )
    {
        if (corrections.Count == 0)
        {
            return null;
        }

        var ids = corrections.Select(c => c.CorrectionId).ToHashSet();
        if (ids.Count != corrections.Count)
        {
            return new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey");
        }

        var rows = await BuildHistoricalCorrectionsBatchQueryable(
                this.unitOfWork.GetTable<MeasurementCorrectionRow>(),
                ownerId,
                sessionId,
                ids
            )
            .ToListAsync(cancellationToken);

        var byId = new Dictionary<Guid, HistoricalCorrectionRowProjection>(rows.Count);
        foreach (var row in rows)
        {
            if (!byId.TryAdd(row.Id, row))
            {
                return new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey");
            }
        }

        if (byId.Count != corrections.Count)
        {
            return new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey");
        }

        foreach (var dto in corrections)
        {
            if (
                !byId.TryGetValue(dto.CorrectionId, out var row)
                || row.MeasurementRevisionId != dto.MeasurementRevisionId
                || !string.Equals(row.FormulaKey, dto.FormulaKey, StringComparison.Ordinal)
                || !string.Equals(row.FormulaVersion, dto.FormulaVersion, StringComparison.Ordinal)
                || !string.Equals(row.State, dto.State, StringComparison.Ordinal)
                || row.CorrectedValue != dto.CorrectedValue
                || !string.Equals(row.CorrectedUnit, dto.CorrectedUnit, StringComparison.Ordinal)
                || row.OriginalExtractRevisionId != dto.OriginalExtractRevisionId
                || row.OriginalExtractBrix != dto.OriginalExtractBrix
                || !string.Equals(
                    row.UnavailableReason,
                    dto.UnavailableReason,
                    StringComparison.Ordinal
                )
                || row.CreatedAt.ToUniversalTime() != dto.CreatedAt.ToUniversalTime()
                || row.CreatedAt.ToUniversalTime() != committedUtc
                || !IsCorrectionSemanticallyValid(dto, revisionsById)
            )
            {
                return new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey");
            }
        }

        return null;
    }

    private static bool DoesSnapshotMatchHistoricalRevision(
        BrewMeasurementSelectionSnapshot snapshot,
        HistoricalRevisionSnapshotProjection revision
    ) =>
        revision.MeasurementKind is not null
        && snapshot.MeasurementId == revision.MeasurementId
        && snapshot.RevisionId == revision.RevisionId
        && snapshot.RevisionNumber == revision.RevisionNumber
        && string.Equals(snapshot.Kind, revision.MeasurementKind, StringComparison.Ordinal)
        && snapshot.RawValue == revision.RawValue
        && string.Equals(snapshot.RawUnit, revision.RawUnit, StringComparison.Ordinal)
        && string.Equals(snapshot.Method, revision.Method, StringComparison.Ordinal)
        && string.Equals(snapshot.Stage, revision.Stage, StringComparison.Ordinal)
        && string.Equals(
            snapshot.FermentationContext,
            revision.FermentationContext,
            StringComparison.Ordinal
        );

    private static bool IsCorrectionSemanticallyValid(
        BrewMeasurementCorrection dto,
        IReadOnlyDictionary<Guid, HistoricalRevisionSnapshotProjection> revisionsById
    )
    {
        var rev = revisionsById[dto.MeasurementRevisionId];
        var isDependentFg = IsDependentFgRefractometer(
            rev.MeasurementKind!,
            rev.Method,
            rev.FermentationContext
        );

        if (dto.OriginalExtractRevisionId.HasValue)
        {
            if (!isDependentFg)
            {
                return false;
            }

            var ogRev = revisionsById[dto.OriginalExtractRevisionId.Value];
            if (
                ogRev.MeasurementId == rev.MeasurementId
                || !BrewMeasurementRoleRules.IsCompatible(
                    "OG",
                    ogRev.MeasurementKind!,
                    ogRev.Stage,
                    ogRev.FermentationContext
                )
            )
            {
                return false;
            }
        }
        else if (dto.OriginalExtractBrix.HasValue)
        {
            return false;
        }

        if (string.Equals(dto.State, "Calculated", StringComparison.Ordinal))
        {
            if (
                !dto.CorrectedValue.HasValue
                || dto.CorrectedUnit is null
                || dto.UnavailableReason is not null
            )
            {
                return false;
            }

            var requiresBrixRawUnit =
                string.Equals(dto.FormulaVersion, "1.0.0", StringComparison.Ordinal)
                && (
                    string.Equals(dto.FormulaKey, "refractometer_wcf", StringComparison.Ordinal)
                    || string.Equals(
                        dto.FormulaKey,
                        "refractometer_terrill_cubic",
                        StringComparison.Ordinal
                    )
                );
            if (
                requiresBrixRawUnit && !string.Equals(rev.RawUnit, "Brix", StringComparison.Ordinal)
            )
            {
                return false;
            }

            if (string.Equals(rev.MeasurementKind, "Volume", StringComparison.Ordinal))
            {
                return string.Equals(dto.CorrectedUnit, "ml", StringComparison.Ordinal)
                    && !dto.OriginalExtractRevisionId.HasValue
                    && !dto.OriginalExtractBrix.HasValue;
            }

            if (string.Equals(rev.MeasurementKind, "Density", StringComparison.Ordinal))
            {
                if (string.Equals(rev.Method, "Hydrometer", StringComparison.Ordinal))
                {
                    return string.Equals(dto.CorrectedUnit, "SG", StringComparison.Ordinal)
                        && !dto.OriginalExtractRevisionId.HasValue
                        && !dto.OriginalExtractBrix.HasValue;
                }

                if (string.Equals(rev.Method, "Refractometer", StringComparison.Ordinal))
                {
                    if (
                        string.Equals(
                            rev.FermentationContext,
                            "BeforeAlcohol",
                            StringComparison.Ordinal
                        )
                    )
                    {
                        return string.Equals(dto.CorrectedUnit, "Brix", StringComparison.Ordinal)
                            && !dto.OriginalExtractRevisionId.HasValue
                            && !dto.OriginalExtractBrix.HasValue;
                    }

                    if (
                        string.Equals(
                            rev.FermentationContext,
                            "AlcoholPresent",
                            StringComparison.Ordinal
                        )
                    )
                    {
                        return string.Equals(dto.CorrectedUnit, "SG", StringComparison.Ordinal)
                            && dto.OriginalExtractRevisionId.HasValue
                            && dto.OriginalExtractBrix.HasValue;
                    }
                }
            }

            return false;
        }

        if (string.Equals(dto.State, "Unavailable", StringComparison.Ordinal))
        {
            return !dto.CorrectedValue.HasValue
                && dto.CorrectedUnit is null
                && !string.IsNullOrWhiteSpace(dto.UnavailableReason);
        }

        return false;
    }

    private static bool ValidateSelectionDependentCorrections(
        ChangeBrewMeasurementSelectionCommand command,
        IReadOnlyList<BrewMeasurementCorrection> corrections,
        IReadOnlyDictionary<Guid, HistoricalRevisionSnapshotProjection> revisionsById
    )
    {
        var isSet = string.Equals(command.Action, "Set", StringComparison.Ordinal);
        var isOg = string.Equals(command.Role, "OG", StringComparison.Ordinal);

        if (isSet)
        {
            if (corrections[0].MeasurementRevisionId != command.ExpectedCurrentRevisionId)
            {
                return false;
            }

            if (isOg && corrections.Count == 2)
            {
                var dep = corrections[1];
                var depRev = revisionsById[dep.MeasurementRevisionId];
                if (
                    depRev.MeasurementId == command.MeasurementId
                    || !IsDependentFgRefractometer(
                        depRev.MeasurementKind!,
                        depRev.Method,
                        depRev.FermentationContext
                    )
                    || !BrewMeasurementRoleRules.IsCompatible(
                        "FG",
                        depRev.MeasurementKind!,
                        depRev.Stage,
                        depRev.FermentationContext
                    )
                )
                {
                    return false;
                }

                if (
                    dep.OriginalExtractRevisionId.HasValue
                    && dep.OriginalExtractRevisionId.Value != command.ExpectedCurrentRevisionId
                )
                {
                    return false;
                }

                if (
                    string.Equals(dep.State, "Calculated", StringComparison.Ordinal)
                    && (
                        dep.OriginalExtractRevisionId != command.ExpectedCurrentRevisionId
                        || !dep.OriginalExtractBrix.HasValue
                    )
                )
                {
                    return false;
                }

                if (dep.OriginalExtractBrix.HasValue)
                {
                    var ogCorr = corrections[0];
                    if (
                        !string.Equals(ogCorr.State, "Calculated", StringComparison.Ordinal)
                        || dep.OriginalExtractRevisionId != command.ExpectedCurrentRevisionId
                    )
                    {
                        return false;
                    }

                    if (
                        string.Equals(ogCorr.CorrectedUnit, "Brix", StringComparison.Ordinal)
                        && (
                            !ogCorr.CorrectedValue.HasValue
                            || dep.OriginalExtractBrix.Value != ogCorr.CorrectedValue.Value
                        )
                    )
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        // Clear
        if (isOg && corrections.Count == 1)
        {
            var dep = corrections[0];
            var depRev = revisionsById[dep.MeasurementRevisionId];
            return depRev.MeasurementId != command.MeasurementId
                && IsDependentFgRefractometer(
                    depRev.MeasurementKind!,
                    depRev.Method,
                    depRev.FermentationContext
                )
                && BrewMeasurementRoleRules.IsCompatible(
                    "FG",
                    depRev.MeasurementKind!,
                    depRev.Stage,
                    depRev.FermentationContext
                )
                && string.Equals(dep.State, "Unavailable", StringComparison.Ordinal)
                && !dep.OriginalExtractRevisionId.HasValue
                && !dep.OriginalExtractBrix.HasValue;
        }

        return true;
    }
}
