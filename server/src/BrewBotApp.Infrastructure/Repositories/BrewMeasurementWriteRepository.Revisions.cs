using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewMeasurementWriteRepository
{
    public async Task<CommandResult<BrewMeasurementWriteResult>> ReviseAsync(
        Guid ownerId,
        PreparedReviseBrewMeasurement command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(command);

        await using var transaction = await this.BeginCleanMeasurementTransactionAsync(
            cancellationToken
        );

        var (replayResult, beginError) = await this.TryBeginIdempotentOperationAsync(
            ownerId,
            command.Command.IdempotencyKey,
            reviseOperationKind,
            command.RequestHash,
            command.Command.BrewSessionId,
            command.Command.MeasurementId,
            command.Command.ExpectedSessionConcurrencyVersion,
            ToObservationInput(command.Command.Observation),
            command.Command.ConfirmedPreviewHash,
            isRevision: true,
            needsAccountLock: false,
            needsEquipmentLock: command.Command.Observation.DeviceId.HasValue,
            transaction,
            cancellationToken
        );
        if (beginError is not null)
        {
            return CommandResult<BrewMeasurementWriteResult>.Failure(beginError);
        }

        if (replayResult is not null)
        {
            return replayResult;
        }

        var (session, sessionError) = await this.LoadOwnedSessionForMeasurementMutationAsync(
            ownerId,
            command.Command.BrewSessionId,
            command.Command.ExpectedSessionConcurrencyVersion,
            cancellationToken
        );
        if (sessionError is not null)
        {
            return await RollbackCleanAndFailAsync(transaction, sessionError, cancellationToken);
        }

        this.DetachUnchangedMeasurement(ownerId, session!.Id, command.Command.MeasurementId);
        var measurement = await this
            .unitOfWork.GetTable<BrewMeasurementRow>()
            .SingleOrDefaultAsync(
                m =>
                    m.UserId == ownerId
                    && m.BrewSessionId == session!.Id
                    && m.Id == command.Command.MeasurementId,
                cancellationToken
            );
        if (measurement is null)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.NotFound, "MeasurementId"),
                cancellationToken
            );
        }

        if (measurement.ConcurrencyVersion == long.MaxValue)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "MeasurementId"),
                cancellationToken
            );
        }

        if (measurement.CurrentRevisionId is null)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.InvalidData, "CurrentRevisionId"),
                cancellationToken
            );
        }

        var currentRevisionId = measurement.CurrentRevisionId.Value;
        var currentRevision = await this
            .unitOfWork.GetTable<MeasurementRevisionRow>()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                r =>
                    r.UserId == ownerId
                    && r.BrewSessionId == session!.Id
                    && r.MeasurementId == measurement.Id
                    && r.Id == currentRevisionId,
                cancellationToken
            );
        if (currentRevision is null || currentRevision.RevisionNumber < 1)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.InvalidData, "CurrentRevisionId"),
                cancellationToken
            );
        }

        if (currentRevision.IsVoid)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "MeasurementId"),
                cancellationToken
            );
        }

        if (currentRevisionId != command.Command.ExpectedCurrentRevisionId)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "ExpectedCurrentRevisionId"),
                cancellationToken
            );
        }

        if (currentRevision.RevisionNumber == int.MaxValue)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "MeasurementId"),
                cancellationToken
            );
        }

        var hasLaterRevision = await BuildHasLaterMeasurementRevisionQueryable(
                this.unitOfWork.GetTable<MeasurementRevisionRow>(),
                ownerId,
                session.Id,
                measurement.Id,
                currentRevision.RevisionNumber
            )
            .AnyAsync(cancellationToken);
        if (hasLaterRevision)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.InvalidData, "CurrentRevisionId"),
                cancellationToken
            );
        }

        var obs = command.Command.Observation;
        if (!string.Equals(measurement.Kind, obs.Kind, StringComparison.Ordinal))
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "Kind"),
                cancellationToken
            );
        }

        var stepError = await this.ValidateOwnedStepAsync(
            ownerId,
            session!.Id,
            obs.StepId,
            cancellationToken
        );
        if (stepError is not null)
        {
            return await RollbackCleanAndFailAsync(transaction, stepError, cancellationToken);
        }

        var (proposedSnapshot, snapshotError) = await this.ResolveReviseObservationSnapshotAsync(
            ownerId,
            obs,
            currentRevision,
            cancellationToken
        );
        if (snapshotError is not null)
        {
            return await RollbackCleanAndFailAsync(transaction, snapshotError, cancellationToken);
        }

        var currentSnapshot = BuildSnapshotFromRevision(measurement.Kind, currentRevision);
        if (AreSnapshotsEqual(currentSnapshot, proposedSnapshot!))
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "Observation"),
                cancellationToken
            );
        }

        var targetSelections = await BuildTargetSelectionStatesQueryable(
                this.unitOfWork.GetTable<BrewMeasurementSelectionRow>(),
                ownerId,
                session.Id,
                measurement.Id
            )
            .ToListAsync(cancellationToken);

        var selectedRoles = targetSelections.Select(s => s.Role).ToList();
        var selectedRoleStates = targetSelections
            .Select(s => new BrewMeasurementSelectedRoleState(
                s.Role,
                s.SelectionId,
                s.ConcurrencyVersion
            ))
            .ToList();

        var isOgSelected = selectedRoles.Contains("OG", StringComparer.Ordinal);
        var isFgSelected = selectedRoles.Contains("FG", StringComparer.Ordinal);
        var isCurrentDependentFg = IsDependentFgRefractometer(
            measurement.Kind,
            currentSnapshot.Method,
            currentSnapshot.FermentationContext
        );
        var isProposedDependentFg = IsDependentFgRefractometer(
            measurement.Kind,
            proposedSnapshot!.Method,
            proposedSnapshot.FermentationContext
        );

        OwnedMeasurementCurrentRevisionProjection? relatedProjection = null;
        var dependencyBinding = BrewMeasurementDependencyBinding.None();
        VerifiedMeasurementConfirmation? verifiedConfirmation = null;
        DateTimeOffset now;

        if (selectedRoles.Count > 0)
        {
            foreach (var role in selectedRoles)
            {
                if (
                    !BrewMeasurementRoleRules.IsCompatible(
                        role,
                        currentSnapshot.Kind,
                        currentSnapshot.Stage,
                        currentSnapshot.FermentationContext
                    )
                )
                {
                    return await RollbackCleanAndFailAsync(
                        transaction,
                        new CommandError(CommandFailureKind.InvalidData, "Selections"),
                        cancellationToken
                    );
                }
            }

            foreach (var role in selectedRoles)
            {
                if (
                    !BrewMeasurementRoleRules.IsCompatible(
                        role,
                        proposedSnapshot.Kind,
                        proposedSnapshot.Stage,
                        proposedSnapshot.FermentationContext
                    )
                )
                {
                    return await RollbackCleanAndFailAsync(
                        transaction,
                        new CommandError(CommandFailureKind.Conflict, "Selections"),
                        cancellationToken
                    );
                }
            }

            string? relatedRole =
                isOgSelected ? "FG"
                : isFgSelected && (isCurrentDependentFg || isProposedDependentFg) ? "OG"
                : null;

            if (relatedRole is not null)
            {
                var (loadedProjection, loadedBinding, depErr) =
                    await this.LoadDependencyBindingAsync(
                        ownerId,
                        session.Id,
                        measurement.Id,
                        relatedRole,
                        cancellationToken
                    );
                if (depErr is not null)
                {
                    return await RollbackCleanAndFailAsync(transaction, depErr, cancellationToken);
                }

                relatedProjection = loadedProjection;
                dependencyBinding = loadedBinding!;
            }

            var consequences = BrewMeasurementRoleRules.BuildRevisionConsequences(
                currentRevisionId,
                selectedRoles,
                session.CurrentCalculationId,
                isCurrentDependentFg,
                isProposedDependentFg,
                dependencyBinding
            );
            var consequenceCodes = BrewMeasurementRoleRules.BuildRevisionConsequenceCodes(
                session.CurrentCalculationId,
                selectedRoles,
                isCurrentDependentFg,
                isProposedDependentFg,
                dependencyBinding
            );

            if (command.Command.ConfirmedPreviewHash is null)
            {
                now = NormalizeUtcToMicroseconds(this.timeProvider.GetUtcNow());
                if (now > DateTimeOffset.MaxValue - confirmationLifetime)
                {
                    return await RollbackCleanAndFailAsync(
                        transaction,
                        new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash"),
                        cancellationToken
                    );
                }

                var issuedAtUtc = now;
                var expiresAtUtc = issuedAtUtc + confirmationLifetime;
                var previewHash = BrewMeasurementRequestHash.ComputeRevisePreviewHash(
                    ownerId,
                    command.Command,
                    session.ConcurrencyVersion,
                    measurement.ConcurrencyVersion,
                    currentRevisionId,
                    currentRevision.RevisionNumber,
                    currentSnapshot,
                    proposedSnapshot,
                    selectedRoleStates,
                    dependencyBinding,
                    session.CurrentCalculationId,
                    consequenceCodes,
                    issuedAtUtc,
                    expiresAtUtc
                );

                await transaction.RollbackCleanAsync(cancellationToken);
                var preview = new BrewMeasurementChangePreview(
                    currentRevisionId,
                    currentSnapshot,
                    selectedRoles,
                    session.CurrentCalculationId,
                    consequences,
                    issuedAtUtc,
                    expiresAtUtc,
                    previewHash
                );
                return CommandResult<BrewMeasurementWriteResult>.Success(
                    new BrewMeasurementWriteResult(
                        session.Id,
                        measurement.Id,
                        session.ConcurrencyVersion,
                        Committed: false,
                        WasReplayed: false,
                        OperationId: null,
                        RevisionId: null,
                        RevisionNumber: null,
                        CommittedAt: null,
                        Observation: proposedSnapshot,
                        Preview: preview
                    )
                );
            }

            var (verified, confirmationError) = await this.ValidateTrustedConfirmationAsync(
                ownerId,
                command,
                session.ConcurrencyVersion,
                measurement.ConcurrencyVersion,
                currentRevisionId,
                currentRevision.RevisionNumber,
                currentSnapshot,
                proposedSnapshot,
                selectedRoleStates,
                dependencyBinding,
                session.CurrentCalculationId,
                consequenceCodes,
                cancellationToken
            );
            if (confirmationError is not null)
            {
                return await RollbackCleanAndFailAsync(
                    transaction,
                    confirmationError,
                    cancellationToken
                );
            }

            verifiedConfirmation = verified!;
            now = verifiedConfirmation.VerifiedAtUtc;
        }
        else if (command.Command.ConfirmedPreviewHash is not null)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash"),
                cancellationToken
            );
        }
        else
        {
            now = NormalizeUtcToMicroseconds(this.timeProvider.GetUtcNow());
        }

        var operationId = Guid.NewGuid();
        var newRevisionId = Guid.NewGuid();
        var newRevisionNumber = currentRevision.RevisionNumber + 1;
        var eventId = Guid.NewGuid();
        var auditId = Guid.NewGuid();
        var nextSessionVersion = session.ConcurrencyVersion + 1;

        var operation = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            reviseOperationKind,
            command.Command.IdempotencyKey,
            command.RequestHash,
            now
        );
        operation.TargetSessionId = session.Id;
        if (verifiedConfirmation is not null)
        {
            operation.ConfirmedAt = verifiedConfirmation.ConfirmedAtUtc;
            operation.ConfirmedPreviewHash = verifiedConfirmation.PreviewHash;
            operation.ConfirmationSourceMessageId = verifiedConfirmation.SourceMessageId;
            operation.ConfirmationCallbackDigest = verifiedConfirmation.CallbackDigestCopy;
        }

        var newRevision = CreateRevisionRow(
            newRevisionId,
            ownerId,
            measurement.Id,
            session.Id,
            newRevisionNumber,
            operationId,
            proposedSnapshot!,
            now
        );

        var brewEvent = new BrewEventRow
        {
            Id = eventId,
            UserId = ownerId,
            BrewSessionId = session.Id,
            OperationId = operationId,
            Kind = revisedEventKind,
            OccurredAt = proposedSnapshot!.ObservedAt,
            Description = FormatMeasurementEventDescription(
                "Revised",
                proposedSnapshot.Kind,
                proposedSnapshot.RawValue,
                proposedSnapshot.RawUnit,
                newRevisionNumber
            ),
            StepId = proposedSnapshot.StepId,
            MeasurementId = measurement.Id,
            CreatedAt = now,
        };

        var result = new BrewMeasurementWriteResult(
            session.Id,
            measurement.Id,
            nextSessionVersion,
            Committed: true,
            WasReplayed: false,
            OperationId: operationId,
            RevisionId: newRevisionId,
            RevisionNumber: newRevisionNumber,
            CommittedAt: now,
            Observation: proposedSnapshot,
            Preview: null
        );

        var audit = new DomainAuditRow
        {
            Id = auditId,
            UserId = ownerId,
            OperationId = operationId,
            EntityKind = auditEntityKind,
            EntityId = measurement.Id,
            Action = reviseOperationKind,
            Details = BrewMeasurementAuditSnapshots.CreateOperationAudit(
                result,
                verifiedConfirmation?.PreviewHash
            ),
            CreatedAt = now,
        };

        var autoCorrections = new List<MeasurementCorrectionRow>();
        if (selectedRoles.Count > 0)
        {
            BrewMeasurementCorrectionInput? selectedOgInput =
                !isOgSelected && isProposedDependentFg && relatedProjection is not null
                    ? BuildCorrectionInput(relatedProjection)
                    : null;

            var newRevInput = BuildCorrectionInput(measurement.Kind, newRevision);
            var revOutcome = this.correctionService.ComputeCorrection(newRevInput, selectedOgInput);
            var (revCorrRow, _) = CreateCorrectionRow(ownerId, session.Id, revOutcome, now);
            autoCorrections.Add(revCorrRow);

            if (
                isOgSelected
                && relatedProjection is not null
                && IsDependentFgRefractometer(
                    relatedProjection.Kind,
                    relatedProjection.Method,
                    relatedProjection.FermentationContext
                )
            )
            {
                var fgOutcome = this.correctionService.ComputeCorrection(
                    BuildCorrectionInput(relatedProjection),
                    newRevInput
                );
                var (fgCorrRow, _) = CreateCorrectionRow(ownerId, session.Id, fgOutcome, now);
                autoCorrections.Add(fgCorrRow);
            }
        }

        session.UpdatedAt = now;
        this.AdvanceSessionVersionOnce(session, nextSessionVersion);

        this.unitOfWork.Add(operation);
        this.unitOfWork.Add(newRevision);
        foreach (var corrRow in autoCorrections)
        {
            this.unitOfWork.Add(corrRow);
        }

        this.unitOfWork.Add(brewEvent);
        this.unitOfWork.Add(audit);

        IReadOnlyDictionary<Guid, Guid>? createdByRevId =
            autoCorrections.Count == 0
                ? null
                : autoCorrections.ToDictionary(r => r.MeasurementRevisionId, r => r.Id);

        var commitError = await this.CommitTwoPhaseMeasurementRevisionAsync(
            transaction,
            session,
            ownerId,
            nextSessionVersion,
            measurement,
            newRevisionId,
            now,
            advanceMeasurementVersion: true,
            shouldRecalculate: selectedRoles.Count > 0,
            createdByRevId,
            audit,
            cancellationToken
        );
        if (commitError is not null)
        {
            return CommandResult<BrewMeasurementWriteResult>.Failure(commitError);
        }

        return CommandResult<BrewMeasurementWriteResult>.Success(result);
    }

    private async Task<(
        OwnedMeasurementCurrentRevisionProjection? Projection,
        BrewMeasurementDependencyBinding? Binding,
        CommandError? Error
    )> LoadDependencyBindingAsync(
        Guid ownerId,
        Guid sessionId,
        Guid targetMeasurementId,
        string relatedRole,
        CancellationToken cancellationToken
    )
    {
        var relatedSelection = await BuildRoleSelectionStateQueryable(
                this.unitOfWork.GetTable<BrewMeasurementSelectionRow>(),
                ownerId,
                sessionId,
                relatedRole
            )
            .SingleOrDefaultAsync(cancellationToken);

        if (relatedSelection is null || relatedSelection.MeasurementId == targetMeasurementId)
        {
            return (null, BrewMeasurementDependencyBinding.Missing(relatedRole), null);
        }

        var (map, err) = await this.LoadValidatedSelectedProjectionsAsync(
            ownerId,
            sessionId,
            [(relatedRole, relatedSelection.MeasurementId)],
            cancellationToken
        );
        if (err is not null)
        {
            return (null, null, err);
        }

        var projection = map![relatedRole];
        var binding = BrewMeasurementDependencyBinding.Selected(
            relatedRole,
            relatedSelection.SelectionId,
            relatedSelection.ConcurrencyVersion,
            projection.MeasurementId,
            projection.MeasurementConcurrencyVersion,
            projection.RevisionId,
            projection.RevisionNumber,
            projection.Method,
            projection.FermentationContext
        );
        return (projection, binding, null);
    }

    private async Task<(
        BrewObservationSnapshot? Snapshot,
        CommandError? Error
    )> ResolveReviseObservationSnapshotAsync(
        Guid ownerId,
        BrewObservationReplacement obs,
        MeasurementRevisionRow currentRevision,
        CancellationToken cancellationToken
    )
    {
        string? deviceNameSnapshot;
        decimal? instrumentOffset;
        string? instrumentOffsetUnit;
        decimal? calibrationTemperatureC;
        decimal? wortCorrectionFactor;

        if (obs.DeviceId == currentRevision.DeviceId)
        {
            if (obs.DeviceId.HasValue)
            {
                if (!string.Equals(obs.Method, currentRevision.Method, StringComparison.Ordinal))
                {
                    return (null, new CommandError(CommandFailureKind.InvalidRequest, "Method"));
                }

                deviceNameSnapshot = currentRevision.DeviceNameSnapshot;
                instrumentOffset = currentRevision.InstrumentOffset;
                instrumentOffsetUnit = currentRevision.InstrumentOffsetUnit;
                calibrationTemperatureC = currentRevision.CalibrationTemperatureC;
                wortCorrectionFactor = currentRevision.WortCorrectionFactor;
            }
            else
            {
                deviceNameSnapshot = null;
                instrumentOffset = null;
                instrumentOffsetUnit = null;
                calibrationTemperatureC = null;
                wortCorrectionFactor = null;
            }
        }
        else if (obs.DeviceId.HasValue)
        {
            var (device, deviceError) = await this.LoadActiveOwnedDeviceAsync(
                ownerId,
                obs.DeviceId.Value,
                obs.Kind,
                obs.Method,
                cancellationToken
            );
            if (deviceError is not null)
            {
                return (null, deviceError);
            }

            deviceNameSnapshot = device!.EquipmentName;
            instrumentOffset = device.RawOffset;
            instrumentOffsetUnit = device.OffsetUnit;
            calibrationTemperatureC = device.CalibrationTemperatureC;
            wortCorrectionFactor = device.WortCorrectionFactor;
        }
        else
        {
            deviceNameSnapshot = null;
            instrumentOffset = null;
            instrumentOffsetUnit = null;
            calibrationTemperatureC = null;
            wortCorrectionFactor = null;
        }

        var snapshot = new BrewObservationSnapshot(
            obs.Kind,
            obs.RawValue,
            obs.RawUnit!,
            obs.Stage,
            obs.StepId,
            obs.Method!,
            obs.DeviceId,
            deviceNameSnapshot,
            obs.TemperatureC,
            obs.ObservedOn,
            obs.ObservedAt,
            obs.ObservedTimeZone!,
            obs.ObservedAt.HasValue ? "Instant" : "Date",
            obs.FermentationContext,
            instrumentOffset,
            instrumentOffsetUnit,
            calibrationTemperatureC,
            wortCorrectionFactor,
            obs.Notes
        );
        return (snapshot, null);
    }

    private static BrewObservationSnapshot BuildSnapshotFromRevision(
        string kind,
        MeasurementRevisionRow rev
    ) =>
        new(
            kind,
            rev.RawValue,
            rev.RawUnit,
            rev.Stage,
            rev.StepId,
            rev.Method,
            rev.DeviceId,
            rev.DeviceNameSnapshot,
            rev.TemperatureC,
            rev.ObservedOn,
            rev.ObservedAt?.ToUniversalTime(),
            rev.ObservedTimeZone,
            rev.TimePrecision,
            rev.FermentationContext,
            rev.InstrumentOffset,
            rev.InstrumentOffsetUnit,
            rev.CalibrationTemperatureC,
            rev.WortCorrectionFactor,
            rev.Notes
        );

    private static bool AreSnapshotsEqual(BrewObservationSnapshot a, BrewObservationSnapshot b) =>
        string.Equals(a.Kind, b.Kind, StringComparison.Ordinal)
        && a.RawValue == b.RawValue
        && string.Equals(a.RawUnit, b.RawUnit, StringComparison.Ordinal)
        && string.Equals(a.Stage, b.Stage, StringComparison.Ordinal)
        && a.StepId == b.StepId
        && string.Equals(a.Method, b.Method, StringComparison.Ordinal)
        && a.DeviceId == b.DeviceId
        && string.Equals(a.DeviceNameSnapshot, b.DeviceNameSnapshot, StringComparison.Ordinal)
        && a.TemperatureC == b.TemperatureC
        && a.ObservedOn == b.ObservedOn
        && a.ObservedAt == b.ObservedAt
        && string.Equals(a.ObservedTimeZone, b.ObservedTimeZone, StringComparison.Ordinal)
        && string.Equals(a.TimePrecision, b.TimePrecision, StringComparison.Ordinal)
        && string.Equals(a.FermentationContext, b.FermentationContext, StringComparison.Ordinal)
        && a.InstrumentOffset == b.InstrumentOffset
        && string.Equals(a.InstrumentOffsetUnit, b.InstrumentOffsetUnit, StringComparison.Ordinal)
        && a.CalibrationTemperatureC == b.CalibrationTemperatureC
        && a.WortCorrectionFactor == b.WortCorrectionFactor
        && string.Equals(a.Notes, b.Notes, StringComparison.Ordinal);
}
