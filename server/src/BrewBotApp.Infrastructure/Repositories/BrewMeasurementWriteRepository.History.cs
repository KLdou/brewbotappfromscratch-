using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewMeasurementWriteRepository
{
    private async Task<CommandError?> ValidateReplayHistoryAndConfirmationAsync(
        Guid ownerId,
        Guid operationId,
        DateTimeOffset committedAt,
        Guid expectedSessionId,
        string? expectedConfirmedPreviewHash,
        bool isRevision,
        BrewMeasurementAuditSnapshots.ParsedMeasurementAudit parsed,
        CancellationToken cancellationToken
    )
    {
        var historyRows = await BuildCommittedOperationHistoryQueryable(
                this.unitOfWork.GetTable<MeasurementRevisionRow>(),
                this.unitOfWork.GetTable<BrewMeasurementRow>(),
                this.unitOfWork.GetTable<DomainOperationRow>(),
                ownerId,
                operationId
            )
            .Take(2)
            .ToListAsync(cancellationToken);

        if (historyRows.Count != 1)
        {
            return new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey");
        }

        var row = historyRows[0];
        var committedUtc = committedAt.ToUniversalTime();
        if (
            row.MeasurementKind is null
            || row.OperationId != operationId
            || row.BrewSessionId != expectedSessionId
            || row.BrewSessionId != parsed.Result.BrewSessionId
            || row.MeasurementId != parsed.Result.MeasurementId
            || row.RevisionId != parsed.Result.RevisionId
            || row.RevisionNumber != parsed.Result.RevisionNumber
            || row.CreatedAt.ToUniversalTime() != committedUtc
            || row.IsVoid
        )
        {
            return new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey");
        }

        var storedSnapshot = new BrewObservationSnapshot(
            row.MeasurementKind,
            row.RawValue,
            row.RawUnit,
            row.Stage,
            row.StepId,
            row.Method,
            row.DeviceId,
            row.DeviceNameSnapshot,
            row.TemperatureC,
            row.ObservedOn,
            row.ObservedAt?.ToUniversalTime(),
            row.ObservedTimeZone,
            row.TimePrecision,
            row.FermentationContext,
            row.InstrumentOffset,
            row.InstrumentOffsetUnit,
            row.CalibrationTemperatureC,
            row.WortCorrectionFactor,
            row.Notes
        );
        if (!AreSnapshotsEqual(storedSnapshot, parsed.Result.Observation))
        {
            return new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey");
        }

        if (
            !IsStoredConfirmationEvidenceConsistent(
                row,
                committedUtc,
                expectedConfirmedPreviewHash,
                isRevision
            )
        )
        {
            return new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey");
        }

        return null;
    }

    private static bool IsStoredConfirmationEvidenceConsistent(
        CommittedOperationHistoryProjection row,
        DateTimeOffset committedUtc,
        string? expectedConfirmedPreviewHash,
        bool isRevision
    )
    {
        var hasPreviewHash = row.ConfirmedPreviewHash is not null;
        var hasConfirmedAt = row.ConfirmedAt.HasValue;
        var hasSourceMessage = row.HasConfirmationSourceMessageId;
        var hasCallbackDigest = row.HasConfirmationCallbackDigest;
        var allEmpty =
            !hasPreviewHash && !hasConfirmedAt && !hasSourceMessage && !hasCallbackDigest;

        if (expectedConfirmedPreviewHash is null)
        {
            return allEmpty;
        }

        if (!isRevision)
        {
            return false;
        }

        // Legacy 8A confirmed Revise rows (before 563514c) stored the preview hash in audit JSON only.
        if (allEmpty)
        {
            return true;
        }

        var confirmedUtc = hasConfirmedAt ? row.ConfirmedAt!.Value.ToUniversalTime() : default;
        if (
            !hasPreviewHash
            || !string.Equals(
                row.ConfirmedPreviewHash,
                expectedConfirmedPreviewHash,
                StringComparison.Ordinal
            )
            || !hasConfirmedAt
            || confirmedUtc > committedUtc
            || (committedUtc - confirmedUtc) >= confirmationLifetime
            || hasSourceMessage == hasCallbackDigest
        )
        {
            return false;
        }

        return hasSourceMessage
            ? !row.HasEmptyConfirmationSourceMessageId
            : row.HasValidConfirmationCallbackDigestLength;
    }
}
