using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Notifications;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class ReminderAcknowledgementWriteRepository
    : IReminderAcknowledgementWriteRepository
{
    internal readonly record struct LockPrimitives(
        Func<BrewBotDbContext, Guid, string, CancellationToken, Task> AcquireIdempotencyLockAsync,
        Func<BrewBotDbContext, Guid, CancellationToken, Task> AcquireAccountLockAsync,
        Func<BrewBotDbContext, Guid, CancellationToken, Task> AcquirePlanLockAsync,
        Func<BrewBotDbContext, Guid, CancellationToken, Task> AcquireSessionLockAsync
    )
    {
        public static LockPrimitives Default { get; } =
            new(
                InventoryWriteLocks.AcquireIdempotencyLockAsync,
                AccountWriteLocks.AcquireOwnerAccountLockAsync,
                BrewPlanWriteLocks.AcquireOwnerPlanLockAsync,
                BrewSessionWriteLocks.AcquireOwnerSessionLockAsync
            );
    }

    internal sealed record NotificationScopeProjection(
        Guid Id,
        Guid UserId,
        Guid? BrewPlanId,
        Guid? BrewSessionId,
        string Kind
    );

    internal sealed record AcknowledgementStateSnapshot(
        string Status,
        DateTimeOffset? AcknowledgedAtUtc,
        long ConcurrencyVersion,
        Guid? BrewPlanId,
        Guid? BrewSessionId,
        Guid? StepId,
        string Kind
    );

    private const string operationKind = "ReminderAcknowledgement";
    private const string auditEntityKind = "Notification";
    private const string idempotencyUniqueConstraint = "uq_domain_operation_idempotency";

    private const string deliveryStatusPending = "Pending";
    private const string deliveryStatusRetry = "Retry";
    private const string deliveryStatusInFlight = "InFlight";
    private const string deliveryStatusSent = "Sent";
    private const string deliveryStatusCancelled = "Cancelled";

    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;
    private readonly LockPrimitives lockPrimitives;

    public ReminderAcknowledgementWriteRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider? timeProvider = null
    )
        : this(unitOfWork, dbContext, timeProvider, LockPrimitives.Default) { }

    internal ReminderAcknowledgementWriteRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider? timeProvider,
        LockPrimitives lockPrimitives
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.timeProvider = timeProvider ?? TimeProvider.System;
        if (
            lockPrimitives.AcquireIdempotencyLockAsync is null
            || lockPrimitives.AcquireAccountLockAsync is null
            || lockPrimitives.AcquirePlanLockAsync is null
            || lockPrimitives.AcquireSessionLockAsync is null
        )
        {
            throw new ArgumentNullException(nameof(lockPrimitives));
        }

        this.lockPrimitives = lockPrimitives;
    }

    public async Task<CommandResult<ReminderAcknowledgementResult>> AcknowledgeReminderAsync(
        Guid ownerId,
        PreparedAcknowledgeReminder command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(command);

        await using var transaction = await this.BeginCleanTransactionAsync(cancellationToken);

        await this.lockPrimitives.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            command.Command.IdempotencyKey,
            cancellationToken
        );

        var existingOp = await BuildExistingOperationQueryable(
                this.unitOfWork.GetTable<DomainOperationRow>(),
                ownerId,
                command.Command.IdempotencyKey
            )
            .SingleOrDefaultAsync(cancellationToken);

        if (existingOp is not null)
        {
            if (
                !string.Equals(
                    existingOp.Status,
                    InventoryOperationPersistence.OperationStatusCommitted,
                    StringComparison.Ordinal
                )
                || !string.Equals(existingOp.Kind, operationKind, StringComparison.Ordinal)
                || !string.Equals(
                    existingOp.RequestHash,
                    command.RequestHash,
                    StringComparison.Ordinal
                )
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<ReminderAcknowledgementResult>.Failure(
                    new CommandError(CommandFailureKind.Conflict, "IdempotencyKey")
                );
            }

            if (
                existingOp.CommittedAt is null
                || command.Command.ExpectedNotificationConcurrencyVersion == long.MaxValue
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<ReminderAcknowledgementResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            var (replayPayload, replayError) = await this.LoadAndVerifyReplayAsync(
                ownerId,
                existingOp,
                command,
                cancellationToken
            );
            await transaction.RollbackCleanAsync(cancellationToken);

            return replayError is not null
                ? CommandResult<ReminderAcknowledgementResult>.Failure(replayError)
                : CommandResult<ReminderAcknowledgementResult>.Success(replayPayload!);
        }

        var scope = await BuildScopeProjectionQueryable(
                this.unitOfWork.GetTable<NotificationRow>(),
                ownerId,
                command.Command.NotificationId
            )
            .SingleOrDefaultAsync(cancellationToken);

        if (scope is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<ReminderAcknowledgementResult>.Failure(
                new CommandError(CommandFailureKind.NotFound, "NotificationId")
            );
        }

        if (string.Equals(scope.Kind, ReminderReconciliation.KindCustom, StringComparison.Ordinal))
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<ReminderAcknowledgementResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "NotificationId")
            );
        }

        if (!IsManagedReminderKind(scope.Kind) || !scope.BrewPlanId.HasValue)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<ReminderAcknowledgementResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "NotificationId")
            );
        }

        await this.AcquireCanonicalScopeLocksAsync(ownerId, scope.BrewSessionId, cancellationToken);
        this.DetachUnchangedOwnerRows(ownerId);

        var notification = await BuildTrackedNotificationQueryable(
                this.unitOfWork.GetTable<NotificationRow>(),
                ownerId,
                command.Command.NotificationId
            )
            .SingleOrDefaultAsync(cancellationToken);

        if (notification is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<ReminderAcknowledgementResult>.Failure(
                new CommandError(CommandFailureKind.NotFound, "NotificationId")
            );
        }

        if (
            notification.BrewPlanId != scope.BrewPlanId
            || notification.BrewSessionId != scope.BrewSessionId
            || !string.Equals(notification.Kind, scope.Kind, StringComparison.Ordinal)
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<ReminderAcknowledgementResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "NotificationId")
            );
        }

        if (
            string.Equals(
                notification.Status,
                ReminderNotificationStatuses.Acknowledged,
                StringComparison.Ordinal
            )
            || string.Equals(
                notification.Status,
                ReminderNotificationStatuses.Pending,
                StringComparison.Ordinal
            )
            || string.Equals(
                notification.Status,
                ReminderNotificationStatuses.Cancelled,
                StringComparison.Ordinal
            )
            || string.Equals(
                notification.Status,
                ReminderNotificationStatuses.Superseded,
                StringComparison.Ordinal
            )
            || string.Equals(
                notification.Status,
                ReminderNotificationStatuses.Failed,
                StringComparison.Ordinal
            )
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<ReminderAcknowledgementResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "NotificationId")
            );
        }

        if (
            !string.Equals(
                notification.Status,
                ReminderNotificationStatuses.Sent,
                StringComparison.Ordinal
            )
            || notification.AcknowledgedAt.HasValue
            || !IsValidManagedShape(
                notification.Kind,
                notification.BrewPlanId,
                notification.BrewSessionId,
                notification.StepId
            )
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<ReminderAcknowledgementResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "NotificationId")
            );
        }

        if (notification.ConcurrencyVersion < 1L)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<ReminderAcknowledgementResult>.Failure(
                new CommandError(
                    CommandFailureKind.InvalidData,
                    "ExpectedNotificationConcurrencyVersion"
                )
            );
        }

        if (
            notification.ConcurrencyVersion == long.MaxValue
            || notification.ConcurrencyVersion
                != command.Command.ExpectedNotificationConcurrencyVersion
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<ReminderAcknowledgementResult>.Failure(
                new CommandError(
                    CommandFailureKind.Conflict,
                    "ExpectedNotificationConcurrencyVersion"
                )
            );
        }

        var hasSentEvidence = await BuildHasSuccessfulSentEvidenceQueryable(
                this.unitOfWork.GetTable<NotificationDeliveryRow>(),
                this.unitOfWork.GetTable<NotificationDeliveryItemRow>(),
                ownerId,
                notification.Id
            )
            .AnyAsync(cancellationToken);

        if (!hasSentEvidence)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<ReminderAcknowledgementResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "NotificationId")
            );
        }

        var affectedDeliveries = await BuildAffectedUnsentDeliveriesQueryable(
                this.unitOfWork.GetTable<NotificationDeliveryRow>(),
                this.unitOfWork.GetTable<NotificationDeliveryItemRow>(),
                ownerId,
                notification.Id
            )
            .ToListAsync(cancellationToken);

        foreach (var delivery in affectedDeliveries)
        {
            if (delivery.ConcurrencyVersion < 1L || delivery.ConcurrencyVersion == long.MaxValue)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<ReminderAcknowledgementResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "DeliveryConcurrencyVersion")
                );
            }
        }

        var now = SessionReminderValidation.NormalizeUtcToMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        var operationId = Guid.NewGuid();
        var nextVersion = checked(notification.ConcurrencyVersion + 1L);

        var before = new AcknowledgementStateSnapshot(
            notification.Status,
            notification.AcknowledgedAt,
            notification.ConcurrencyVersion,
            notification.BrewPlanId,
            notification.BrewSessionId,
            notification.StepId,
            notification.Kind
        );
        var after = before with
        {
            Status = ReminderNotificationStatuses.Acknowledged,
            AcknowledgedAtUtc = now,
            ConcurrencyVersion = nextVersion,
        };

        var invalidatedDeliveryIds = new List<Guid>(affectedDeliveries.Count);
        foreach (var delivery in affectedDeliveries)
        {
            delivery.Status = deliveryStatusCancelled;
            delivery.LeaseOwner = null;
            delivery.LeaseUntil = null;
            delivery.UpdatedAt = now;
            this.AdvanceDeliveryVersionOnce(delivery, checked(delivery.ConcurrencyVersion + 1L));
            invalidatedDeliveryIds.Add(delivery.Id);
        }

        notification.Status = ReminderNotificationStatuses.Acknowledged;
        notification.AcknowledgedAt = now;
        notification.UpdatedAt = now;
        this.AdvanceNotificationVersionOnce(notification, nextVersion);

        var operation = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            operationKind,
            command.Command.IdempotencyKey,
            command.RequestHash,
            now
        );
        operation.TargetPlanId = notification.BrewPlanId;
        operation.TargetSessionId = notification.BrewSessionId;

        var result = new ReminderAcknowledgementResult(
            notification.Id,
            ReminderNotificationStatuses.Acknowledged,
            now,
            nextVersion,
            WasReplayed: false,
            OperationId: operationId,
            CommittedAt: now
        );

        var audit = new DomainAuditRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            OperationId = operationId,
            EntityKind = auditEntityKind,
            EntityId = notification.Id,
            Action = operationKind,
            Details = CreateAcknowledgementAudit(
                result,
                command.Command.ExpectedNotificationConcurrencyVersion,
                before,
                after,
                invalidatedDeliveryIds
            ),
            CreatedAt = now,
        };

        this.unitOfWork.Add(operation);
        this.unitOfWork.Add(audit);

        var commitError = await this.CommitMutationAsync(transaction, audit, cancellationToken);
        if (commitError is not null)
        {
            return CommandResult<ReminderAcknowledgementResult>.Failure(commitError);
        }

        return CommandResult<ReminderAcknowledgementResult>.Success(result);
    }

    internal static IQueryable<DomainOperationRow> BuildExistingOperationQueryable(
        IQueryable<DomainOperationRow> operations,
        Guid ownerId,
        string idempotencyKey
    ) =>
        operations
            .AsNoTracking()
            .Where(o => o.UserId == ownerId && o.IdempotencyKey == idempotencyKey);

    internal static IQueryable<NotificationScopeProjection> BuildScopeProjectionQueryable(
        IQueryable<NotificationRow> notifications,
        Guid ownerId,
        Guid notificationId
    ) =>
        notifications
            .AsNoTracking()
            .Where(n => n.UserId == ownerId && n.Id == notificationId)
            .Select(n => new NotificationScopeProjection(
                n.Id,
                n.UserId,
                n.BrewPlanId,
                n.BrewSessionId,
                n.Kind
            ));

    internal static IQueryable<NotificationRow> BuildTrackedNotificationQueryable(
        IQueryable<NotificationRow> notifications,
        Guid ownerId,
        Guid notificationId
    ) => notifications.AsTracking().Where(n => n.UserId == ownerId && n.Id == notificationId);

    internal static IQueryable<NotificationDeliveryRow> BuildHasSuccessfulSentEvidenceQueryable(
        IQueryable<NotificationDeliveryRow> deliveries,
        IQueryable<NotificationDeliveryItemRow> deliveryItems,
        Guid ownerId,
        Guid notificationId
    ) =>
        deliveries.Where(d =>
            d.UserId == ownerId
            && d.Status == deliveryStatusSent
            && d.SentAt != null
            && deliveryItems.Any(i =>
                i.UserId == ownerId && i.DeliveryId == d.Id && i.NotificationId == notificationId
            )
        );

    internal static IQueryable<NotificationDeliveryRow> BuildAffectedUnsentDeliveriesQueryable(
        IQueryable<NotificationDeliveryRow> deliveries,
        IQueryable<NotificationDeliveryItemRow> deliveryItems,
        Guid ownerId,
        Guid notificationId
    ) =>
        deliveries
            .AsTracking()
            .Where(d =>
                d.UserId == ownerId
                && (
                    d.Status == deliveryStatusPending
                    || d.Status == deliveryStatusRetry
                    || d.Status == deliveryStatusInFlight
                )
                && deliveryItems.Any(i =>
                    i.UserId == ownerId
                    && i.DeliveryId == d.Id
                    && i.NotificationId == notificationId
                )
            );

    internal static IQueryable<DomainAuditRow> BuildOperationAuditsQueryable(
        IQueryable<DomainAuditRow> audits,
        Guid ownerId,
        Guid operationId
    ) => audits.AsNoTracking().Where(a => a.UserId == ownerId && a.OperationId == operationId);

    private async Task<IUnitOfWorkTransaction> BeginCleanTransactionAsync(
        CancellationToken cancellationToken
    )
    {
        if (this.dbContext.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException(
                "Cannot start a reminder acknowledgement transaction when a database transaction is already active."
            );
        }

        if (this.dbContext.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException(
                "Cannot start a reminder acknowledgement operation when the scoped DbContext has pending unsaved changes."
            );
        }

        BrewSessionTransactionGuard.EnsureAutoDetectChangesEnabled(
            this.dbContext,
            "a reminder acknowledgement operation"
        );

        return await this.unitOfWork.BeginTransactionAsync(cancellationToken);
    }

    private async Task AcquireCanonicalScopeLocksAsync(
        Guid ownerId,
        Guid? brewSessionId,
        CancellationToken cancellationToken
    )
    {
        await this.lockPrimitives.AcquireAccountLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );
        await this.lockPrimitives.AcquirePlanLockAsync(this.dbContext, ownerId, cancellationToken);
        if (brewSessionId.HasValue)
        {
            await this.lockPrimitives.AcquireSessionLockAsync(
                this.dbContext,
                ownerId,
                cancellationToken
            );
        }
    }

    private void AdvanceNotificationVersionOnce(NotificationRow notification, long nextVersion)
    {
        var entry = this.dbContext.Entry(notification);
        if (entry.State != EntityState.Detached)
        {
            entry.Property(x => x.UpdatedAt).IsModified = true;
        }
        else
        {
            notification.ConcurrencyVersion = nextVersion;
        }
    }

    private void AdvanceDeliveryVersionOnce(NotificationDeliveryRow delivery, long nextVersion)
    {
        var entry = this.dbContext.Entry(delivery);
        if (entry.State != EntityState.Detached)
        {
            entry.Property(x => x.UpdatedAt).IsModified = true;
        }
        else
        {
            delivery.ConcurrencyVersion = nextVersion;
        }
    }

    private async Task<CommandError?> CommitMutationAsync(
        IUnitOfWorkTransaction transaction,
        DomainAuditRow audit,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateConcurrencyException exception)
            when (!EfUnitOfWork.HasCleanupFailure(exception))
        {
            this.dbContext.ChangeTracker.Clear();
            audit.Details?.Dispose();
            return new CommandError(
                CommandFailureKind.Conflict,
                "ExpectedNotificationConcurrencyVersion"
            );
        }
        catch (DbUpdateException exception)
            when (!EfUnitOfWork.HasCleanupFailure(exception)
                && exception.GetBaseException()
                    is PostgresException
                    {
                        SqlState: PostgresErrorCodes.UniqueViolation,
                        ConstraintName: idempotencyUniqueConstraint
                    }
            )
        {
            this.dbContext.ChangeTracker.Clear();
            audit.Details?.Dispose();
            return new CommandError(CommandFailureKind.Conflict, "IdempotencyKey");
        }
        catch
        {
            this.dbContext.ChangeTracker.Clear();
            audit.Details?.Dispose();
            throw;
        }
    }

    private void DetachUnchangedOwnerRows(Guid ownerId)
    {
        var notifications = this
            .dbContext.ChangeTracker.Entries<NotificationRow>()
            .Where(e => e.State == EntityState.Unchanged && e.Entity.UserId == ownerId)
            .ToList();
        foreach (var entry in notifications)
        {
            entry.State = EntityState.Detached;
        }

        var deliveries = this
            .dbContext.ChangeTracker.Entries<NotificationDeliveryRow>()
            .Where(e => e.State == EntityState.Unchanged && e.Entity.UserId == ownerId)
            .ToList();
        foreach (var entry in deliveries)
        {
            entry.State = EntityState.Detached;
        }
    }

    private static bool IsValidManagedShape(
        string? kind,
        Guid? brewPlanId,
        Guid? brewSessionId,
        Guid? stepId
    )
    {
        if (brewPlanId is not { } plan || plan == Guid.Empty)
        {
            return false;
        }

        if (string.Equals(kind, ReminderSchedule.KindPlanOverdue, StringComparison.Ordinal))
        {
            return !brewSessionId.HasValue && !stepId.HasValue;
        }

        if (brewSessionId is not { } session || session == Guid.Empty)
        {
            return false;
        }

        if (string.Equals(kind, ReminderSchedule.KindWaterSalts, StringComparison.Ordinal))
        {
            return !stepId.HasValue;
        }

        return IsManagedReminderKind(kind) && stepId is { } step && step != Guid.Empty;
    }

    private static bool IsManagedReminderKind(string? kind) =>
        string.Equals(kind, ReminderSchedule.KindStepDue, StringComparison.Ordinal)
        || string.Equals(kind, ReminderSchedule.KindMashPh, StringComparison.Ordinal)
        || string.Equals(kind, ReminderSchedule.KindWaterSalts, StringComparison.Ordinal)
        || string.Equals(kind, ReminderSchedule.KindBoilGravity, StringComparison.Ordinal)
        || string.Equals(kind, ReminderSchedule.KindFinalWortGravity, StringComparison.Ordinal)
        || string.Equals(kind, ReminderSchedule.KindIodineTest, StringComparison.Ordinal)
        || string.Equals(kind, ReminderSchedule.KindPlanOverdue, StringComparison.Ordinal);

    private static void ValidateOwner(Guid ownerId)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }
    }
}
