using BrewBotApp.Application.Notifications;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class ReminderDispatchRepository : IReminderDispatchRepository
{
    internal sealed record DeliveryItemScopeProjection(
        Guid DeliveryId,
        Guid NotificationId,
        int Position,
        Guid? NotificationUserId,
        Guid? BrewPlanId,
        Guid? BrewSessionId,
        string? NotificationStatus
    );

    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;
    private readonly ReminderReconciliationRepository reconciliationRepository;

    public ReminderDispatchRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider? timeProvider = null
    )
        : this(
            unitOfWork,
            dbContext,
            timeProvider,
            ReminderReconciliationRepository.OwnerLockPrimitives.Default
        ) { }

    internal ReminderDispatchRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider? timeProvider,
        ReminderReconciliationRepository.OwnerLockPrimitives lockPrimitives
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.timeProvider = timeProvider ?? TimeProvider.System;
        this.reconciliationRepository = new ReminderReconciliationRepository(
            this.unitOfWork,
            this.dbContext,
            this.timeProvider,
            lockPrimitives
        );
    }

    public async Task<ReminderDispatchClaimResult> TryClaimAsync(
        ReminderReconciliationScope scope,
        Guid workerId,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(scope);
        ValidateInputs(scope, workerId, leaseDuration);

        if (this.dbContext.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException(
                "Cannot start a reminder dispatch claim transaction when a database transaction is already active."
            );
        }

        if (this.dbContext.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException(
                "Cannot start a reminder dispatch claim operation when the scoped DbContext has pending unsaved changes."
            );
        }

        BrewSessionTransactionGuard.EnsureAutoDetectChangesEnabled(
            this.dbContext,
            "a reminder dispatch claim operation"
        );

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        ReminderDispatchClaimResult result;
        var shouldCommit = false;

        try
        {
            await this.reconciliationRepository.AcquireOwnerLocksAsync(
                scope.UserId,
                cancellationToken
            );

            var normalizedNow = InventoryAuditJson.TruncateToUtcMicroseconds(
                this.timeProvider.GetUtcNow()
            );

            if (leaseDuration > DateTimeOffset.MaxValue - normalizedNow)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(leaseDuration),
                    "Lease duration overflows the maximum representable UTC timestamp."
                );
            }

            var leaseUntil = InventoryAuditJson.TruncateToUtcMicroseconds(
                normalizedNow + leaseDuration
            );

            var reconcileResult =
                await this.reconciliationRepository.ReconcileInActiveTransactionAsync(
                    scope,
                    normalizedNow,
                    cancellationToken
                );

            if (!reconcileResult.IsSuccess)
            {
                result = MapReconciliationFailure(reconcileResult.Error!);
                this.dbContext.ChangeTracker.Clear();
                await transaction.RollbackCleanAsync(cancellationToken);
                return result;
            }

            var outcome = reconcileResult.Value!;
            var hasReconciliationMutations =
                outcome.ClosedCount > 0
                || outcome.RepeatUpdatedCount > 0
                || outcome.InsertedCount > 0
                || outcome.InvalidatedDeliveryCount > 0;

            var dueItems = outcome.EffectiveDueItems.Where(i => i.IsDue).ToList();
            if (dueItems.Count == 0)
            {
                result = ReminderDispatchClaimResult.None();
                shouldCommit = hasReconciliationMutations;
            }
            else
            {
                var groups = ReminderRecovery.GroupDue(
                    normalizedNow,
                    [
                        .. dueItems.Select(d => new ReminderRecovery.DueNotificationInput(
                            scope.UserId,
                            scope.BrewPlanId,
                            scope.BrewSessionId,
                            d.NotificationId,
                            d.DueAtUtc
                        )),
                    ]
                );

                if (groups.Count == 0)
                {
                    result = ReminderDispatchClaimResult.None();
                    shouldCommit = hasReconciliationMutations;
                }
                else
                {
                    var group = groups[0];
                    var recipientResolution = await ReminderDispatchRecipientStore.ResolveAsync(
                        this.unitOfWork,
                        scope.UserId,
                        cancellationToken
                    );

                    if (!recipientResolution.IsAvailable)
                    {
                        result = ReminderDispatchClaimResult.UnavailableRecipient(
                            recipientResolution.UnavailableField!
                        );
                        shouldCommit = hasReconciliationMutations;
                    }
                    else
                    {
                        var recipient = recipientResolution.Recipient!;
                        var dueById = dueItems.ToDictionary(d => d.NotificationId);
                        var dueIds = new HashSet<Guid>(dueById.Keys);

                        var claimAttempt = await this.TryClaimOrReclaimInTransactionAsync(
                            scope,
                            group,
                            dueById,
                            dueIds,
                            recipient,
                            workerId,
                            normalizedNow,
                            leaseUntil,
                            cancellationToken
                        );

                        result = claimAttempt.Result;
                        if (result.Status == ReminderDispatchClaimStatus.InvalidData)
                        {
                            this.dbContext.ChangeTracker.Clear();
                            await transaction.RollbackCleanAsync(cancellationToken);
                            return result;
                        }

                        shouldCommit = claimAttempt.Mutated || hasReconciliationMutations;
                    }
                }
            }
        }
        catch
        {
            this.dbContext.ChangeTracker.Clear();
            throw;
        }

        if (!shouldCommit)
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
            return ReminderDispatchClaimResult.Conflict("ConcurrencyVersion");
        }
        catch (DbUpdateException ex)
            when (!EfUnitOfWork.HasCleanupFailure(ex)
                && ex.GetBaseException()
                    is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }
            )
        {
            this.dbContext.ChangeTracker.Clear();
            return ReminderDispatchClaimResult.Conflict("DeliveryKey");
        }
        catch
        {
            this.dbContext.ChangeTracker.Clear();
            throw;
        }
    }

    internal static IQueryable<NotificationDeliveryRow> BuildCandidateUnsentDeliveriesQueryable(
        IQueryable<NotificationDeliveryRow> deliveries,
        IQueryable<NotificationDeliveryItemRow> deliveryItems,
        Guid ownerId,
        IReadOnlyCollection<Guid> dueNotificationIds
    ) =>
        deliveries
            .AsTracking()
            .Where(d =>
                d.UserId == ownerId
                && (
                    d.Status == ReminderDispatchDeliveryStatuses.Pending
                    || d.Status == ReminderDispatchDeliveryStatuses.Retry
                    || d.Status == ReminderDispatchDeliveryStatuses.InFlight
                )
                && deliveryItems.Any(i =>
                    i.UserId == ownerId
                    && i.DeliveryId == d.Id
                    && dueNotificationIds.Contains(i.NotificationId)
                )
            )
            .OrderBy(d => d.CreatedAt)
            .ThenBy(d => d.Id);

    internal static IQueryable<DeliveryItemScopeProjection> BuildDeliveryItemsWithScopeQueryable(
        IQueryable<NotificationDeliveryItemRow> deliveryItems,
        IQueryable<NotificationRow> notifications,
        Guid ownerId,
        IReadOnlyCollection<Guid> deliveryIds
    ) =>
        from item in deliveryItems.AsNoTracking()
        join notification in notifications.AsNoTracking()
            on new { item.UserId, Id = item.NotificationId } equals new
            {
                notification.UserId,
                notification.Id,
            }
            into notifGroup
        from notification in notifGroup.DefaultIfEmpty()
        where item.UserId == ownerId && deliveryIds.Contains(item.DeliveryId)
        orderby item.DeliveryId, item.Position, item.Id
        select new DeliveryItemScopeProjection(
            item.DeliveryId,
            item.NotificationId,
            item.Position,
            notification != null ? notification.UserId : null,
            notification != null ? notification.BrewPlanId : null,
            notification != null ? notification.BrewSessionId : null,
            notification != null ? notification.Status : null
        );

    private async Task<(
        ReminderDispatchClaimResult Result,
        bool Mutated
    )> TryClaimOrReclaimInTransactionAsync(
        ReminderReconciliationScope scope,
        ReminderRecovery.RecoveryGroup group,
        IReadOnlyDictionary<Guid, ResolvedReminderDue> dueById,
        HashSet<Guid> dueIds,
        ReminderDispatchRecipientStore.ResolvedTelegramRecipient recipient,
        Guid workerId,
        DateTimeOffset normalizedNow,
        DateTimeOffset leaseUntil,
        CancellationToken cancellationToken
    )
    {
        this.DetachUnchangedOwnerDeliveries(scope.UserId);

        var locallyCancelledDeliveryIds = this
            .dbContext.ChangeTracker.Entries<NotificationDeliveryRow>()
            .Where(e =>
                e.Entity.UserId == scope.UserId
                && string.Equals(
                    e.Entity.Status,
                    ReminderDispatchDeliveryStatuses.Cancelled,
                    StringComparison.Ordinal
                )
            )
            .Select(e => e.Entity.Id)
            .ToHashSet();

        var candidateDeliveries = await BuildCandidateUnsentDeliveriesQueryable(
                this.unitOfWork.GetTable<NotificationDeliveryRow>(),
                this.unitOfWork.GetTable<NotificationDeliveryItemRow>(),
                scope.UserId,
                dueIds
            )
            .ToListAsync(cancellationToken);

        candidateDeliveries =
        [
            .. candidateDeliveries.Where(d =>
                !locallyCancelledDeliveryIds.Contains(d.Id)
                && !string.Equals(
                    d.Status,
                    ReminderDispatchDeliveryStatuses.Cancelled,
                    StringComparison.Ordinal
                )
            ),
        ];

        if (candidateDeliveries.Count > 0)
        {
            var deliveryIds = candidateDeliveries.Select(d => d.Id).ToList();
            var itemProjections = await BuildDeliveryItemsWithScopeQueryable(
                    this.unitOfWork.GetTable<NotificationDeliveryItemRow>(),
                    this.unitOfWork.GetTable<NotificationRow>(),
                    scope.UserId,
                    deliveryIds
                )
                .ToListAsync(cancellationToken);

            var itemsByDelivery = itemProjections
                .GroupBy(p => p.DeliveryId)
                .ToDictionary(g => g.Key, g => g.OrderBy(x => x.Position).ToList());

            var seenAcrossCandidates = new HashSet<Guid>();

            foreach (var delivery in candidateDeliveries)
            {
                if (delivery.Attempts < 0 || delivery.Attempts == int.MaxValue)
                {
                    return (ReminderDispatchClaimResult.InvalidData("Attempts"), false);
                }

                if (
                    delivery.ConcurrencyVersion < 1L
                    || delivery.ConcurrencyVersion == long.MaxValue
                )
                {
                    return (ReminderDispatchClaimResult.InvalidData("ConcurrencyVersion"), false);
                }

                if (delivery.IdentityId != recipient.IdentityId)
                {
                    return (ReminderDispatchClaimResult.InvalidData("IdentityId"), false);
                }

                if (!itemsByDelivery.TryGetValue(delivery.Id, out var items) || items.Count == 0)
                {
                    return (ReminderDispatchClaimResult.InvalidData("DeliveryItems"), false);
                }

                var deliveryNotificationIds = new HashSet<Guid>();
                for (var index = 0; index < items.Count; index++)
                {
                    var item = items[index];
                    if (
                        item.Position != index
                        || item.NotificationUserId != scope.UserId
                        || item.BrewPlanId != scope.BrewPlanId
                        || item.BrewSessionId != scope.BrewSessionId
                        || !IsDeliverableNotificationStatus(item.NotificationStatus)
                        || !dueIds.Contains(item.NotificationId)
                        || !deliveryNotificationIds.Add(item.NotificationId)
                        || !seenAcrossCandidates.Add(item.NotificationId)
                    )
                    {
                        return (ReminderDispatchClaimResult.InvalidData("DeliveryItems"), false);
                    }
                }
            }

            foreach (var delivery in candidateDeliveries)
            {
                if (IsBlockedDelivery(delivery, normalizedNow))
                {
                    return (ReminderDispatchClaimResult.None(), false);
                }
            }

            var target = candidateDeliveries[0];
            var nextVersion = target.ConcurrencyVersion + 1L;
            var nextAttempts = target.Attempts + 1;

            target.Status = ReminderDispatchDeliveryStatuses.InFlight;
            target.LeaseOwner = workerId;
            target.LeaseUntil = leaseUntil;
            target.Attempts = nextAttempts;
            target.UpdatedAt = normalizedNow;

            var orderedNotificationIds = itemsByDelivery[target.Id]
                .Select(i => i.NotificationId)
                .ToList();

            return (
                ReminderDispatchClaimResult.Claimed(
                    new ClaimedReminderDelivery(
                        scope,
                        target.Id,
                        recipient.IdentityId,
                        recipient.TelegramChatId,
                        target.DeliveryKey,
                        target.Kind,
                        target.Body,
                        workerId,
                        leaseUntil,
                        nextVersion,
                        nextAttempts,
                        normalizedNow,
                        orderedNotificationIds
                    )
                ),
                true
            );
        }

        var built = ReminderDispatchMessageBuilder.Build(scope, group, dueById);
        var deliveryId = Guid.NewGuid();
        var deliveryKey = $"reminder:{deliveryId:N}";
        var deliveryRow = new NotificationDeliveryRow
        {
            Id = deliveryId,
            UserId = scope.UserId,
            IdentityId = recipient.IdentityId,
            DeliveryKey = deliveryKey,
            Kind = built.DeliveryKind,
            Body = built.Body,
            Status = ReminderDispatchDeliveryStatuses.InFlight,
            NotBefore = normalizedNow,
            SentAt = null,
            TelegramMessageId = null,
            LeaseUntil = leaseUntil,
            LeaseOwner = workerId,
            Attempts = 1,
            ErrorCode = null,
            CreatedAt = normalizedNow,
            UpdatedAt = normalizedNow,
            ConcurrencyVersion = 1L,
        };
        this.unitOfWork.Add(deliveryRow);

        var claimedNotificationIds = new List<Guid>(group.Items.Count);
        for (var i = 0; i < group.Items.Count; i++)
        {
            var notificationId = group.Items[i].NotificationId;
            claimedNotificationIds.Add(notificationId);
            this.unitOfWork.Add(
                new NotificationDeliveryItemRow
                {
                    Id = Guid.NewGuid(),
                    UserId = scope.UserId,
                    DeliveryId = deliveryId,
                    NotificationId = notificationId,
                    Position = i,
                    CreatedAt = normalizedNow,
                }
            );
        }

        return (
            ReminderDispatchClaimResult.Claimed(
                new ClaimedReminderDelivery(
                    scope,
                    deliveryId,
                    recipient.IdentityId,
                    recipient.TelegramChatId,
                    deliveryKey,
                    built.DeliveryKind,
                    built.Body,
                    workerId,
                    leaseUntil,
                    1L,
                    1,
                    normalizedNow,
                    claimedNotificationIds
                )
            ),
            true
        );
    }

    private void DetachUnchangedOwnerDeliveries(Guid ownerId)
    {
        var entries = this
            .dbContext.ChangeTracker.Entries<NotificationDeliveryRow>()
            .Where(e => e.State == EntityState.Unchanged && e.Entity.UserId == ownerId)
            .ToList();
        foreach (var entry in entries)
        {
            entry.State = EntityState.Detached;
        }
    }

    private static bool IsBlockedDelivery(
        NotificationDeliveryRow delivery,
        DateTimeOffset normalizedNow
    )
    {
        if (
            string.Equals(
                delivery.Status,
                ReminderDispatchDeliveryStatuses.InFlight,
                StringComparison.Ordinal
            )
        )
        {
            return delivery.LeaseUntil.HasValue && delivery.LeaseUntil.Value > normalizedNow;
        }

        if (
            string.Equals(
                delivery.Status,
                ReminderDispatchDeliveryStatuses.Retry,
                StringComparison.Ordinal
            )
            || string.Equals(
                delivery.Status,
                ReminderDispatchDeliveryStatuses.Pending,
                StringComparison.Ordinal
            )
        )
        {
            return delivery.NotBefore > normalizedNow;
        }

        return false;
    }

    private static bool IsDeliverableNotificationStatus(string? status) =>
        string.Equals(status, ReminderNotificationStatuses.Pending, StringComparison.Ordinal)
        || string.Equals(status, ReminderNotificationStatuses.Sent, StringComparison.Ordinal);

    private static ReminderDispatchClaimResult MapReconciliationFailure(
        ReminderReconciliationError error
    ) =>
        error.Kind switch
        {
            ReminderReconciliationFailureKind.NotFound => ReminderDispatchClaimResult.NotFound(
                error.Field
            ),
            ReminderReconciliationFailureKind.Conflict => ReminderDispatchClaimResult.Conflict(
                error.Field
            ),
            ReminderReconciliationFailureKind.InvalidData =>
                ReminderDispatchClaimResult.InvalidData(error.Field),
            _ => ReminderDispatchClaimResult.InvalidData(error.Field),
        };

    private static void ValidateInputs(
        ReminderReconciliationScope scope,
        Guid workerId,
        TimeSpan leaseDuration
    )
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

        if (workerId == Guid.Empty)
        {
            throw new ArgumentException("WorkerId must not be empty.", nameof(workerId));
        }

        if (leaseDuration.Ticks < TimeSpan.TicksPerMicrosecond)
        {
            throw new ArgumentOutOfRangeException(
                nameof(leaseDuration),
                "Lease duration must be at least one microsecond."
            );
        }
    }
}
