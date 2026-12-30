using BrewBotApp.Application.Notifications;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class ReminderReconciliationRepository : IReminderReconciliationRepository
{
    internal readonly record struct OwnerLockPrimitives(
        Func<BrewBotDbContext, Guid, CancellationToken, Task> AcquireAccountLockAsync,
        Func<BrewBotDbContext, Guid, CancellationToken, Task> AcquirePlanLockAsync,
        Func<BrewBotDbContext, Guid, CancellationToken, Task> AcquireSessionLockAsync
    )
    {
        public static OwnerLockPrimitives Default { get; } =
            new(
                AccountWriteLocks.AcquireOwnerAccountLockAsync,
                BrewPlanWriteLocks.AcquireOwnerPlanLockAsync,
                BrewSessionWriteLocks.AcquireOwnerSessionLockAsync
            );
    }

    private const string deliveryStatusPending = "Pending";
    private const string deliveryStatusRetry = "Retry";
    private const string deliveryStatusInFlight = "InFlight";
    private const string deliveryStatusCancelled = "Cancelled";

    private const string missingSettingsMessage = "Scoped reminder settings were not found.";
    private const string missingPlanMessage = "Scoped brew plan was not found.";
    private const string missingSessionMessage = "Scoped brew session was not found.";

    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;
    private readonly OwnerLockPrimitives lockPrimitives;

    public ReminderReconciliationRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider? timeProvider = null
    )
        : this(unitOfWork, dbContext, timeProvider, OwnerLockPrimitives.Default) { }

    internal ReminderReconciliationRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider? timeProvider,
        OwnerLockPrimitives lockPrimitives
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.timeProvider = timeProvider ?? TimeProvider.System;
        if (
            lockPrimitives.AcquireAccountLockAsync is null
            || lockPrimitives.AcquirePlanLockAsync is null
            || lockPrimitives.AcquireSessionLockAsync is null
        )
        {
            throw new ArgumentNullException(nameof(lockPrimitives));
        }

        this.lockPrimitives = lockPrimitives;
    }

    public async Task<ReminderReconciliationApplyResult> ReconcileScopeAsync(
        ReminderReconciliationScope scope,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(scope);
        ValidateScope(scope);

        if (this.dbContext.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException(
                "Cannot start a reminder reconciliation transaction when a database transaction is already active."
            );
        }

        if (this.dbContext.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException(
                "Cannot start a reminder reconciliation operation when the scoped DbContext has pending unsaved changes."
            );
        }

        BrewSessionTransactionGuard.EnsureAutoDetectChangesEnabled(
            this.dbContext,
            "a reminder reconciliation operation"
        );

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        ReminderReconciliationApplyResult result;
        try
        {
            await this.AcquireOwnerLocksAsync(scope.UserId, cancellationToken);

            var normalizedNow = InventoryAuditJson.TruncateToUtcMicroseconds(
                this.timeProvider.GetUtcNow()
            );

            result = await this.ReconcileInActiveTransactionAsync(
                scope,
                normalizedNow,
                cancellationToken
            );
        }
        catch
        {
            this.dbContext.ChangeTracker.Clear();
            throw;
        }

        if (!result.IsSuccess || !HasMutations(result.Value!))
        {
            this.dbContext.ChangeTracker.Clear();
            await transaction.RollbackCleanAsync(cancellationToken);
            return result;
        }

        try
        {
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch (DbUpdateConcurrencyException ex) when (!EfUnitOfWork.HasCleanupFailure(ex))
        {
            this.dbContext.ChangeTracker.Clear();
            return ReminderReconciliationApplyResult.Failure(
                new ReminderReconciliationError(
                    ReminderReconciliationFailureKind.Conflict,
                    "ConcurrencyVersion"
                )
            );
        }
        catch (DbUpdateException ex)
            when (!EfUnitOfWork.HasCleanupFailure(ex)
                && ex.GetBaseException()
                    is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }
            )
        {
            this.dbContext.ChangeTracker.Clear();
            return ReminderReconciliationApplyResult.Failure(
                new ReminderReconciliationError(
                    ReminderReconciliationFailureKind.Conflict,
                    "DeduplicationKey"
                )
            );
        }
        catch
        {
            this.dbContext.ChangeTracker.Clear();
            throw;
        }
    }

    internal async Task<ReminderReconciliationApplyResult> ReconcileInActiveTransactionAsync(
        ReminderReconciliationScope scope,
        DateTimeOffset normalizedNow,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(scope);
        ValidateScope(scope);

        if (this.dbContext.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException(
                "Cannot run reminder reconciliation when the scoped DbContext has pending unsaved changes."
            );
        }

        BrewSessionTransactionGuard.EnsureAutoDetectChangesEnabled(
            this.dbContext,
            "a reminder reconciliation operation"
        );

        var now = InventoryAuditJson.TruncateToUtcMicroseconds(normalizedNow);

        ReminderReconciliationInput input;
        try
        {
            input = await ReminderStore.LoadReconciliationInputAsync(
                this.unitOfWork,
                scope,
                now,
                cancellationToken
            );
        }
        catch (InvalidOperationException ex) when (TryGetMissingScopeField(ex, out var field))
        {
            this.dbContext.ChangeTracker.Clear();
            return ReminderReconciliationApplyResult.Failure(
                new ReminderReconciliationError(ReminderReconciliationFailureKind.NotFound, field)
            );
        }

        ReminderReconciliationDecision decision;
        try
        {
            decision = ReminderReconciliation.Reconcile(input);
        }
        catch (Exception ex) when (ex is ArgumentException or OverflowException)
        {
            this.dbContext.ChangeTracker.Clear();
            return ReminderReconciliationApplyResult.Failure(
                new ReminderReconciliationError(
                    ReminderReconciliationFailureKind.InvalidData,
                    "Notifications"
                )
            );
        }

        var hasChanges =
            decision.Closures.Count > 0
            || decision.RepeatUpdates.Count > 0
            || decision.Inserts.Count > 0;

        if (!hasChanges)
        {
            var noOpDue = ResolveDueItems(decision.EffectiveDueItems, insertedIdsByKey: null);
            return ReminderReconciliationApplyResult.Success(
                new ReminderReconciliationApplyOutcome(
                    scope,
                    now,
                    ClosedCount: 0,
                    RepeatUpdatedCount: 0,
                    InsertedCount: 0,
                    InvalidatedDeliveryCount: 0,
                    EffectiveDueItems: noOpDue
                )
            );
        }

        this.DetachUnchangedOwnerRows(scope.UserId);

        var targetIds = new HashSet<Guid>();
        foreach (var closure in decision.Closures)
        {
            targetIds.Add(closure.NotificationId);
        }

        foreach (var repeatUpdate in decision.RepeatUpdates)
        {
            targetIds.Add(repeatUpdate.NotificationId);
        }

        var trackedNotifications = new Dictionary<Guid, NotificationRow>(targetIds.Count);
        if (targetIds.Count > 0)
        {
            var rows = await BuildTrackedNotificationsQueryable(
                    this.unitOfWork.GetTable<NotificationRow>(),
                    scope.UserId,
                    targetIds
                )
                .ToListAsync(cancellationToken);

            foreach (var row in rows)
            {
                trackedNotifications[row.Id] = row;
            }
        }

        foreach (var closure in decision.Closures)
        {
            ReminderReconciliationError? error = null;
            if (
                !trackedNotifications.TryGetValue(closure.NotificationId, out var row)
                || !MatchesExpectedActiveRow(
                    row,
                    scope,
                    closure.NotificationId,
                    closure.DeduplicationKey,
                    closure.ScheduleGeneration,
                    closure.ExpectedConcurrencyVersion,
                    out error
                )
            )
            {
                this.dbContext.ChangeTracker.Clear();
                return ReminderReconciliationApplyResult.Failure(
                    error
                        ?? new ReminderReconciliationError(
                            ReminderReconciliationFailureKind.Conflict,
                            "NotificationId"
                        )
                );
            }
        }

        foreach (var repeatUpdate in decision.RepeatUpdates)
        {
            ReminderReconciliationError? error = null;
            if (
                !trackedNotifications.TryGetValue(repeatUpdate.NotificationId, out var row)
                || !MatchesExpectedActiveRow(
                    row,
                    scope,
                    repeatUpdate.NotificationId,
                    repeatUpdate.DeduplicationKey,
                    repeatUpdate.ScheduleGeneration,
                    repeatUpdate.ExpectedConcurrencyVersion,
                    out error
                )
            )
            {
                this.dbContext.ChangeTracker.Clear();
                return ReminderReconciliationApplyResult.Failure(
                    error
                        ?? new ReminderReconciliationError(
                            ReminderReconciliationFailureKind.Conflict,
                            "NotificationId"
                        )
                );
            }
        }

        List<NotificationDeliveryRow> affectedDeliveries = [];
        if (targetIds.Count > 0)
        {
            affectedDeliveries = await BuildAffectedUnsentDeliveriesQueryable(
                    this.unitOfWork.GetTable<NotificationDeliveryRow>(),
                    this.unitOfWork.GetTable<NotificationDeliveryItemRow>(),
                    scope.UserId,
                    targetIds
                )
                .ToListAsync(cancellationToken);

            foreach (var delivery in affectedDeliveries)
            {
                if (
                    delivery.ConcurrencyVersion < 1L
                    || delivery.ConcurrencyVersion == long.MaxValue
                )
                {
                    this.dbContext.ChangeTracker.Clear();
                    return ReminderReconciliationApplyResult.Failure(
                        new ReminderReconciliationError(
                            ReminderReconciliationFailureKind.InvalidData,
                            "DeliveryConcurrencyVersion"
                        )
                    );
                }
            }
        }

        foreach (var closure in decision.Closures)
        {
            var row = trackedNotifications[closure.NotificationId];
            row.Status = closure.TargetStatus;
            row.UpdatedAt = now;
        }

        foreach (var repeatUpdate in decision.RepeatUpdates)
        {
            var row = trackedNotifications[repeatUpdate.NotificationId];
            row.RepeatSeconds = repeatUpdate.RepeatSeconds;
            row.UpdatedAt = now;
        }

        var insertedIdsByKey = new Dictionary<(string Key, int Generation), Guid>(
            decision.Inserts.Count
        );
        foreach (var insert in decision.Inserts)
        {
            var newId = Guid.NewGuid();
            var row = new NotificationRow
            {
                Id = newId,
                UserId = insert.UserId,
                BrewPlanId = insert.BrewPlanId,
                BrewSessionId = insert.BrewSessionId,
                StepId = insert.StepId,
                Kind = insert.Kind,
                DeduplicationKey = insert.DeduplicationKey,
                PlannedAt = InventoryAuditJson.TruncateToUtcMicroseconds(insert.PlannedAtUtc),
                BasisActualStartAt = insert.BasisActualStartAtUtc.HasValue
                    ? InventoryAuditJson.TruncateToUtcMicroseconds(
                        insert.BasisActualStartAtUtc.Value
                    )
                    : null,
                DelaySeconds = insert.DelaySeconds,
                ScheduleGeneration = insert.ScheduleGeneration,
                RepeatSeconds = insert.RepeatSeconds,
                Status = ReminderNotificationStatuses.Pending,
                AcknowledgedAt = null,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            };
            this.unitOfWork.Add(row);
            insertedIdsByKey[(insert.DeduplicationKey, insert.ScheduleGeneration)] = newId;
        }

        var invalidatedDeliveryCount = 0;
        foreach (var delivery in affectedDeliveries)
        {
            delivery.Status = deliveryStatusCancelled;
            delivery.LeaseOwner = null;
            delivery.LeaseUntil = null;
            delivery.UpdatedAt = now;
            invalidatedDeliveryCount++;
        }

        var resolvedDue = ResolveDueItems(decision.EffectiveDueItems, insertedIdsByKey);
        return ReminderReconciliationApplyResult.Success(
            new ReminderReconciliationApplyOutcome(
                scope,
                now,
                ClosedCount: decision.Closures.Count,
                RepeatUpdatedCount: decision.RepeatUpdates.Count,
                InsertedCount: decision.Inserts.Count,
                InvalidatedDeliveryCount: invalidatedDeliveryCount,
                EffectiveDueItems: resolvedDue
            )
        );
    }

    internal async Task AcquireOwnerLocksAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        await this.lockPrimitives.AcquireAccountLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );
        await this.lockPrimitives.AcquirePlanLockAsync(this.dbContext, ownerId, cancellationToken);
        await this.lockPrimitives.AcquireSessionLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );
    }

    internal static IQueryable<NotificationRow> BuildTrackedNotificationsQueryable(
        IQueryable<NotificationRow> notifications,
        Guid ownerId,
        IReadOnlyCollection<Guid> notificationIds
    ) =>
        notifications
            .AsTracking()
            .Where(n => n.UserId == ownerId && notificationIds.Contains(n.Id));

    internal static IQueryable<NotificationDeliveryRow> BuildAffectedUnsentDeliveriesQueryable(
        IQueryable<NotificationDeliveryRow> deliveries,
        IQueryable<NotificationDeliveryItemRow> deliveryItems,
        Guid ownerId,
        IReadOnlyCollection<Guid> affectedNotificationIds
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
                    && affectedNotificationIds.Contains(i.NotificationId)
                )
            );

    private static bool HasMutations(ReminderReconciliationApplyOutcome outcome) =>
        outcome.ClosedCount > 0
        || outcome.RepeatUpdatedCount > 0
        || outcome.InsertedCount > 0
        || outcome.InvalidatedDeliveryCount > 0;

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

    private static bool MatchesExpectedActiveRow(
        NotificationRow row,
        ReminderReconciliationScope scope,
        Guid expectedId,
        string expectedDeduplicationKey,
        int expectedGeneration,
        long expectedConcurrencyVersion,
        out ReminderReconciliationError? error
    )
    {
        if (row.ConcurrencyVersion < 1L || row.ConcurrencyVersion == long.MaxValue)
        {
            error = new ReminderReconciliationError(
                ReminderReconciliationFailureKind.InvalidData,
                "ConcurrencyVersion"
            );
            return false;
        }

        if (
            row.Id != expectedId
            || row.UserId != scope.UserId
            || row.BrewPlanId != scope.BrewPlanId
            || row.BrewSessionId != scope.BrewSessionId
            || string.Equals(row.Kind, ReminderReconciliation.KindCustom, StringComparison.Ordinal)
            || row.ScheduleGeneration != expectedGeneration
            || row.ConcurrencyVersion != expectedConcurrencyVersion
            || !string.Equals(
                row.DeduplicationKey,
                expectedDeduplicationKey,
                StringComparison.Ordinal
            )
            || !IsActiveStatus(row.Status)
        )
        {
            error = new ReminderReconciliationError(
                ReminderReconciliationFailureKind.Conflict,
                "ConcurrencyVersion"
            );
            return false;
        }

        error = null;
        return true;
    }

    private static bool IsActiveStatus(string status) =>
        string.Equals(status, ReminderNotificationStatuses.Pending, StringComparison.Ordinal)
        || string.Equals(status, ReminderNotificationStatuses.Sent, StringComparison.Ordinal);

    private static IReadOnlyList<ResolvedReminderDue> ResolveDueItems(
        IReadOnlyList<EffectiveReminderDue> items,
        Dictionary<(string Key, int Generation), Guid>? insertedIdsByKey
    )
    {
        if (items.Count == 0)
        {
            return [];
        }

        var resolved = new List<ResolvedReminderDue>(items.Count);
        foreach (var item in items)
        {
            Guid id;
            if (item.NotificationId.HasValue)
            {
                id = item.NotificationId.Value;
            }
            else if (
                insertedIdsByKey is not null
                && insertedIdsByKey.TryGetValue(
                    (item.DeduplicationKey, item.ScheduleGeneration),
                    out var insertedId
                )
            )
            {
                id = insertedId;
            }
            else
            {
                throw new InvalidOperationException(
                    $"Could not resolve NotificationId for '{item.DeduplicationKey}' generation {item.ScheduleGeneration}."
                );
            }

            resolved.Add(
                new ResolvedReminderDue(
                    id,
                    item.DeduplicationKey,
                    item.ScheduleGeneration,
                    item.Kind,
                    item.Status,
                    item.DueAtUtc,
                    item.IsDue
                )
            );
        }

        return resolved;
    }

    private static bool TryGetMissingScopeField(InvalidOperationException ex, out string field)
    {
        if (string.Equals(ex.Message, missingSettingsMessage, StringComparison.Ordinal))
        {
            field = "UserSettings";
            return true;
        }

        if (string.Equals(ex.Message, missingPlanMessage, StringComparison.Ordinal))
        {
            field = "BrewPlanId";
            return true;
        }

        if (string.Equals(ex.Message, missingSessionMessage, StringComparison.Ordinal))
        {
            field = "BrewSessionId";
            return true;
        }

        field = string.Empty;
        return false;
    }

    private static void ValidateScope(ReminderReconciliationScope scope)
    {
        if (scope.UserId == Guid.Empty)
        {
            throw new ArgumentException("Scope UserId must not be empty.", nameof(scope));
        }

        if (scope.BrewPlanId == Guid.Empty)
        {
            throw new ArgumentException("Scope BrewPlanId must not be empty.", nameof(scope));
        }

        if (scope.BrewSessionId == Guid.Empty)
        {
            throw new ArgumentException("Scope BrewSessionId must not be empty.", nameof(scope));
        }
    }
}
