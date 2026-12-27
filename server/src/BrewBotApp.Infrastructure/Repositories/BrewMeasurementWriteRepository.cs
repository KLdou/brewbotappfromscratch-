using System.Globalization;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewMeasurementWriteRepository(
    IUnitOfWork unitOfWork,
    BrewBotDbContext dbContext,
    IBrewMeasurementConfirmationContext confirmationContext,
    IBrewMeasurementCorrectionService correctionService,
    IBrewActualResultAutoRecalculator actualResultAutoRecalculator,
    TimeProvider? timeProvider = null
) : IBrewMeasurementWriteRepository, IBrewMeasurementSelectionWriteRepository
{
    private const string recordOperationKind = "BrewMeasurementRecord";
    private const string reviseOperationKind = "BrewMeasurementRevise";
    private const string selectionChangeOperationKind = "BrewMeasurementSelectionChange";
    private const string correctOperationKind = "BrewMeasurementCorrect";
    private const string recordedEventKind = "MeasurementRecorded";
    private const string revisedEventKind = "MeasurementRevised";
    private const string selectionChangedEventKind = "MeasurementSelectionChanged";
    private const string correctedEventKind = "MeasurementCorrected";
    private const string auditEntityKind = "BrewMeasurement";
    private const string idempotencyUniqueConstraint = "uq_domain_operation_idempotency";
    private const string revisionNumberUniqueConstraint = "uq_measurement_revision_revision";

    private readonly IUnitOfWork unitOfWork =
        unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    private readonly BrewBotDbContext dbContext =
        dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    private readonly IBrewMeasurementConfirmationContext confirmationContext =
        confirmationContext ?? throw new ArgumentNullException(nameof(confirmationContext));
    private readonly IBrewMeasurementCorrectionService correctionService =
        correctionService ?? throw new ArgumentNullException(nameof(correctionService));
    private readonly IBrewActualResultAutoRecalculator actualResultAutoRecalculator =
        actualResultAutoRecalculator
        ?? throw new ArgumentNullException(nameof(actualResultAutoRecalculator));
    private readonly TimeProvider timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<CommandResult<BrewMeasurementWriteResult>> RecordAsync(
        Guid ownerId,
        PreparedRecordBrewMeasurement command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(command);

        await using var transaction = await this.BeginCleanMeasurementTransactionAsync(
            cancellationToken
        );

        var obs = command.Command.Observation;
        var needsAccountLock = NeedsOwnerSettingsForRecord(obs);
        var needsEquipmentLock = NeedsEquipmentLockForRecord(obs);

        var (replayResult, beginError) = await this.TryBeginIdempotentOperationAsync(
            ownerId,
            command.Command.IdempotencyKey,
            recordOperationKind,
            command.RequestHash,
            command.Command.BrewSessionId,
            expectedMeasurementId: null,
            command.Command.ExpectedSessionConcurrencyVersion,
            obs,
            expectedConfirmedPreviewHash: null,
            isRevision: false,
            needsAccountLock,
            needsEquipmentLock,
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

        var (snapshot, resolveError) = await this.ResolveRecordObservationSnapshotAsync(
            ownerId,
            obs,
            cancellationToken
        );
        if (resolveError is not null)
        {
            return await RollbackCleanAndFailAsync(transaction, resolveError, cancellationToken);
        }

        var now = NormalizeUtcToMicroseconds(this.timeProvider.GetUtcNow());
        var operationId = Guid.NewGuid();
        var measurementId = Guid.NewGuid();
        var revisionId = Guid.NewGuid();
        var eventId = Guid.NewGuid();
        var auditId = Guid.NewGuid();
        var nextSessionVersion = session.ConcurrencyVersion + 1;

        var operation = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            recordOperationKind,
            command.Command.IdempotencyKey,
            command.RequestHash,
            now
        );
        operation.TargetSessionId = session.Id;

        var measurement = new BrewMeasurementRow
        {
            Id = measurementId,
            UserId = ownerId,
            BrewSessionId = session.Id,
            Kind = snapshot!.Kind,
            CurrentRevisionId = null,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };

        var revision = CreateRevisionRow(
            revisionId,
            ownerId,
            measurementId,
            session.Id,
            revisionNumber: 1,
            operationId,
            snapshot,
            now
        );

        var brewEvent = new BrewEventRow
        {
            Id = eventId,
            UserId = ownerId,
            BrewSessionId = session.Id,
            OperationId = operationId,
            Kind = recordedEventKind,
            OccurredAt = snapshot.ObservedAt,
            Description = FormatMeasurementEventDescription(
                "Recorded",
                snapshot.Kind,
                snapshot.RawValue,
                snapshot.RawUnit,
                revisionNumber: 1
            ),
            StepId = snapshot.StepId,
            MeasurementId = measurementId,
            CreatedAt = now,
        };

        var result = new BrewMeasurementWriteResult(
            session.Id,
            measurementId,
            nextSessionVersion,
            Committed: true,
            WasReplayed: false,
            OperationId: operationId,
            RevisionId: revisionId,
            RevisionNumber: 1,
            CommittedAt: now,
            Observation: snapshot,
            Preview: null
        );

        var audit = new DomainAuditRow
        {
            Id = auditId,
            UserId = ownerId,
            OperationId = operationId,
            EntityKind = auditEntityKind,
            EntityId = measurementId,
            Action = recordOperationKind,
            Details = BrewMeasurementAuditSnapshots.CreateOperationAudit(result),
            CreatedAt = now,
        };

        session.UpdatedAt = now;
        this.AdvanceSessionVersionOnce(session, nextSessionVersion);

        this.unitOfWork.Add(operation);
        this.unitOfWork.Add(measurement);
        this.unitOfWork.Add(revision);
        this.unitOfWork.Add(brewEvent);
        this.unitOfWork.Add(audit);

        var commitError = await this.CommitTwoPhaseMeasurementRevisionAsync(
            transaction,
            session,
            ownerId,
            nextSessionVersion,
            measurement,
            revisionId,
            now,
            advanceMeasurementVersion: false,
            shouldRecalculate: false,
            operationCreatedCorrectionIdsByRevisionId: null,
            audit,
            cancellationToken
        );
        if (commitError is not null)
        {
            return CommandResult<BrewMeasurementWriteResult>.Failure(commitError);
        }

        return CommandResult<BrewMeasurementWriteResult>.Success(result);
    }

    private static void ValidateOwner(Guid ownerId)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }
    }

    private static DateTimeOffset NormalizeUtcToMicroseconds(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        var truncatedTicks = utc.Ticks - (utc.Ticks % 10L);
        return new DateTimeOffset(truncatedTicks, TimeSpan.Zero);
    }

    private static bool IsWritableSessionStatus(string status) =>
        string.Equals(status, "Brewing", StringComparison.Ordinal)
        || string.Equals(status, "Fermenting", StringComparison.Ordinal)
        || string.Equals(status, "Packaging", StringComparison.Ordinal)
        || string.Equals(status, "Completed", StringComparison.Ordinal);

    private static bool IsDeviceKindCompatibleWithMeasurementKind(
        string deviceKind,
        string measurementKind
    ) =>
        measurementKind switch
        {
            "Density" => string.Equals(deviceKind, "Hydrometer", StringComparison.Ordinal)
                || string.Equals(deviceKind, "Refractometer", StringComparison.Ordinal),
            "PH" => string.Equals(deviceKind, "PhMeter", StringComparison.Ordinal)
                || string.Equals(deviceKind, "Other", StringComparison.Ordinal),
            "Temperature" => string.Equals(deviceKind, "Thermometer", StringComparison.Ordinal)
                || string.Equals(deviceKind, "Other", StringComparison.Ordinal),
            "Volume" => string.Equals(deviceKind, "Other", StringComparison.Ordinal),
            _ => false,
        };

    private static MeasurementRevisionRow CreateRevisionRow(
        Guid revisionId,
        Guid ownerId,
        Guid measurementId,
        Guid sessionId,
        int revisionNumber,
        Guid operationId,
        BrewObservationSnapshot snapshot,
        DateTimeOffset createdAt
    ) =>
        new()
        {
            Id = revisionId,
            UserId = ownerId,
            MeasurementId = measurementId,
            BrewSessionId = sessionId,
            RevisionNumber = revisionNumber,
            OperationId = operationId,
            RawValue = snapshot.RawValue,
            RawUnit = snapshot.RawUnit,
            Stage = snapshot.Stage,
            StepId = snapshot.StepId,
            Method = snapshot.Method,
            DeviceId = snapshot.DeviceId,
            DeviceNameSnapshot = snapshot.DeviceNameSnapshot,
            TemperatureC = snapshot.TemperatureC,
            ObservedOn = snapshot.ObservedOn,
            ObservedAt = snapshot.ObservedAt,
            ObservedTimeZone = snapshot.ObservedTimeZone,
            TimePrecision = snapshot.TimePrecision,
            FermentationContext = snapshot.FermentationContext,
            InstrumentOffset = snapshot.InstrumentOffset,
            InstrumentOffsetUnit = snapshot.InstrumentOffsetUnit,
            CalibrationTemperatureC = snapshot.CalibrationTemperatureC,
            WortCorrectionFactor = snapshot.WortCorrectionFactor,
            IsVoid = false,
            Notes = snapshot.Notes,
            CreatedAt = createdAt,
        };

    private static string FormatMeasurementEventDescription(
        string verb,
        string kind,
        decimal rawValue,
        string rawUnit,
        int revisionNumber
    ) =>
        string.Format(
            CultureInfo.InvariantCulture,
            "{0} {1} measurement: {2} {3} (rev {4}).",
            verb,
            kind,
            rawValue,
            rawUnit,
            revisionNumber
        );

    private static async Task<CommandResult<BrewMeasurementWriteResult>> RollbackCleanAndFailAsync(
        IUnitOfWorkTransaction transaction,
        CommandError error,
        CancellationToken cancellationToken
    )
    {
        await transaction.RollbackCleanAsync(cancellationToken);
        return CommandResult<BrewMeasurementWriteResult>.Failure(error);
    }

    private static bool NeedsOwnerSettingsForRecord(BrewObservationInput obs) =>
        obs.ObservedTimeZone is null
        || (
            string.Equals(obs.Kind, "Density", StringComparison.Ordinal)
            && (obs.RawUnit is null || (obs.Method is null && obs.DeviceId is null))
        );

    private static bool NeedsEquipmentLockForRecord(BrewObservationInput obs) =>
        obs.DeviceId.HasValue
        || (string.Equals(obs.Kind, "Density", StringComparison.Ordinal) && obs.Method is null);

    private static BrewObservationInput ToObservationInput(BrewObservationReplacement obs) =>
        new(
            obs.Kind,
            obs.RawValue,
            obs.ObservedOn,
            obs.RawUnit,
            obs.Method,
            obs.DeviceId,
            obs.ObservedTimeZone,
            obs.ObservedAt,
            obs.Stage,
            obs.StepId,
            obs.FermentationContext,
            obs.TemperatureC,
            obs.Notes
        );

    private async Task<(
        CommandResult<BrewMeasurementWriteResult>? ReplayResult,
        CommandError? Error
    )> TryBeginIdempotentOperationAsync(
        Guid ownerId,
        string idempotencyKey,
        string operationKind,
        string requestHash,
        Guid expectedSessionId,
        Guid? expectedMeasurementId,
        long expectedSessionConcurrencyVersion,
        BrewObservationInput intentObservation,
        string? expectedConfirmedPreviewHash,
        bool isRevision,
        bool needsAccountLock,
        bool needsEquipmentLock,
        IUnitOfWorkTransaction transaction,
        CancellationToken cancellationToken
    )
    {
        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            idempotencyKey,
            cancellationToken
        );

        var existing = await BuildExistingOperationQueryable(
                this.unitOfWork.GetTable<DomainOperationRow>(),
                ownerId,
                idempotencyKey
            )
            .SingleOrDefaultAsync(cancellationToken);

        if (existing is not null)
        {
            if (
                !string.Equals(
                    existing.Status,
                    InventoryOperationPersistence.OperationStatusCommitted,
                    StringComparison.Ordinal
                )
                || !string.Equals(existing.Kind, operationKind, StringComparison.Ordinal)
                || !string.Equals(existing.RequestHash, requestHash, StringComparison.Ordinal)
                || existing.TargetSessionId != expectedSessionId
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return (null, new CommandError(CommandFailureKind.Conflict, "IdempotencyKey"));
            }

            if (existing.CommittedAt is null || expectedSessionConcurrencyVersion == long.MaxValue)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            var (payload, auditError) = await this.LoadAndParseMeasurementAuditAsync(
                ownerId,
                existing.Id,
                operationKind,
                existing.CommittedAt.Value,
                expectedSessionId,
                expectedMeasurementId,
                expectedSessionConcurrencyVersion,
                intentObservation,
                expectedConfirmedPreviewHash,
                isRevision,
                cancellationToken
            );
            if (auditError is not null)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return (null, auditError);
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return (CommandResult<BrewMeasurementWriteResult>.Success(payload!), null);
        }

        if (needsAccountLock)
        {
            await AccountWriteLocks.AcquireOwnerAccountLockAsync(
                this.dbContext,
                ownerId,
                cancellationToken
            );
        }

        if (needsEquipmentLock)
        {
            await EquipmentWriteLocks.AcquireOwnerEquipmentLockAsync(
                this.dbContext,
                ownerId,
                cancellationToken
            );
        }

        await BrewSessionWriteLocks.AcquireOwnerSessionLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        return (null, null);
    }

    private async Task<(
        BrewMeasurementWriteResult? Payload,
        CommandError? Error
    )> LoadAndParseMeasurementAuditAsync(
        Guid ownerId,
        Guid operationId,
        string action,
        DateTimeOffset committedAt,
        Guid expectedSessionId,
        Guid? expectedMeasurementId,
        long expectedSessionConcurrencyVersion,
        BrewObservationInput intentObservation,
        string? expectedConfirmedPreviewHash,
        bool isRevision,
        CancellationToken cancellationToken
    )
    {
        var audits = await this
            .unitOfWork.GetTable<DomainAuditRow>()
            .AsNoTracking()
            .Where(a =>
                a.UserId == ownerId
                && a.OperationId == operationId
                && a.EntityKind == auditEntityKind
                && a.Action == action
            )
            .Select(a => new { a.EntityId, a.Details })
            .ToListAsync(cancellationToken);

        try
        {
            if (audits.Count != 1)
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            var row = audits[0];
            if (
                !BrewMeasurementAuditSnapshots.TryParseOperationAudit(
                    row.Details,
                    operationId,
                    committedAt,
                    out var parsed
                )
                || parsed is null
                || row.EntityId != parsed.Result.MeasurementId
                || parsed.Result.BrewSessionId != expectedSessionId
                || (
                    expectedMeasurementId.HasValue
                    && parsed.Result.MeasurementId != expectedMeasurementId.Value
                )
                || parsed.Result.SessionConcurrencyVersion != expectedSessionConcurrencyVersion + 1
                || (!isRevision && parsed.Result.RevisionNumber != 1)
                || (isRevision && !(parsed.Result.RevisionNumber > 1))
                || parsed.WasConfirmed != (expectedConfirmedPreviewHash is not null)
                || !string.Equals(
                    parsed.ConfirmedPreviewHash,
                    expectedConfirmedPreviewHash,
                    StringComparison.Ordinal
                )
                || !DoesReplaySnapshotMatchIntent(
                    parsed.Result.Observation,
                    intentObservation,
                    isRevision
                )
            )
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            var historyError = await this.ValidateReplayHistoryAndConfirmationAsync(
                ownerId,
                operationId,
                committedAt,
                expectedSessionId,
                expectedConfirmedPreviewHash,
                isRevision,
                parsed,
                cancellationToken
            );
            if (historyError is not null)
            {
                return (null, historyError);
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

    private static bool DoesReplaySnapshotMatchIntent(
        BrewObservationSnapshot snapshot,
        BrewObservationInput intent,
        bool isRevision
    )
    {
        if (
            !string.Equals(snapshot.Kind, intent.Kind, StringComparison.Ordinal)
            || snapshot.RawValue != intent.RawValue
            || snapshot.ObservedOn != intent.ObservedOn
            || !string.Equals(snapshot.Stage, intent.Stage, StringComparison.Ordinal)
            || snapshot.StepId != intent.StepId
            || !string.Equals(
                snapshot.FermentationContext,
                intent.FermentationContext,
                StringComparison.Ordinal
            )
            || snapshot.TemperatureC != intent.TemperatureC
            || !string.Equals(snapshot.Notes, intent.Notes, StringComparison.Ordinal)
            || snapshot.ObservedAt != intent.ObservedAt?.ToUniversalTime()
        )
        {
            return false;
        }

        if (
            intent.RawUnit is not null
            && !string.Equals(snapshot.RawUnit, intent.RawUnit, StringComparison.Ordinal)
        )
        {
            return false;
        }

        if (
            intent.Method is not null
            && !string.Equals(snapshot.Method, intent.Method, StringComparison.Ordinal)
        )
        {
            return false;
        }

        if (
            intent.ObservedTimeZone is not null
            && !string.Equals(
                snapshot.ObservedTimeZone,
                intent.ObservedTimeZone,
                StringComparison.Ordinal
            )
        )
        {
            return false;
        }

        if (isRevision)
        {
            if (snapshot.DeviceId != intent.DeviceId)
            {
                return false;
            }
        }
        else if (intent.DeviceId.HasValue && snapshot.DeviceId != intent.DeviceId)
        {
            return false;
        }

        return true;
    }

    private async Task<(
        BrewSessionRow? Session,
        CommandError? Error
    )> LoadOwnedSessionForMeasurementMutationAsync(
        Guid ownerId,
        Guid brewSessionId,
        long expectedConcurrencyVersion,
        CancellationToken cancellationToken
    )
    {
        this.DetachUnchangedSession(ownerId, brewSessionId);
        var session = await this
            .unitOfWork.GetTable<BrewSessionRow>()
            .SingleOrDefaultAsync(
                s => s.UserId == ownerId && s.Id == brewSessionId,
                cancellationToken
            );

        if (session is null)
        {
            return (null, new CommandError(CommandFailureKind.NotFound, "BrewSessionId"));
        }

        if (session.ArchivedAt is not null || !IsWritableSessionStatus(session.Status))
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "BrewSessionId"));
        }

        if (
            session.ConcurrencyVersion == long.MaxValue
            || session.ConcurrencyVersion != expectedConcurrencyVersion
        )
        {
            return (
                null,
                new CommandError(CommandFailureKind.Conflict, "ExpectedSessionConcurrencyVersion")
            );
        }

        return (session, null);
    }

    private async Task<CommandError?> ValidateOwnedStepAsync(
        Guid ownerId,
        Guid sessionId,
        Guid? stepId,
        CancellationToken cancellationToken
    )
    {
        if (!stepId.HasValue)
        {
            return null;
        }

        var exists = await BuildOwnedStepExistsQueryable(
                this.unitOfWork.GetTable<BrewSessionStepRow>(),
                ownerId,
                sessionId,
                stepId.Value
            )
            .AnyAsync(cancellationToken);

        return exists ? null : new CommandError(CommandFailureKind.NotFound, "StepId");
    }

    private async Task<(
        BrewObservationSnapshot? Snapshot,
        CommandError? Error
    )> ResolveRecordObservationSnapshotAsync(
        Guid ownerId,
        BrewObservationInput obs,
        CancellationToken cancellationToken
    )
    {
        OwnerMeasurementSettingsProjection? settings = null;
        if (NeedsOwnerSettingsForRecord(obs))
        {
            settings = await BuildOwnerSettingsQueryable(
                    this.unitOfWork.GetTable<UserSettingsRow>(),
                    ownerId
                )
                .SingleOrDefaultAsync(cancellationToken);
        }

        string resolvedTimeZone;
        if (obs.ObservedTimeZone is not null)
        {
            resolvedTimeZone = obs.ObservedTimeZone;
        }
        else if (
            settings is not null
            && BrewMeasurementWriteValidation.TryResolveIanaTimeZone(
                settings.TimeZone,
                out var settingsTz,
                out _
            )
        )
        {
            resolvedTimeZone = settingsTz;
        }
        else
        {
            return (null, new CommandError(CommandFailureKind.InvalidRequest, "ObservedTimeZone"));
        }

        if (
            obs.ObservedAt.HasValue
            && !BrewMeasurementWriteValidation.TryValidateObservedAtCalendarDate(
                obs.ObservedAt.Value,
                obs.ObservedOn,
                resolvedTimeZone,
                out var dateError
            )
        )
        {
            return (null, dateError);
        }

        string resolvedUnit;
        if (obs.RawUnit is not null)
        {
            resolvedUnit = obs.RawUnit;
        }
        else if (
            string.Equals(obs.Kind, "Density", StringComparison.Ordinal)
            && settings is not null
            && (
                string.Equals(settings.DensityUnit, "SG", StringComparison.Ordinal)
                || string.Equals(settings.DensityUnit, "Brix", StringComparison.Ordinal)
            )
        )
        {
            resolvedUnit = settings.DensityUnit;
            if (
                !BrewMeasurementWriteValidation.TryValidateRawValueForUnit(
                    obs.Kind,
                    resolvedUnit,
                    obs.RawValue,
                    out var rawError
                )
            )
            {
                return (null, rawError);
            }
        }
        else
        {
            return (null, new CommandError(CommandFailureKind.InvalidRequest, "RawUnit"));
        }

        string resolvedMethod;
        Guid? resolvedDeviceId = null;
        string? deviceNameSnapshot = null;
        decimal? instrumentOffset = null;
        string? instrumentOffsetUnit = null;
        decimal? calibrationTemperatureC = null;
        decimal? wortCorrectionFactor = null;

        if (obs.DeviceId.HasValue)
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

            resolvedDeviceId = device!.DeviceId;
            resolvedMethod = obs.Method ?? device.Kind;
            deviceNameSnapshot = device.EquipmentName;
            instrumentOffset = device.RawOffset;
            instrumentOffsetUnit = device.OffsetUnit;
            calibrationTemperatureC = device.CalibrationTemperatureC;
            wortCorrectionFactor = device.WortCorrectionFactor;
        }
        else if (string.Equals(obs.Kind, "Density", StringComparison.Ordinal))
        {
            if (obs.Method is not null)
            {
                resolvedMethod = obs.Method;
            }
            else if (settings?.DefaultDensityDeviceId is Guid defaultDeviceId)
            {
                var defaultDevice = await BuildOwnedDeviceQueryable(
                        this.unitOfWork.GetTable<MeasurementDeviceRow>(),
                        this.unitOfWork.GetTable<EquipmentRow>(),
                        ownerId,
                        defaultDeviceId
                    )
                    .SingleOrDefaultAsync(cancellationToken);

                var defaultDeviceUsable =
                    defaultDevice is not null
                    && defaultDevice.DeviceArchivedAt is null
                    && defaultDevice.EquipmentArchivedAt is null
                    && IsDeviceKindCompatibleWithMeasurementKind(defaultDevice.Kind, "Density")
                    && (
                        settings.DensityMethod is null
                        || string.Equals(
                            defaultDevice.Kind,
                            settings.DensityMethod,
                            StringComparison.Ordinal
                        )
                    );

                if (defaultDeviceUsable)
                {
                    resolvedDeviceId = defaultDevice!.DeviceId;
                    resolvedMethod = defaultDevice.Kind;
                    deviceNameSnapshot = defaultDevice.EquipmentName;
                    instrumentOffset = defaultDevice.RawOffset;
                    instrumentOffsetUnit = defaultDevice.OffsetUnit;
                    calibrationTemperatureC = defaultDevice.CalibrationTemperatureC;
                    wortCorrectionFactor = defaultDevice.WortCorrectionFactor;
                }
                else
                {
                    return (null, new CommandError(CommandFailureKind.InvalidRequest, "Method"));
                }
            }
            else if (
                settings?.DensityMethod is not null
                && (
                    string.Equals(settings.DensityMethod, "Hydrometer", StringComparison.Ordinal)
                    || string.Equals(
                        settings.DensityMethod,
                        "Refractometer",
                        StringComparison.Ordinal
                    )
                )
            )
            {
                resolvedMethod = settings.DensityMethod;
            }
            else
            {
                return (null, new CommandError(CommandFailureKind.InvalidRequest, "Method"));
            }
        }
        else
        {
            resolvedMethod = obs.Method ?? "Unknown";
        }

        var snapshot = new BrewObservationSnapshot(
            obs.Kind,
            obs.RawValue,
            resolvedUnit,
            obs.Stage,
            obs.StepId,
            resolvedMethod,
            resolvedDeviceId,
            deviceNameSnapshot,
            obs.TemperatureC,
            obs.ObservedOn,
            obs.ObservedAt,
            resolvedTimeZone,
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

    private async Task<(
        OwnedDeviceSnapshotProjection? Device,
        CommandError? Error
    )> LoadActiveOwnedDeviceAsync(
        Guid ownerId,
        Guid deviceId,
        string measurementKind,
        string? explicitMethod,
        CancellationToken cancellationToken
    )
    {
        var device = await BuildOwnedDeviceQueryable(
                this.unitOfWork.GetTable<MeasurementDeviceRow>(),
                this.unitOfWork.GetTable<EquipmentRow>(),
                ownerId,
                deviceId
            )
            .SingleOrDefaultAsync(cancellationToken);

        if (device is null)
        {
            return (null, new CommandError(CommandFailureKind.NotFound, "DeviceId"));
        }

        if (device.DeviceArchivedAt is not null || device.EquipmentArchivedAt is not null)
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "DeviceId"));
        }

        if (!IsDeviceKindCompatibleWithMeasurementKind(device.Kind, measurementKind))
        {
            return (null, new CommandError(CommandFailureKind.InvalidRequest, "DeviceId"));
        }

        if (
            explicitMethod is not null
            && !string.Equals(explicitMethod, device.Kind, StringComparison.Ordinal)
        )
        {
            return (null, new CommandError(CommandFailureKind.InvalidRequest, "Method"));
        }

        return (device, null);
    }

    private void AdvanceSessionVersionOnce(BrewSessionRow session, long nextVersion)
    {
        var entry = this.dbContext.Entry(session);
        if (entry.State != EntityState.Detached)
        {
            entry.Property(x => x.UpdatedAt).IsModified = true;
        }
        else
        {
            session.ConcurrencyVersion = nextVersion;
        }
    }

    private async Task<CommandError?> CommitTwoPhaseMeasurementRevisionAsync(
        IUnitOfWorkTransaction transaction,
        BrewSessionRow session,
        Guid ownerId,
        long nextSessionVersion,
        BrewMeasurementRow measurement,
        Guid newRevisionId,
        DateTimeOffset now,
        bool advanceMeasurementVersion,
        bool shouldRecalculate,
        IReadOnlyDictionary<Guid, Guid>? operationCreatedCorrectionIdsByRevisionId,
        DomainAuditRow audit,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await BrewMeasurementFlush.SaveChangesAsync(
                this.dbContext,
                this.unitOfWork,
                cancellationToken
            );

            measurement.CurrentRevisionId = newRevisionId;
            if (!advanceMeasurementVersion)
            {
                using var suppressed = this.dbContext.SuppressConcurrencyVersionAdvance();
                await BrewMeasurementFlush.SaveChangesAsync(
                    this.dbContext,
                    this.unitOfWork,
                    cancellationToken
                );
            }
            else
            {
                measurement.UpdatedAt = now;
                await BrewMeasurementFlush.SaveChangesAsync(
                    this.dbContext,
                    this.unitOfWork,
                    cancellationToken
                );
            }

            if (shouldRecalculate)
            {
                var recalcResult =
                    await this.actualResultAutoRecalculator.ApplyAfterDomainFlushAsync(
                        session,
                        new BrewActualResultWriteContext(
                            ownerId,
                            session.Id,
                            nextSessionVersion,
                            now,
                            operationCreatedCorrectionIdsByRevisionId
                        ),
                        cancellationToken
                    );
                if (!recalcResult.IsSuccess)
                {
                    audit.Details?.Dispose();
                    await transaction.DisposeAsync();
                    return recalcResult.Error
                        ?? new CommandError(CommandFailureKind.InvalidData, "Calculation");
                }
            }

            await transaction.CommitAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            audit.Details?.Dispose();
            return new CommandError(
                CommandFailureKind.Conflict,
                "ExpectedSessionConcurrencyVersion"
            );
        }
        catch (DbUpdateException exception)
            when (exception.GetBaseException()
                    is PostgresException
                    {
                        SqlState: PostgresErrorCodes.UniqueViolation,
                        ConstraintName: idempotencyUniqueConstraint
                    }
            )
        {
            audit.Details?.Dispose();
            return new CommandError(CommandFailureKind.Conflict, "IdempotencyKey");
        }
        catch (DbUpdateException exception)
            when (exception.GetBaseException()
                    is PostgresException
                    {
                        SqlState: PostgresErrorCodes.UniqueViolation,
                        ConstraintName: revisionNumberUniqueConstraint
                    }
            )
        {
            audit.Details?.Dispose();
            return new CommandError(CommandFailureKind.InvalidData, "CurrentRevisionId");
        }
        catch
        {
            audit.Details?.Dispose();
            throw;
        }
    }
}
