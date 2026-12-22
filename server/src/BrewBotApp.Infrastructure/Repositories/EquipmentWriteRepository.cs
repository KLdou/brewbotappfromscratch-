using System.Text.Json;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Equipment.Models.Commands;
using BrewBotApp.Application.Equipment.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class EquipmentWriteRepository : IEquipmentWriteRepository
{
    private const string createOperationKind = "CreateEquipment";
    private const string updateOperationKind = "UpdateEquipment";
    private const string setPowersOperationKind = "SetEquipmentPowers";
    private const string archiveOperationKind = "ArchiveEquipment";

    private const string auditEntityKind = "Equipment";
    private const string createAuditAction = "EquipmentCreated";
    private const string updateAuditAction = "EquipmentUpdated";
    private const string setPowersAuditAction = "EquipmentPowersUpdated";
    private const string archiveAuditAction = "EquipmentArchived";

    private const string powerWattsUniqueConstraint = "uq_equipment_power_watts";

    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;

    public EquipmentWriteRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider timeProvider
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<CommandResult<CreateEquipmentResult>> CreateEquipmentAsync(
        Guid ownerId,
        PreparedCreateEquipment create,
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
                return CommandResult<CreateEquipmentResult>.Failure(replayError);
            }

            var (ok, snapshot) = await this.LoadAndParseSingleAuditAsync<EquipmentDetails>(
                ownerId,
                existingOperation.Id,
                entityId: null,
                createAuditAction,
                EquipmentAuditSnapshots.TryParseEquipmentDetailsAudit,
                cancellationToken
            );
            if (!ok || snapshot is null || snapshot.ConcurrencyVersion != 1L)
            {
                return CommandResult<CreateEquipmentResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<CreateEquipmentResult>.Success(
                new CreateEquipmentResult(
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
            return CommandResult<CreateEquipmentResult>.Failure(userError);
        }

        var committedAt = InventoryAuditJson.TruncateToUtcMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        var equipmentId = Guid.NewGuid();
        var equipmentRow = new EquipmentRow
        {
            Id = equipmentId,
            UserId = ownerId,
            Kind = create.Kind,
            Name = create.Name,
            OperationalStatus = create.OperationalStatus,
            StatusNote = create.StatusNote,
            CapacityMl = create.CapacityMl,
            WorkingMinMl = create.WorkingMinMl,
            WorkingRecommendedMl = create.WorkingRecommendedMl,
            WorkingMaxMl = create.WorkingMaxMl,
            FermentationMaxMl = create.FermentationMaxMl,
            BoilOffMlPerHour = create.BoilOffMlPerHour,
            Notes = create.Notes,
            Metadata = null,
            CreatedAt = committedAt,
            UpdatedAt = committedAt,
            ConcurrencyVersion = 1L,
            ArchivedAt = null,
        };
        this.unitOfWork.Add(equipmentRow);

        var powerModels = new List<EquipmentPower>(create.PowerWatts.Count);
        foreach (var watts in create.PowerWatts)
        {
            var powerId = Guid.NewGuid();
            var powerRow = new EquipmentPowerRow
            {
                Id = powerId,
                UserId = ownerId,
                EquipmentId = equipmentId,
                Watts = watts,
                CreatedAt = committedAt,
                UpdatedAt = committedAt,
                ConcurrencyVersion = 1L,
                ArchivedAt = null,
            };
            this.unitOfWork.Add(powerRow);
            powerModels.Add(new EquipmentPower(powerId, watts, committedAt, committedAt, 1L, null));
        }

        var details = new EquipmentDetails(
            new EquipmentSummary(
                equipmentId,
                equipmentRow.Kind,
                equipmentRow.Name,
                equipmentRow.OperationalStatus,
                equipmentRow.StatusNote,
                equipmentRow.CapacityMl,
                equipmentRow.WorkingMinMl,
                equipmentRow.WorkingRecommendedMl,
                equipmentRow.WorkingMaxMl,
                equipmentRow.FermentationMaxMl,
                committedAt,
                committedAt,
                null
            ),
            equipmentRow.BoilOffMlPerHour,
            equipmentRow.Notes,
            1L,
            powerModels,
            null
        );

        var operationId = Guid.NewGuid();
        var operationRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            createOperationKind,
            create.IdempotencyKey,
            create.RequestHash,
            committedAt
        );
        using var auditDoc = EquipmentAuditSnapshots.CreateEquipmentDetailsAudit(details);
        var auditRow = CreateAuditRow(
            ownerId,
            operationId,
            equipmentId,
            createAuditAction,
            auditDoc,
            committedAt
        );

        this.unitOfWork.Add(operationRow);
        this.unitOfWork.Add(auditRow);

        var commitError = await CommitWithEquipmentConflictMappingAsync(
            transaction,
            cancellationToken
        );
        if (commitError is not null)
        {
            return CommandResult<CreateEquipmentResult>.Failure(commitError);
        }

        return CommandResult<CreateEquipmentResult>.Success(
            new CreateEquipmentResult(operationId, details, committedAt, WasReplayed: false)
        );
    }

    public async Task<CommandResult<UpdateEquipmentResult>> UpdateEquipmentAsync(
        Guid ownerId,
        PreparedUpdateEquipment update,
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
                return CommandResult<UpdateEquipmentResult>.Failure(replayError);
            }

            var (ok, snapshot) = await this.LoadAndParseSingleAuditAsync<EquipmentDetails>(
                ownerId,
                existingOperation.Id,
                update.EquipmentId,
                updateAuditAction,
                EquipmentAuditSnapshots.TryParseEquipmentDetailsAudit,
                cancellationToken
            );
            if (
                !ok
                || snapshot is null
                || snapshot.Equipment.EquipmentId != update.EquipmentId
                || snapshot.ConcurrencyVersion != checked(update.ExpectedConcurrencyVersion + 1L)
            )
            {
                return CommandResult<UpdateEquipmentResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<UpdateEquipmentResult>.Success(
                new UpdateEquipmentResult(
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
            return CommandResult<UpdateEquipmentResult>.Failure(userError);
        }

        var (equipment, loadError) = await this.LoadOwnedActiveEquipmentAsync(
            ownerId,
            update.EquipmentId,
            update.ExpectedConcurrencyVersion,
            cancellationToken
        );
        if (loadError is not null)
        {
            return CommandResult<UpdateEquipmentResult>.Failure(loadError);
        }

        var nextCapacity = update.CapacityMl.IsSpecified
            ? update.CapacityMl.Value
            : equipment!.CapacityMl;
        var nextWorkingMin = update.WorkingMinMl.IsSpecified
            ? update.WorkingMinMl.Value
            : equipment!.WorkingMinMl;
        var nextWorkingRec = update.WorkingRecommendedMl.IsSpecified
            ? update.WorkingRecommendedMl.Value
            : equipment!.WorkingRecommendedMl;
        var nextWorkingMax = update.WorkingMaxMl.IsSpecified
            ? update.WorkingMaxMl.Value
            : equipment!.WorkingMaxMl;
        var nextFermMax = update.FermentationMaxMl.IsSpecified
            ? update.FermentationMaxMl.Value
            : equipment!.FermentationMaxMl;

        var mergedBoundsError = EquipmentVolumeBounds.Validate(
            nextCapacity,
            nextWorkingMin,
            nextWorkingRec,
            nextWorkingMax,
            nextFermMax
        );
        if (mergedBoundsError is not null)
        {
            return CommandResult<UpdateEquipmentResult>.Failure(mergedBoundsError);
        }

        var committedAt = InventoryAuditJson.TruncateToUtcMicroseconds(
            this.timeProvider.GetUtcNow()
        );

        equipment!.Name = update.Name.IsSpecified ? update.Name.Value! : equipment.Name;
        equipment.OperationalStatus = update.OperationalStatus.IsSpecified
            ? update.OperationalStatus.Value!
            : equipment.OperationalStatus;
        equipment.StatusNote = update.StatusNote.IsSpecified
            ? update.StatusNote.Value
            : equipment.StatusNote;
        equipment.CapacityMl = nextCapacity;
        equipment.WorkingMinMl = nextWorkingMin;
        equipment.WorkingRecommendedMl = nextWorkingRec;
        equipment.WorkingMaxMl = nextWorkingMax;
        equipment.FermentationMaxMl = nextFermMax;
        equipment.BoilOffMlPerHour = update.BoilOffMlPerHour.IsSpecified
            ? update.BoilOffMlPerHour.Value
            : equipment.BoilOffMlPerHour;
        equipment.Notes = update.Notes.IsSpecified ? update.Notes.Value : equipment.Notes;
        equipment.UpdatedAt = committedAt;

        var nextVersion = this.AdvanceRowVersion(equipment, update.ExpectedConcurrencyVersion);

        var activePowers = await this
            .unitOfWork.GetTable<EquipmentPowerRow>()
            .AsNoTracking()
            .Where(p =>
                p.UserId == ownerId && p.EquipmentId == equipment.Id && p.ArchivedAt == null
            )
            .OrderBy(p => p.Watts)
            .ThenBy(p => p.Id)
            .Select(p => new EquipmentPower(
                p.Id,
                p.Watts,
                p.CreatedAt,
                p.UpdatedAt,
                p.ConcurrencyVersion,
                p.ArchivedAt
            ))
            .ToListAsync(cancellationToken);

        var activeDevice = await this
            .unitOfWork.GetTable<MeasurementDeviceRow>()
            .AsNoTracking()
            .Where(d =>
                d.UserId == ownerId && d.EquipmentId == equipment.Id && d.ArchivedAt == null
            )
            .Select(d => new EquipmentMeasurementDevice(
                d.Id,
                d.Kind,
                d.RawOffset,
                d.OffsetUnit,
                d.CalibrationTemperatureC,
                d.WortCorrectionFactor,
                d.Notes,
                d.CreatedAt,
                d.UpdatedAt,
                d.ConcurrencyVersion,
                d.ArchivedAt
            ))
            .FirstOrDefaultAsync(cancellationToken);

        var details = new EquipmentDetails(
            new EquipmentSummary(
                equipment.Id,
                equipment.Kind,
                equipment.Name,
                equipment.OperationalStatus,
                equipment.StatusNote,
                equipment.CapacityMl,
                equipment.WorkingMinMl,
                equipment.WorkingRecommendedMl,
                equipment.WorkingMaxMl,
                equipment.FermentationMaxMl,
                equipment.CreatedAt,
                committedAt,
                equipment.ArchivedAt
            ),
            equipment.BoilOffMlPerHour,
            equipment.Notes,
            nextVersion,
            activePowers,
            activeDevice
        );

        var operationId = Guid.NewGuid();
        var operationRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            updateOperationKind,
            update.IdempotencyKey,
            update.RequestHash,
            committedAt
        );
        using var auditDoc = EquipmentAuditSnapshots.CreateEquipmentDetailsAudit(details);
        var auditRow = CreateAuditRow(
            ownerId,
            operationId,
            equipment.Id,
            updateAuditAction,
            auditDoc,
            committedAt
        );

        this.unitOfWork.Add(operationRow);
        this.unitOfWork.Add(auditRow);

        var commitError = await CommitWithEquipmentConflictMappingAsync(
            transaction,
            cancellationToken
        );
        if (commitError is not null)
        {
            return CommandResult<UpdateEquipmentResult>.Failure(commitError);
        }

        var finalDetails = details with
        {
            ConcurrencyVersion = equipment.ConcurrencyVersion,
            Equipment = details.Equipment with { UpdatedAt = equipment.UpdatedAt },
        };

        return CommandResult<UpdateEquipmentResult>.Success(
            new UpdateEquipmentResult(operationId, finalDetails, committedAt, WasReplayed: false)
        );
    }

    public async Task<CommandResult<SetEquipmentPowersResult>> SetEquipmentPowersAsync(
        Guid ownerId,
        PreparedSetEquipmentPowers setPowers,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(setPowers);

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            setPowers.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            setPowers.IdempotencyKey,
            cancellationToken
        );
        if (existingOperation is not null)
        {
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                existingOperation,
                setPowersOperationKind,
                setPowers.RequestHash,
                setPowers.ExpectedConcurrencyVersion
            );
            if (replayError is not null)
            {
                return CommandResult<SetEquipmentPowersResult>.Failure(replayError);
            }

            var (ok, snapshot) =
                await this.LoadAndParseSingleAuditAsync<EquipmentAuditSnapshots.SetPowersAuditSnapshot>(
                    ownerId,
                    existingOperation.Id,
                    setPowers.EquipmentId,
                    setPowersAuditAction,
                    EquipmentAuditSnapshots.TryParseSetPowersAudit,
                    cancellationToken
                );
            if (
                !ok
                || snapshot is null
                || snapshot.EquipmentId != setPowers.EquipmentId
                || snapshot.EquipmentConcurrencyVersion
                    != checked(setPowers.ExpectedConcurrencyVersion + 1L)
            )
            {
                return CommandResult<SetEquipmentPowersResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<SetEquipmentPowersResult>.Success(
                new SetEquipmentPowersResult(
                    existingOperation.Id,
                    snapshot.EquipmentId,
                    snapshot.EquipmentConcurrencyVersion,
                    snapshot.UpdatedAt,
                    snapshot.Powers,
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
            return CommandResult<SetEquipmentPowersResult>.Failure(userError);
        }

        var (equipment, loadError) = await this.LoadOwnedActiveEquipmentAsync(
            ownerId,
            setPowers.EquipmentId,
            setPowers.ExpectedConcurrencyVersion,
            cancellationToken
        );
        if (loadError is not null)
        {
            return CommandResult<SetEquipmentPowersResult>.Failure(loadError);
        }

        var existingPowers = await this
            .unitOfWork.GetTable<EquipmentPowerRow>()
            .Where(p => p.UserId == ownerId && p.EquipmentId == equipment!.Id)
            .ToListAsync(cancellationToken);

        var byWatts = existingPowers.ToDictionary(p => p.Watts);
        var targetSet = setPowers.PowerWatts.ToHashSet();

        foreach (var existing in existingPowers)
        {
            var willReactivate =
                existing.ArchivedAt is not null && targetSet.Contains(existing.Watts);
            var willArchive = existing.ArchivedAt is null && !targetSet.Contains(existing.Watts);
            if ((willReactivate || willArchive) && existing.ConcurrencyVersion == long.MaxValue)
            {
                return CommandResult<SetEquipmentPowersResult>.Failure(
                    new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion")
                );
            }
        }

        var committedAt = InventoryAuditJson.TruncateToUtcMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        var resultingActiveEntries = new List<(EquipmentPowerRow Row, long ExpectedVersion)>(
            setPowers.PowerWatts.Count
        );

        foreach (var watts in setPowers.PowerWatts)
        {
            if (byWatts.TryGetValue(watts, out var existing))
            {
                if (existing.ArchivedAt is not null)
                {
                    existing.ArchivedAt = null;
                    existing.UpdatedAt = committedAt;
                    var nextPowerVersion = this.AdvancePowerVersion(existing);
                    resultingActiveEntries.Add((existing, nextPowerVersion));
                }
                else
                {
                    resultingActiveEntries.Add((existing, existing.ConcurrencyVersion));
                }
            }
            else
            {
                var createdPower = new EquipmentPowerRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    EquipmentId = equipment!.Id,
                    Watts = watts,
                    CreatedAt = committedAt,
                    UpdatedAt = committedAt,
                    ConcurrencyVersion = 1L,
                    ArchivedAt = null,
                };
                this.unitOfWork.Add(createdPower);
                resultingActiveEntries.Add((createdPower, 1L));
            }
        }

        foreach (var existing in existingPowers)
        {
            if (existing.ArchivedAt is null && !targetSet.Contains(existing.Watts))
            {
                existing.ArchivedAt = committedAt;
                existing.UpdatedAt = committedAt;
                this.AdvancePowerVersion(existing);
            }
        }

        equipment!.UpdatedAt = committedAt;
        var nextParentVersion = this.AdvanceRowVersion(
            equipment,
            setPowers.ExpectedConcurrencyVersion
        );

        var orderedEntries = resultingActiveEntries
            .OrderBy(e => e.Row.Watts)
            .ThenBy(e => e.Row.Id)
            .ToList();

        var auditPowerModels = orderedEntries
            .Select(e => new EquipmentPower(
                e.Row.Id,
                e.Row.Watts,
                e.Row.CreatedAt,
                e.Row.UpdatedAt,
                e.ExpectedVersion,
                e.Row.ArchivedAt
            ))
            .ToList();

        var operationId = Guid.NewGuid();
        var operationRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            setPowersOperationKind,
            setPowers.IdempotencyKey,
            setPowers.RequestHash,
            committedAt
        );
        using var auditDoc = EquipmentAuditSnapshots.CreateSetPowersAudit(
            equipment.Id,
            nextParentVersion,
            committedAt,
            auditPowerModels
        );
        var auditRow = CreateAuditRow(
            ownerId,
            operationId,
            equipment.Id,
            setPowersAuditAction,
            auditDoc,
            committedAt
        );

        this.unitOfWork.Add(operationRow);
        this.unitOfWork.Add(auditRow);

        var commitError = await CommitWithEquipmentConflictMappingAsync(
            transaction,
            cancellationToken
        );
        if (commitError is not null)
        {
            return CommandResult<SetEquipmentPowersResult>.Failure(commitError);
        }

        var finalPowerModels = orderedEntries
            .Select(e => new EquipmentPower(
                e.Row.Id,
                e.Row.Watts,
                e.Row.CreatedAt,
                e.Row.UpdatedAt,
                e.Row.ConcurrencyVersion,
                e.Row.ArchivedAt
            ))
            .ToList();

        return CommandResult<SetEquipmentPowersResult>.Success(
            new SetEquipmentPowersResult(
                operationId,
                equipment.Id,
                equipment.ConcurrencyVersion,
                equipment.UpdatedAt,
                finalPowerModels,
                committedAt,
                WasReplayed: false
            )
        );
    }

    public async Task<CommandResult<ArchiveEquipmentResult>> ArchiveEquipmentAsync(
        Guid ownerId,
        PreparedArchiveEquipment archive,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(archive);

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            archive.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            archive.IdempotencyKey,
            cancellationToken
        );
        if (existingOperation is not null)
        {
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                existingOperation,
                archiveOperationKind,
                archive.RequestHash,
                archive.ExpectedConcurrencyVersion
            );
            if (replayError is not null)
            {
                return CommandResult<ArchiveEquipmentResult>.Failure(replayError);
            }

            var (ok, snapshot) =
                await this.LoadAndParseSingleAuditAsync<EquipmentAuditSnapshots.ArchiveEquipmentAuditSnapshot>(
                    ownerId,
                    existingOperation.Id,
                    archive.EquipmentId,
                    archiveAuditAction,
                    EquipmentAuditSnapshots.TryParseArchiveAudit,
                    cancellationToken
                );
            if (
                !ok
                || snapshot is null
                || snapshot.EquipmentId != archive.EquipmentId
                || snapshot.ConcurrencyVersion != checked(archive.ExpectedConcurrencyVersion + 1L)
            )
            {
                return CommandResult<ArchiveEquipmentResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<ArchiveEquipmentResult>.Success(
                new ArchiveEquipmentResult(
                    existingOperation.Id,
                    snapshot.EquipmentId,
                    snapshot.Kind,
                    snapshot.Name,
                    snapshot.ArchivedAt,
                    snapshot.ConcurrencyVersion,
                    snapshot.ActiveOccupancies,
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
            return CommandResult<ArchiveEquipmentResult>.Failure(userError);
        }

        var (equipment, loadError) = await this.LoadOwnedActiveEquipmentAsync(
            ownerId,
            archive.EquipmentId,
            archive.ExpectedConcurrencyVersion,
            cancellationToken
        );
        if (loadError is not null)
        {
            return CommandResult<ArchiveEquipmentResult>.Failure(loadError);
        }

        var activeOccupancies = await (
            from use in this.unitOfWork.GetTable<BrewEquipmentUseRow>().AsNoTracking()
            join session in this.unitOfWork.GetTable<BrewSessionRow>().AsNoTracking()
                on use.BrewSessionId equals session.Id
            where
                use.UserId == ownerId
                && session.UserId == ownerId
                && use.EquipmentId == equipment!.Id
                && use.EndedAt == null
            orderby use.StartedAt, use.Id
            select new EquipmentOccupancySummary(
                use.Id,
                use.BrewSessionId,
                use.BrewPlanId,
                session.Name,
                session.Status,
                use.Role,
                use.StartedAt
            )
        ).ToListAsync(cancellationToken);

        var committedAt = InventoryAuditJson.TruncateToUtcMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        equipment!.ArchivedAt = committedAt;
        equipment.UpdatedAt = committedAt;
        var nextVersion = this.AdvanceRowVersion(equipment, archive.ExpectedConcurrencyVersion);

        var operationId = Guid.NewGuid();
        var operationRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            archiveOperationKind,
            archive.IdempotencyKey,
            archive.RequestHash,
            committedAt
        );
        using var auditDoc = EquipmentAuditSnapshots.CreateArchiveAudit(
            equipment.Id,
            equipment.Kind,
            equipment.Name,
            committedAt,
            nextVersion,
            archive.Reason,
            activeOccupancies
        );
        var auditRow = CreateAuditRow(
            ownerId,
            operationId,
            equipment.Id,
            archiveAuditAction,
            auditDoc,
            committedAt
        );

        this.unitOfWork.Add(operationRow);
        this.unitOfWork.Add(auditRow);

        var commitError = await CommitWithEquipmentConflictMappingAsync(
            transaction,
            cancellationToken
        );
        if (commitError is not null)
        {
            return CommandResult<ArchiveEquipmentResult>.Failure(commitError);
        }

        return CommandResult<ArchiveEquipmentResult>.Success(
            new ArchiveEquipmentResult(
                operationId,
                equipment.Id,
                equipment.Kind,
                equipment.Name,
                committedAt,
                equipment.ConcurrencyVersion,
                activeOccupancies,
                committedAt,
                WasReplayed: false
            )
        );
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

    private async Task<(
        EquipmentRow? Equipment,
        CommandError? Error
    )> LoadOwnedActiveEquipmentAsync(
        Guid ownerId,
        Guid equipmentId,
        long expectedConcurrencyVersion,
        CancellationToken cancellationToken
    )
    {
        var equipment = await this
            .unitOfWork.GetTable<EquipmentRow>()
            .SingleOrDefaultAsync(
                e => e.UserId == ownerId && e.Id == equipmentId,
                cancellationToken
            );
        if (equipment is null)
        {
            return (null, new CommandError(CommandFailureKind.NotFound, "EquipmentId"));
        }

        if (equipment.ArchivedAt is not null)
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "EquipmentId"));
        }

        if (
            equipment.ConcurrencyVersion == long.MaxValue
            || equipment.ConcurrencyVersion != expectedConcurrencyVersion
        )
        {
            return (
                null,
                new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion")
            );
        }

        return (equipment, null);
    }

    private long AdvanceRowVersion(EquipmentRow equipment, long expectedConcurrencyVersion)
    {
        var nextVersion = checked(expectedConcurrencyVersion + 1L);
        var entry = this.dbContext.Entry(equipment);
        if (entry.State != EntityState.Detached)
        {
            entry.Property(nameof(EquipmentRow.UpdatedAt)).IsModified = true;
        }
        else
        {
            equipment.ConcurrencyVersion = nextVersion;
        }

        return nextVersion;
    }

    private long AdvancePowerVersion(EquipmentPowerRow power)
    {
        var nextVersion = checked(power.ConcurrencyVersion + 1L);
        var entry = this.dbContext.Entry(power);
        if (entry.State != EntityState.Detached)
        {
            entry.Property(nameof(EquipmentPowerRow.UpdatedAt)).IsModified = true;
        }
        else
        {
            power.ConcurrencyVersion = nextVersion;
        }

        return nextVersion;
    }

    private async Task<(bool Ok, T? Parsed)> LoadAndParseSingleAuditAsync<T>(
        Guid ownerId,
        Guid operationId,
        Guid? entityId,
        string action,
        InventoryOperationPersistence.AuditDocumentParser<T> parser,
        CancellationToken cancellationToken
    )
    {
        var query = this
            .unitOfWork.GetTable<DomainAuditRow>()
            .AsNoTracking()
            .Where(a =>
                a.UserId == ownerId
                && a.OperationId == operationId
                && a.EntityKind == auditEntityKind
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

    private static DomainAuditRow CreateAuditRow(
        Guid ownerId,
        Guid operationId,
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
            EntityKind = auditEntityKind,
            EntityId = entityId,
            Action = action,
            Details = details,
            CreatedAt = committedAt,
        };

    private static async Task<CommandError?> CommitWithEquipmentConflictMappingAsync(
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
        catch (DbUpdateException ex)
            when (ex.GetBaseException()
                    is PostgresException
                    {
                        SqlState: PostgresErrorCodes.UniqueViolation,
                        ConstraintName: powerWattsUniqueConstraint
                    }
            )
        {
            return new CommandError(CommandFailureKind.Conflict, "PowerWatts");
        }
    }
}
