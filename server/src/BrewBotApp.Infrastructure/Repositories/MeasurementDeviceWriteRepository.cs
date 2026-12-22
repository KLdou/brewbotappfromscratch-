using System.Text.Json;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Equipment.Models.Commands;
using BrewBotApp.Application.Equipment.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class MeasurementDeviceWriteRepository : IMeasurementDeviceWriteRepository
{
    private const string createOperationKind = "CreateMeasurementDevice";
    private const string updateOperationKind = "UpdateMeasurementDevice";

    private const string deviceAuditEntityKind = "MeasurementDevice";
    private const string equipmentAuditEntityKind = "Equipment";
    private const string createAuditAction = "MeasurementDeviceCreated";
    private const string updateAuditAction = "MeasurementDeviceUpdated";
    private const string equipmentCreateAuditAction = "EquipmentCreated";

    private const string deviceEquipmentUniqueConstraint = "uq_measurement_device_equipment";

    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;

    public MeasurementDeviceWriteRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider timeProvider
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<CommandResult<CreateMeasurementDeviceResult>> CreateDeviceAsync(
        Guid ownerId,
        PreparedCreateMeasurementDevice create,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(create);

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            create.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            create.IdempotencyKey,
            cancellationToken
        );
        if (existingOperation is not null)
        {
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                existingOperation,
                createOperationKind,
                create.RequestHash,
                1L
            );
            if (replayError is not null)
            {
                return CommandResult<CreateMeasurementDeviceResult>.Failure(replayError);
            }

            var (ok, snapshot) = await this.LoadAndParseSingleAuditAsync(
                ownerId,
                existingOperation.Id,
                entityId: null,
                createAuditAction,
                MeasurementDeviceAuditSnapshots.TryParseDeviceDetailsAudit,
                cancellationToken
            );
            if (
                !ok
                || snapshot is null
                || snapshot.ConcurrencyVersion != 1L
                || (create.EquipmentId.HasValue && snapshot.EquipmentId != create.EquipmentId.Value)
                || (!create.EquipmentId.HasValue && snapshot.EquipmentConcurrencyVersion != 1L)
            )
            {
                return CommandResult<CreateMeasurementDeviceResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<CreateMeasurementDeviceResult>.Success(
                new CreateMeasurementDeviceResult(
                    existingOperation.Id,
                    snapshot,
                    existingOperation.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        await EquipmentWriteLocks.AcquireOwnerEquipmentLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var userError = await this.VerifyActiveUserAsync(ownerId, cancellationToken);
        if (userError is not null)
        {
            return CommandResult<CreateMeasurementDeviceResult>.Failure(userError);
        }

        var committedAt = InventoryAuditJson.TruncateToUtcMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        var operationId = Guid.NewGuid();
        var deviceId = Guid.NewGuid();

        EquipmentSnapshot equipmentSnapshot;
        bool createdEquipment = false;

        if (create.EquipmentId.HasValue)
        {
            var requestedEquipmentId = create.EquipmentId.Value;
            var loadedEquipment = await this.LoadEquipmentSnapshotAsync(
                ownerId,
                requestedEquipmentId,
                cancellationToken
            );

            if (loadedEquipment is null)
            {
                return CommandResult<CreateMeasurementDeviceResult>.Failure(
                    new CommandError(CommandFailureKind.NotFound, "EquipmentId")
                );
            }

            if (
                loadedEquipment.ArchivedAt is not null
                || !string.Equals(loadedEquipment.Kind, "MeasuringDevice", StringComparison.Ordinal)
            )
            {
                return CommandResult<CreateMeasurementDeviceResult>.Failure(
                    new CommandError(CommandFailureKind.Conflict, "EquipmentId")
                );
            }

            var alreadyLinked = await this
                .unitOfWork.GetTable<MeasurementDeviceRow>()
                .AsNoTracking()
                .AnyAsync(
                    d => d.UserId == ownerId && d.EquipmentId == loadedEquipment.Id,
                    cancellationToken
                );
            if (alreadyLinked)
            {
                return CommandResult<CreateMeasurementDeviceResult>.Failure(
                    new CommandError(CommandFailureKind.Conflict, "EquipmentId")
                );
            }

            equipmentSnapshot = loadedEquipment;
        }
        else
        {
            createdEquipment = true;
            var equipmentRow = new EquipmentRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                Kind = "MeasuringDevice",
                Name = create.Name!,
                OperationalStatus = create.OperationalStatus!,
                StatusNote = create.StatusNote,
                Notes = create.EquipmentNotes,
                CreatedAt = committedAt,
                UpdatedAt = committedAt,
                ConcurrencyVersion = 1L,
            };
            this.unitOfWork.Add(equipmentRow);
            equipmentSnapshot = SnapshotFromRow(equipmentRow);
        }

        var deviceRow = new MeasurementDeviceRow
        {
            Id = deviceId,
            UserId = ownerId,
            EquipmentId = equipmentSnapshot.Id,
            Kind = create.Kind,
            RawOffset = create.RawOffset,
            OffsetUnit = create.OffsetUnit,
            CalibrationTemperatureC = create.CalibrationTemperatureC,
            WortCorrectionFactor = create.WortCorrectionFactor,
            Notes = create.Notes,
            CreatedAt = committedAt,
            UpdatedAt = committedAt,
            ConcurrencyVersion = 1L,
        };
        this.unitOfWork.Add(deviceRow);

        var details = BuildDetails(equipmentSnapshot, deviceRow, deviceRow.ConcurrencyVersion);

        var operationRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            createOperationKind,
            create.IdempotencyKey,
            create.RequestHash,
            committedAt
        );
        this.unitOfWork.Add(operationRow);

        JsonDocument? equipmentAuditDoc = null;
        if (createdEquipment)
        {
            var equipmentDetails = new EquipmentDetails(
                new EquipmentSummary(
                    equipmentSnapshot.Id,
                    equipmentSnapshot.Kind,
                    equipmentSnapshot.Name,
                    equipmentSnapshot.OperationalStatus,
                    equipmentSnapshot.StatusNote,
                    null,
                    null,
                    null,
                    null,
                    null,
                    equipmentSnapshot.CreatedAt,
                    equipmentSnapshot.UpdatedAt,
                    equipmentSnapshot.ArchivedAt
                ),
                null,
                equipmentSnapshot.Notes,
                equipmentSnapshot.ConcurrencyVersion,
                [],
                new EquipmentMeasurementDevice(
                    deviceRow.Id,
                    deviceRow.Kind,
                    deviceRow.RawOffset,
                    deviceRow.OffsetUnit,
                    deviceRow.CalibrationTemperatureC,
                    deviceRow.WortCorrectionFactor,
                    deviceRow.Notes,
                    deviceRow.CreatedAt,
                    deviceRow.UpdatedAt,
                    deviceRow.ConcurrencyVersion,
                    deviceRow.ArchivedAt
                )
            );
            equipmentAuditDoc = EquipmentAuditSnapshots.CreateEquipmentDetailsAudit(
                equipmentDetails
            );
        }

        using var equipmentAuditScope = equipmentAuditDoc;
        using var deviceAuditDoc = MeasurementDeviceAuditSnapshots.CreateDeviceDetailsAudit(
            details
        );

        if (equipmentAuditScope is not null)
        {
            this.unitOfWork.Add(
                CreateAuditRow(
                    ownerId,
                    operationId,
                    equipmentAuditEntityKind,
                    equipmentSnapshot.Id,
                    equipmentCreateAuditAction,
                    equipmentAuditScope,
                    committedAt
                )
            );
        }

        this.unitOfWork.Add(
            CreateAuditRow(
                ownerId,
                operationId,
                deviceAuditEntityKind,
                deviceRow.Id,
                createAuditAction,
                deviceAuditDoc,
                committedAt
            )
        );

        var commitError = await CommitWithDeviceConflictMappingAsync(
            transaction,
            cancellationToken
        );
        if (commitError is not null)
        {
            return CommandResult<CreateMeasurementDeviceResult>.Failure(commitError);
        }

        return CommandResult<CreateMeasurementDeviceResult>.Success(
            new CreateMeasurementDeviceResult(operationId, details, committedAt, WasReplayed: false)
        );
    }

    public async Task<CommandResult<UpdateMeasurementDeviceResult>> UpdateDeviceAsync(
        Guid ownerId,
        PreparedUpdateMeasurementDevice update,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(update);

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            update.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            update.IdempotencyKey,
            cancellationToken
        );
        if (existingOperation is not null)
        {
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                existingOperation,
                updateOperationKind,
                update.RequestHash,
                update.ExpectedConcurrencyVersion
            );
            if (replayError is not null)
            {
                return CommandResult<UpdateMeasurementDeviceResult>.Failure(replayError);
            }

            var (ok, snapshot) = await this.LoadAndParseSingleAuditAsync(
                ownerId,
                existingOperation.Id,
                update.MeasurementDeviceId,
                updateAuditAction,
                MeasurementDeviceAuditSnapshots.TryParseDeviceDetailsAudit,
                cancellationToken
            );
            if (
                !ok
                || snapshot is null
                || snapshot.MeasurementDeviceId != update.MeasurementDeviceId
                || snapshot.ConcurrencyVersion != checked(update.ExpectedConcurrencyVersion + 1L)
            )
            {
                return CommandResult<UpdateMeasurementDeviceResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<UpdateMeasurementDeviceResult>.Success(
                new UpdateMeasurementDeviceResult(
                    existingOperation.Id,
                    snapshot,
                    existingOperation.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        if (update.Kind.IsSpecified)
        {
            // Keep Account -> Equipment global lock order to serialize DefaultDensityDeviceId checks with AccountWriteRepository.UpdateSettingsAsync.
            await AccountWriteLocks.AcquireOwnerAccountLockAsync(
                this.dbContext,
                ownerId,
                cancellationToken
            );
        }

        await EquipmentWriteLocks.AcquireOwnerEquipmentLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var userError = await this.VerifyActiveUserAsync(ownerId, cancellationToken);
        if (userError is not null)
        {
            return CommandResult<UpdateMeasurementDeviceResult>.Failure(userError);
        }

        var device = await this
            .unitOfWork.GetTable<MeasurementDeviceRow>()
            .Where(d => d.UserId == ownerId && d.Id == update.MeasurementDeviceId)
            .SingleOrDefaultAsync(cancellationToken);
        if (device is null)
        {
            return CommandResult<UpdateMeasurementDeviceResult>.Failure(
                new CommandError(CommandFailureKind.NotFound, "MeasurementDeviceId")
            );
        }

        var equipment = await this.LoadEquipmentSnapshotAsync(
            ownerId,
            device.EquipmentId,
            cancellationToken
        );
        if (equipment is null)
        {
            return CommandResult<UpdateMeasurementDeviceResult>.Failure(
                new CommandError(CommandFailureKind.NotFound, "MeasurementDeviceId")
            );
        }

        if (device.ArchivedAt is not null || equipment.ArchivedAt is not null)
        {
            return CommandResult<UpdateMeasurementDeviceResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "MeasurementDeviceId")
            );
        }

        if (
            device.ConcurrencyVersion != update.ExpectedConcurrencyVersion
            || device.ConcurrencyVersion == long.MaxValue
        )
        {
            return CommandResult<UpdateMeasurementDeviceResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion")
            );
        }

        var nextKind = update.Kind.IsSpecified ? update.Kind.Value! : device.Kind;
        var nextRawOffset = update.RawOffset.IsSpecified
            ? update.RawOffset.Value
            : device.RawOffset;
        var nextOffsetUnit = update.OffsetUnit.IsSpecified
            ? update.OffsetUnit.Value
            : device.OffsetUnit;
        var nextCalibrationTemperatureC = update.CalibrationTemperatureC.IsSpecified
            ? update.CalibrationTemperatureC.Value
            : device.CalibrationTemperatureC;
        var nextWortCorrectionFactor = update.WortCorrectionFactor.IsSpecified
            ? update.WortCorrectionFactor.Value
            : device.WortCorrectionFactor;
        var nextNotes = update.Notes.IsSpecified ? update.Notes.Value : device.Notes;

        if (!string.Equals(nextKind, device.Kind, StringComparison.Ordinal))
        {
            var isDefaultDensityDevice = await this
                .unitOfWork.GetTable<UserSettingsRow>()
                .AsNoTracking()
                .AnyAsync(
                    s => s.UserId == ownerId && s.DefaultDensityDeviceId == device.Id,
                    cancellationToken
                );

            if (isDefaultDensityDevice)
            {
                return CommandResult<UpdateMeasurementDeviceResult>.Failure(
                    new CommandError(CommandFailureKind.Conflict, "Kind")
                );
            }
        }

        if (update.RawOffset.IsSpecified || update.OffsetUnit.IsSpecified)
        {
            var pairingError = MeasurementDeviceValidation.ValidateOffsetPairing(
                nextRawOffset,
                nextOffsetUnit
            );
            if (pairingError is not null)
            {
                return CommandResult<UpdateMeasurementDeviceResult>.Failure(pairingError);
            }
        }

        var committedAt = InventoryAuditJson.TruncateToUtcMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        var operationId = Guid.NewGuid();

        device.Kind = nextKind;
        device.RawOffset = nextRawOffset;
        device.OffsetUnit = nextOffsetUnit;
        device.CalibrationTemperatureC = nextCalibrationTemperatureC;
        device.WortCorrectionFactor = nextWortCorrectionFactor;
        device.Notes = nextNotes;
        device.UpdatedAt = committedAt;

        var nextVersion = this.AdvanceDeviceVersion(device);
        var auditDetails = BuildDetails(equipment, device, nextVersion);

        var operationRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            updateOperationKind,
            update.IdempotencyKey,
            update.RequestHash,
            committedAt
        );
        this.unitOfWork.Add(operationRow);

        using var auditDoc = MeasurementDeviceAuditSnapshots.CreateDeviceDetailsAudit(auditDetails);
        this.unitOfWork.Add(
            CreateAuditRow(
                ownerId,
                operationId,
                deviceAuditEntityKind,
                device.Id,
                updateAuditAction,
                auditDoc,
                committedAt
            )
        );

        var commitError = await CommitWithDeviceConflictMappingAsync(
            transaction,
            cancellationToken
        );
        if (commitError is not null)
        {
            return CommandResult<UpdateMeasurementDeviceResult>.Failure(commitError);
        }

        var finalDetails = BuildDetails(equipment, device, device.ConcurrencyVersion);
        return CommandResult<UpdateMeasurementDeviceResult>.Success(
            new UpdateMeasurementDeviceResult(
                operationId,
                finalDetails,
                committedAt,
                WasReplayed: false
            )
        );
    }

    internal static CommandError? TryMapUniqueViolation(Exception exception)
    {
        if (
            exception.GetBaseException() is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: deviceEquipmentUniqueConstraint
            }
        )
        {
            return new CommandError(CommandFailureKind.Conflict, "EquipmentId");
        }

        return null;
    }

    private async Task<CommandError?> VerifyActiveUserAsync(
        Guid ownerId,
        CancellationToken cancellationToken
    )
    {
        var user = await this
            .unitOfWork.GetTable<AppUserRow>()
            .AsNoTracking()
            .Where(u => u.Id == ownerId)
            .Select(u => new { u.Id, u.ArchivedAt })
            .SingleOrDefaultAsync(cancellationToken);

        if (user is null)
        {
            return new CommandError(CommandFailureKind.NotFound, "UserId");
        }

        if (user.ArchivedAt is not null)
        {
            return new CommandError(CommandFailureKind.Conflict, "UserId");
        }

        return null;
    }

    private long AdvanceDeviceVersion(MeasurementDeviceRow device)
    {
        var nextVersion = checked(device.ConcurrencyVersion + 1L);
        var entry = this.dbContext.Entry(device);
        if (entry.State != EntityState.Detached)
        {
            entry.Property(nameof(MeasurementDeviceRow.UpdatedAt)).IsModified = true;
        }
        else
        {
            device.ConcurrencyVersion = nextVersion;
        }

        return nextVersion;
    }

    private async Task<(bool Ok, MeasurementDeviceDetails? Parsed)> LoadAndParseSingleAuditAsync(
        Guid ownerId,
        Guid operationId,
        Guid? entityId,
        string action,
        InventoryOperationPersistence.AuditDocumentParser<MeasurementDeviceDetails> parser,
        CancellationToken cancellationToken
    )
    {
        var query = this
            .unitOfWork.GetTable<DomainAuditRow>()
            .AsNoTracking()
            .Where(a =>
                a.UserId == ownerId
                && a.OperationId == operationId
                && a.EntityKind == deviceAuditEntityKind
                && a.Action == action
            );

        if (entityId.HasValue)
        {
            var id = entityId.Value;
            query = query.Where(a => a.EntityId == id);
        }

        var auditDocs = await query.Select(a => a.Details).ToListAsync(cancellationToken);
        try
        {
            if (auditDocs.Count != 1 || !parser(auditDocs[0], out var parsed))
            {
                return (false, default);
            }

            return (true, parsed);
        }
        finally
        {
            foreach (var doc in auditDocs)
            {
                doc?.Dispose();
            }
        }
    }

    private Task<EquipmentSnapshot?> LoadEquipmentSnapshotAsync(
        Guid ownerId,
        Guid equipmentId,
        CancellationToken cancellationToken
    ) =>
        this
            .unitOfWork.GetTable<EquipmentRow>()
            .AsNoTracking()
            .Where(e => e.UserId == ownerId && e.Id == equipmentId)
            .Select(e => new EquipmentSnapshot(
                e.Id,
                e.Name,
                e.Kind,
                e.OperationalStatus,
                e.StatusNote,
                e.Notes,
                e.CreatedAt,
                e.UpdatedAt,
                e.ConcurrencyVersion,
                e.ArchivedAt
            ))
            .SingleOrDefaultAsync(cancellationToken);

    private static EquipmentSnapshot SnapshotFromRow(EquipmentRow row) =>
        new(
            row.Id,
            row.Name,
            row.Kind,
            row.OperationalStatus,
            row.StatusNote,
            row.Notes,
            row.CreatedAt,
            row.UpdatedAt,
            row.ConcurrencyVersion,
            row.ArchivedAt
        );

    private static MeasurementDeviceDetails BuildDetails(
        EquipmentSnapshot equipment,
        MeasurementDeviceRow device,
        long deviceConcurrencyVersion
    ) =>
        new(
            device.Id,
            equipment.Id,
            equipment.Name,
            equipment.Kind,
            equipment.OperationalStatus,
            equipment.StatusNote,
            equipment.Notes,
            equipment.CreatedAt,
            equipment.UpdatedAt,
            equipment.ConcurrencyVersion,
            equipment.ArchivedAt,
            device.Kind,
            device.RawOffset,
            device.OffsetUnit,
            device.CalibrationTemperatureC,
            device.WortCorrectionFactor,
            device.Notes,
            device.CreatedAt,
            device.UpdatedAt,
            deviceConcurrencyVersion,
            device.ArchivedAt
        );

    private sealed record EquipmentSnapshot(
        Guid Id,
        string Name,
        string Kind,
        string OperationalStatus,
        string? StatusNote,
        string? Notes,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        long ConcurrencyVersion,
        DateTimeOffset? ArchivedAt
    );

    private static DomainAuditRow CreateAuditRow(
        Guid ownerId,
        Guid operationId,
        string entityKind,
        Guid entityId,
        string action,
        JsonDocument details,
        DateTimeOffset committedAt
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            OperationId = operationId,
            EntityKind = entityKind,
            EntityId = entityId,
            Action = action,
            Details = details,
            CreatedAt = committedAt,
        };

    private static async Task<CommandError?> CommitWithDeviceConflictMappingAsync(
        IUnitOfWorkTransaction transaction,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await InventoryOperationPersistence.ExecuteCommitWithConflictMappingAsync(
                transaction,
                cancellationToken
            );
        }
        catch (DbUpdateException ex) when (TryMapUniqueViolation(ex) is { } mapped)
        {
            return mapped;
        }
    }
}
