using System.Text.Json;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Application.WaterChemistry;
using BrewBotApp.Application.WaterChemistry.Models.Commands;
using BrewBotApp.Application.WaterChemistry.Models.Results;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class WaterProfileWriteRepository : IWaterProfileWriteRepository
{
    private const string createOperationKind = "CreateWaterProfile";
    private const string updateOperationKind = "UpdateWaterProfile";
    private const string archiveOperationKind = "ArchiveWaterProfile";

    private const string auditEntityKind = "WaterProfile";
    private const string createAuditAction = "WaterProfileCreated";
    private const string updateAuditAction = "WaterProfileUpdated";
    private const string archiveAuditAction = "WaterProfileArchived";

    private const string sourceDocForeignKeyConstraint =
        "fk_water_profile_source_document_version_id";

    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;

    public WaterProfileWriteRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider timeProvider
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<CommandResult<CreateWaterProfileResult>> CreateProfileAsync(
        Guid ownerId,
        PreparedCreateWaterProfile create,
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
                return CommandResult<CreateWaterProfileResult>.Failure(replayError);
            }

            var (ok, snapshot) = await this.LoadAndParseSingleAuditAsync<WaterProfileDetails>(
                ownerId,
                existingOperation.Id,
                entityId: null,
                createAuditAction,
                WaterProfileAuditSnapshots.TryParseWaterProfileDetailsAudit,
                cancellationToken
            );
            if (!ok || snapshot is null || snapshot.ConcurrencyVersion != 1L)
            {
                return CommandResult<CreateWaterProfileResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            return CommandResult<CreateWaterProfileResult>.Success(
                new CreateWaterProfileResult(
                    existingOperation.Id,
                    snapshot,
                    existingOperation.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        await WaterWriteLocks.AcquireOwnerWaterProfileLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var userError = await this.VerifyActiveUserAsync(ownerId, cancellationToken);
        if (userError is not null)
        {
            return CommandResult<CreateWaterProfileResult>.Failure(userError);
        }

        var docError = await this.VerifySourceDocumentVersionAsync(
            create.SourceDocumentVersionId,
            cancellationToken
        );
        if (docError is not null)
        {
            return CommandResult<CreateWaterProfileResult>.Failure(docError);
        }

        var committedAt = InventoryAuditJson.TruncateToUtcMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        var operationId = Guid.NewGuid();
        var profileId = Guid.NewGuid();

        var row = new WaterProfileRow
        {
            Id = profileId,
            UserId = ownerId,
            Name = create.Name,
            CaPpm = create.CaPpm,
            MgPpm = create.MgPpm,
            NaPpm = create.NaPpm,
            ClPpm = create.ClPpm,
            So4Ppm = create.So4Ppm,
            Hco3Ppm = create.Hco3Ppm,
            Ph = create.Ph,
            SourceDocumentVersionId = create.SourceDocumentVersionId,
            Notes = create.Notes,
            CreatedAt = committedAt,
            UpdatedAt = committedAt,
            ConcurrencyVersion = 1L,
            ArchivedAt = null,
        };
        this.unitOfWork.Add(row);

        var details = BuildDetails(row, row.ConcurrencyVersion);

        var operationRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            createOperationKind,
            create.IdempotencyKey,
            create.RequestHash,
            committedAt
        );
        this.unitOfWork.Add(operationRow);

        using var auditDoc = WaterProfileAuditSnapshots.CreateWaterProfileDetailsAudit(details);
        this.unitOfWork.Add(
            CreateAuditRow(ownerId, operationId, row.Id, createAuditAction, auditDoc, committedAt)
        );

        var commitError = await CommitWithForeignKeyMappingAsync(
            this.unitOfWork,
            transaction,
            cancellationToken
        );
        if (commitError is not null)
        {
            return CommandResult<CreateWaterProfileResult>.Failure(commitError);
        }

        return CommandResult<CreateWaterProfileResult>.Success(
            new CreateWaterProfileResult(operationId, details, committedAt, WasReplayed: false)
        );
    }

    public async Task<CommandResult<UpdateWaterProfileResult>> UpdateProfileAsync(
        Guid ownerId,
        PreparedUpdateWaterProfile update,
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
                return CommandResult<UpdateWaterProfileResult>.Failure(replayError);
            }

            var (ok, snapshot) = await this.LoadAndParseSingleAuditAsync<WaterProfileDetails>(
                ownerId,
                existingOperation.Id,
                update.WaterProfileId,
                updateAuditAction,
                WaterProfileAuditSnapshots.TryParseWaterProfileDetailsAudit,
                cancellationToken
            );
            if (
                !ok
                || snapshot is null
                || snapshot.WaterProfileId != update.WaterProfileId
                || snapshot.ConcurrencyVersion != checked(update.ExpectedConcurrencyVersion + 1L)
            )
            {
                return CommandResult<UpdateWaterProfileResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            return CommandResult<UpdateWaterProfileResult>.Success(
                new UpdateWaterProfileResult(
                    existingOperation.Id,
                    snapshot,
                    existingOperation.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        await WaterWriteLocks.AcquireOwnerWaterProfileLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var userError = await this.VerifyActiveUserAsync(ownerId, cancellationToken);
        if (userError is not null)
        {
            return CommandResult<UpdateWaterProfileResult>.Failure(userError);
        }

        var (row, loadError) = await this.LoadOwnedActiveProfileAsync(
            ownerId,
            update.WaterProfileId,
            update.ExpectedConcurrencyVersion,
            cancellationToken
        );
        if (loadError is not null)
        {
            return CommandResult<UpdateWaterProfileResult>.Failure(loadError);
        }

        if (
            update.SourceDocumentVersionId.IsSpecified
            && update.SourceDocumentVersionId.Value.HasValue
        )
        {
            var docError = await this.VerifySourceDocumentVersionAsync(
                update.SourceDocumentVersionId.Value,
                cancellationToken
            );
            if (docError is not null)
            {
                return CommandResult<UpdateWaterProfileResult>.Failure(docError);
            }
        }

        var committedAt = InventoryAuditJson.TruncateToUtcMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        var operationId = Guid.NewGuid();

        row!.Name = update.Name.IsSpecified ? update.Name.Value! : row.Name;
        row.CaPpm = update.CaPpm.IsSpecified ? update.CaPpm.Value : row.CaPpm;
        row.MgPpm = update.MgPpm.IsSpecified ? update.MgPpm.Value : row.MgPpm;
        row.NaPpm = update.NaPpm.IsSpecified ? update.NaPpm.Value : row.NaPpm;
        row.ClPpm = update.ClPpm.IsSpecified ? update.ClPpm.Value : row.ClPpm;
        row.So4Ppm = update.So4Ppm.IsSpecified ? update.So4Ppm.Value : row.So4Ppm;
        row.Hco3Ppm = update.Hco3Ppm.IsSpecified ? update.Hco3Ppm.Value : row.Hco3Ppm;
        row.Ph = update.Ph.IsSpecified ? update.Ph.Value : row.Ph;
        row.SourceDocumentVersionId = update.SourceDocumentVersionId.IsSpecified
            ? update.SourceDocumentVersionId.Value
            : row.SourceDocumentVersionId;
        row.Notes = update.Notes.IsSpecified ? update.Notes.Value : row.Notes;
        row.UpdatedAt = committedAt;

        var nextVersion = this.AdvanceRowVersion(row, update.ExpectedConcurrencyVersion);
        var auditDetails = BuildDetails(row, nextVersion);

        var operationRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            updateOperationKind,
            update.IdempotencyKey,
            update.RequestHash,
            committedAt
        );
        this.unitOfWork.Add(operationRow);

        using var auditDoc = WaterProfileAuditSnapshots.CreateWaterProfileDetailsAudit(
            auditDetails
        );
        this.unitOfWork.Add(
            CreateAuditRow(ownerId, operationId, row.Id, updateAuditAction, auditDoc, committedAt)
        );

        var commitError = await CommitWithForeignKeyMappingAsync(
            this.unitOfWork,
            transaction,
            cancellationToken
        );
        if (commitError is not null)
        {
            return CommandResult<UpdateWaterProfileResult>.Failure(commitError);
        }

        var finalDetails = BuildDetails(row, row.ConcurrencyVersion);
        return CommandResult<UpdateWaterProfileResult>.Success(
            new UpdateWaterProfileResult(operationId, finalDetails, committedAt, WasReplayed: false)
        );
    }

    public async Task<CommandResult<ArchiveWaterProfileResult>> ArchiveProfileAsync(
        Guid ownerId,
        PreparedArchiveWaterProfile archive,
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
                return CommandResult<ArchiveWaterProfileResult>.Failure(replayError);
            }

            var (ok, snapshot) =
                await this.LoadAndParseSingleAuditAsync<WaterProfileAuditSnapshots.ArchiveWaterProfileAuditSnapshot>(
                    ownerId,
                    existingOperation.Id,
                    archive.WaterProfileId,
                    archiveAuditAction,
                    WaterProfileAuditSnapshots.TryParseArchiveAudit,
                    cancellationToken
                );
            if (
                !ok
                || snapshot is null
                || snapshot.WaterProfileId != archive.WaterProfileId
                || snapshot.ConcurrencyVersion != checked(archive.ExpectedConcurrencyVersion + 1L)
            )
            {
                return CommandResult<ArchiveWaterProfileResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            return CommandResult<ArchiveWaterProfileResult>.Success(
                new ArchiveWaterProfileResult(
                    existingOperation.Id,
                    snapshot.WaterProfileId,
                    snapshot.Name,
                    snapshot.ArchivedAt,
                    snapshot.ConcurrencyVersion,
                    existingOperation.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        await WaterWriteLocks.AcquireOwnerWaterProfileLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var userError = await this.VerifyActiveUserAsync(ownerId, cancellationToken);
        if (userError is not null)
        {
            return CommandResult<ArchiveWaterProfileResult>.Failure(userError);
        }

        var (row, loadError) = await this.LoadOwnedActiveProfileAsync(
            ownerId,
            archive.WaterProfileId,
            archive.ExpectedConcurrencyVersion,
            cancellationToken
        );
        if (loadError is not null)
        {
            return CommandResult<ArchiveWaterProfileResult>.Failure(loadError);
        }

        var committedAt = InventoryAuditJson.TruncateToUtcMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        row!.ArchivedAt = committedAt;
        row.UpdatedAt = committedAt;
        var nextVersion = this.AdvanceRowVersion(row, archive.ExpectedConcurrencyVersion);

        var operationId = Guid.NewGuid();
        var operationRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            archiveOperationKind,
            archive.IdempotencyKey,
            archive.RequestHash,
            committedAt
        );
        this.unitOfWork.Add(operationRow);

        using var auditDoc = WaterProfileAuditSnapshots.CreateArchiveAudit(
            row.Id,
            row.Name,
            committedAt,
            nextVersion,
            archive.Reason
        );
        this.unitOfWork.Add(
            CreateAuditRow(ownerId, operationId, row.Id, archiveAuditAction, auditDoc, committedAt)
        );

        var commitError = await CommitWithForeignKeyMappingAsync(
            this.unitOfWork,
            transaction,
            cancellationToken
        );
        if (commitError is not null)
        {
            return CommandResult<ArchiveWaterProfileResult>.Failure(commitError);
        }

        return CommandResult<ArchiveWaterProfileResult>.Success(
            new ArchiveWaterProfileResult(
                operationId,
                row.Id,
                row.Name,
                committedAt,
                row.ConcurrencyVersion,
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

    private async Task<CommandError?> VerifySourceDocumentVersionAsync(
        Guid? sourceDocumentVersionId,
        CancellationToken cancellationToken
    )
    {
        if (!sourceDocumentVersionId.HasValue)
        {
            return null;
        }

        var docId = sourceDocumentVersionId.Value;
        var exists = await this
            .unitOfWork.GetTable<KnowledgeDocumentVersionRow>()
            .AsNoTracking()
            .AnyAsync(d => d.Id == docId, cancellationToken);

        return exists
            ? null
            : new CommandError(CommandFailureKind.NotFound, "SourceDocumentVersionId");
    }

    private async Task<(WaterProfileRow? Profile, CommandError? Error)> LoadOwnedActiveProfileAsync(
        Guid ownerId,
        Guid waterProfileId,
        long expectedConcurrencyVersion,
        CancellationToken cancellationToken
    )
    {
        var row = await this
            .unitOfWork.GetTable<WaterProfileRow>()
            .SingleOrDefaultAsync(
                w => w.UserId == ownerId && w.Id == waterProfileId,
                cancellationToken
            );

        if (row is null)
        {
            return (null, new CommandError(CommandFailureKind.NotFound, "WaterProfileId"));
        }

        if (row.ArchivedAt is not null)
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "WaterProfileId"));
        }

        if (
            row.ConcurrencyVersion == long.MaxValue
            || row.ConcurrencyVersion != expectedConcurrencyVersion
        )
        {
            return (
                null,
                new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion")
            );
        }

        return (row, null);
    }

    private long AdvanceRowVersion(WaterProfileRow row, long expectedConcurrencyVersion)
    {
        var nextVersion = checked(expectedConcurrencyVersion + 1L);
        var entry = this.dbContext.Entry(row);
        if (entry.State != EntityState.Detached)
        {
            entry.Property(nameof(WaterProfileRow.UpdatedAt)).IsModified = true;
        }
        else
        {
            row.ConcurrencyVersion = nextVersion;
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

    private static WaterProfileDetails BuildDetails(WaterProfileRow row, long concurrencyVersion)
    {
        var eval = WaterProfileChemistryEvaluator.Evaluate(
            row.CaPpm,
            row.MgPpm,
            row.NaPpm,
            row.ClPpm,
            row.So4Ppm,
            row.Hco3Ppm,
            row.Ph
        );

        return new WaterProfileDetails(
            row.Id,
            row.Name,
            row.CaPpm,
            row.MgPpm,
            row.NaPpm,
            row.ClPpm,
            row.So4Ppm,
            row.Hco3Ppm,
            row.Ph,
            eval.ChemistryStatus,
            eval.KnownIons,
            eval.UnknownIons,
            eval.IsPhKnown,
            row.SourceDocumentVersionId,
            row.Notes,
            row.CreatedAt,
            row.UpdatedAt,
            concurrencyVersion,
            row.ArchivedAt
        );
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

    private static async Task<CommandError?> CommitWithForeignKeyMappingAsync(
        IUnitOfWork unitOfWork,
        IUnitOfWorkTransaction transaction,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await InventoryOperationPersistence.ExecuteCommitWithConflictMappingAsync(
                unitOfWork,
                transaction,
                cancellationToken
            );
        }
        catch (DbUpdateException ex)
            when (ex.GetBaseException()
                    is PostgresException
                    {
                        SqlState: PostgresErrorCodes.ForeignKeyViolation,
                        ConstraintName: sourceDocForeignKeyConstraint
                    }
            )
        {
            return new CommandError(CommandFailureKind.NotFound, "SourceDocumentVersionId");
        }
    }
}
