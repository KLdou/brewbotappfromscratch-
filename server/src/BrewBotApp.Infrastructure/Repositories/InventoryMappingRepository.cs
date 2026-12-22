using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class InventoryMappingRepository : IInventoryMappingRepository
{
    private const string operationKind = "MapInventoryPackageCanonical";
    private const string auditActionMapped = "InventoryPackageCanonicalMapped";

    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;

    public InventoryMappingRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider timeProvider
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<CommandResult<MapInventoryPackageCanonicalResult>> MapPackageToCanonicalAsync(
        Guid ownerId,
        PreparedInventoryPackageMapping mapping,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(mapping);
        cancellationToken.ThrowIfCancellationRequested();

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            mapping.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            mapping.IdempotencyKey,
            cancellationToken
        );
        if (existingOperation is not null)
        {
            var replayResult = await this.ReplayExistingOperationAsync(
                ownerId,
                mapping,
                existingOperation,
                cancellationToken
            );
            if (replayResult.IsSuccess)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
            }

            return replayResult;
        }

        await InventoryWriteLocks.AcquireOwnerStockLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var targetCanonical = await this.LoadActiveTargetCanonicalAsync(
            mapping.CanonicalIngredientId,
            cancellationToken
        );
        if (targetCanonical is null)
        {
            return Failure(
                CommandFailureKind.NotFound,
                nameof(PreparedInventoryPackageMapping.CanonicalIngredientId)
            );
        }

        var (package, loadError) =
            await InventoryOperationPersistence.LoadOwnedPackageForWriteAsync(
                this.unitOfWork,
                ownerId,
                mapping.PackageId,
                mapping.ExpectedConcurrencyVersion,
                cancellationToken
            );
        if (loadError is not null)
        {
            return CommandResult<MapInventoryPackageCanonicalResult>.Failure(loadError);
        }

        if (package!.CanonicalIngredientId == mapping.CanonicalIngredientId)
        {
            return Failure(
                CommandFailureKind.Conflict,
                nameof(PreparedInventoryPackageMapping.CanonicalIngredientId)
            );
        }

        var previousCanonicalId = package.CanonicalIngredientId;
        var previousIngredientKind = package.IngredientKind;
        var previousCanonicalName = previousCanonicalId is Guid oldCanonicalId
            ? await InventoryOperationPersistence.ResolveCanonicalNameAsync(
                this.unitOfWork,
                oldCanonicalId,
                cancellationToken
            )
            : null;

        var updatedUsageCount = await this.UpdatePackageUsageCanonicalIdsAsync(
            ownerId,
            package.Id,
            targetCanonical.Id,
            cancellationToken
        );

        var affectedReservations = await this.LoadAffectedReservationsAsync(
            ownerId,
            package.Id,
            cancellationToken
        );

        var committedAt = InventoryAuditJson.TruncateToUtcMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        var resultingVersion = package.ConcurrencyVersion + 1L;
        var operationId = Guid.NewGuid();
        var mappingEventId = Guid.NewGuid();
        var auditId = Guid.NewGuid();

        package.CanonicalIngredientId = targetCanonical.Id;
        package.IngredientKind = targetCanonical.Kind;
        package.UpdatedAt = committedAt;
        InventoryOperationPersistence.MarkUpdatedAtModifiedIfAttached(this.dbContext, package);

        this.unitOfWork.Add(
            InventoryOperationPersistence.CreateOperationRow(
                operationId,
                ownerId,
                operationKind,
                mapping.IdempotencyKey,
                mapping.RequestHash,
                committedAt
            )
        );

        this.unitOfWork.Add(
            new InventoryMappingEventRow
            {
                Id = mappingEventId,
                UserId = ownerId,
                InventoryItemId = package.Id,
                OldCanonicalId = previousCanonicalId,
                NewCanonicalId = targetCanonical.Id,
                OperationId = operationId,
                CreatedAt = committedAt,
            }
        );

        using var auditDetails = InventoryMappingAuditSnapshot.Serialize(
            mappingEventId,
            previousCanonicalId,
            previousCanonicalName,
            targetCanonical.Id,
            targetCanonical.Name,
            previousIngredientKind,
            targetCanonical.Kind,
            updatedUsageCount,
            affectedReservations
        );

        this.unitOfWork.Add(
            InventoryOperationPersistence.CreateAuditRow(
                auditId,
                ownerId,
                operationId,
                package.Id,
                auditActionMapped,
                auditDetails,
                committedAt
            )
        );

        var commitError = await InventoryOperationPersistence.ExecuteCommitWithConflictMappingAsync(
            transaction,
            cancellationToken
        );
        if (commitError is not null)
        {
            return CommandResult<MapInventoryPackageCanonicalResult>.Failure(commitError);
        }

        return CommandResult<MapInventoryPackageCanonicalResult>.Success(
            new MapInventoryPackageCanonicalResult(
                operationId,
                package.Id,
                mappingEventId,
                previousCanonicalId,
                previousCanonicalName,
                targetCanonical.Id,
                targetCanonical.Name,
                previousIngredientKind,
                targetCanonical.Kind,
                updatedUsageCount,
                affectedReservations,
                resultingVersion,
                committedAt,
                false
            )
        );
    }

    private Task<CanonicalTarget?> LoadActiveTargetCanonicalAsync(
        Guid canonicalIngredientId,
        CancellationToken cancellationToken
    ) =>
        this
            .unitOfWork.GetTable<CanonicalIngredientRow>()
            .AsNoTracking()
            .Where(c => c.Id == canonicalIngredientId && c.IsActive)
            .Select(c => new CanonicalTarget(c.Id, c.Name, c.Kind))
            .SingleOrDefaultAsync(cancellationToken);

    private async Task<int> UpdatePackageUsageCanonicalIdsAsync(
        Guid ownerId,
        Guid packageId,
        Guid targetCanonicalId,
        CancellationToken cancellationToken
    )
    {
        var usages = await this
            .unitOfWork.GetTable<BrewIngredientUsageRow>()
            .Where(u => u.UserId == ownerId && u.InventoryItemId == packageId)
            .ToListAsync(cancellationToken);

        var updatedUsageCount = 0;
        foreach (var usage in usages)
        {
            if (usage.CanonicalIngredientId != targetCanonicalId)
            {
                usage.CanonicalIngredientId = targetCanonicalId;
                updatedUsageCount++;
            }
        }

        return updatedUsageCount;
    }

    private Task<List<AffectedInventoryReservation>> LoadAffectedReservationsAsync(
        Guid ownerId,
        Guid packageId,
        CancellationToken cancellationToken
    ) =>
        this
            .unitOfWork.GetTable<InventoryReservationRow>()
            .AsNoTracking()
            .Where(r =>
                r.UserId == ownerId
                && r.InventoryItemId == packageId
                && r.Status == InventoryOperationPersistence.ReservationStatusActive
            )
            .OrderBy(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .Select(r => new AffectedInventoryReservation(
                r.Id,
                r.BrewPlanId,
                r.PlanIngredientId,
                r.CanonicalIngredientId,
                r.RequiredAmount,
                r.FulfilledAmount,
                r.ReservedAmount,
                r.RequiredUnit
            ))
            .ToListAsync(cancellationToken);

    private async Task<
        CommandResult<MapInventoryPackageCanonicalResult>
    > ReplayExistingOperationAsync(
        Guid ownerId,
        PreparedInventoryPackageMapping mapping,
        InventoryOperationPersistence.ExistingOperation existingOperation,
        CancellationToken cancellationToken
    )
    {
        var headerError = InventoryOperationPersistence.ValidateReplayHeader(
            existingOperation,
            operationKind,
            mapping.RequestHash,
            mapping.ExpectedConcurrencyVersion
        );
        if (headerError is not null)
        {
            return CommandResult<MapInventoryPackageCanonicalResult>.Failure(headerError);
        }

        var mappingEvent = await this.LoadAndValidateMappingEventAsync(
            ownerId,
            existingOperation.Id,
            mapping,
            cancellationToken
        );
        if (mappingEvent is null)
        {
            return Failure(
                CommandFailureKind.InvalidData,
                nameof(PreparedInventoryPackageMapping.IdempotencyKey)
            );
        }

        var (ok, parsed) =
            await InventoryOperationPersistence.LoadAndParseSingleAuditAsync<InventoryMappingAuditSnapshot.ParsedMappingAudit>(
                this.unitOfWork,
                ownerId,
                existingOperation.Id,
                mapping.PackageId,
                auditActionMapped,
                (
                    System.Text.Json.JsonDocument? document,
                    out InventoryMappingAuditSnapshot.ParsedMappingAudit? snapshot
                ) =>
                    InventoryMappingAuditSnapshot.TryParse(
                        document,
                        mappingEvent.Id,
                        mappingEvent.OldCanonicalId,
                        mapping.CanonicalIngredientId,
                        out snapshot
                    ),
                cancellationToken
            );
        if (!ok)
        {
            return Failure(
                CommandFailureKind.InvalidData,
                nameof(PreparedInventoryPackageMapping.IdempotencyKey)
            );
        }

        return CommandResult<MapInventoryPackageCanonicalResult>.Success(
            new MapInventoryPackageCanonicalResult(
                existingOperation.Id,
                mapping.PackageId,
                parsed!.MappingEventId,
                parsed.PreviousCanonicalIngredientId,
                parsed.PreviousCanonicalName,
                parsed.NewCanonicalIngredientId,
                parsed.NewCanonicalName,
                parsed.PreviousIngredientKind,
                parsed.ResolvedIngredientKind,
                parsed.UpdatedUsageCount,
                parsed.AffectedReservations,
                mapping.ExpectedConcurrencyVersion + 1L,
                existingOperation.CommittedAt!.Value,
                true
            )
        );
    }

    private async Task<MappingEventProjection?> LoadAndValidateMappingEventAsync(
        Guid ownerId,
        Guid operationId,
        PreparedInventoryPackageMapping mapping,
        CancellationToken cancellationToken
    )
    {
        var mappingEvents = await this
            .unitOfWork.GetTable<InventoryMappingEventRow>()
            .AsNoTracking()
            .Where(e => e.UserId == ownerId && e.OperationId == operationId)
            .Select(e => new MappingEventProjection(
                e.Id,
                e.InventoryItemId,
                e.OldCanonicalId,
                e.NewCanonicalId
            ))
            .ToListAsync(cancellationToken);

        if (mappingEvents.Count != 1)
        {
            return null;
        }

        var mappingEvent = mappingEvents[0];
        if (
            mappingEvent.InventoryItemId != mapping.PackageId
            || mappingEvent.NewCanonicalId != mapping.CanonicalIngredientId
            || mappingEvent.OldCanonicalId == mapping.CanonicalIngredientId
        )
        {
            return null;
        }

        return mappingEvent;
    }

    private static CommandResult<MapInventoryPackageCanonicalResult> Failure(
        CommandFailureKind kind,
        string field
    ) => CommandResult<MapInventoryPackageCanonicalResult>.Failure(new CommandError(kind, field));

    private sealed record CanonicalTarget(Guid Id, string Name, string Kind);

    private sealed record MappingEventProjection(
        Guid Id,
        Guid InventoryItemId,
        Guid? OldCanonicalId,
        Guid? NewCanonicalId
    );
}
