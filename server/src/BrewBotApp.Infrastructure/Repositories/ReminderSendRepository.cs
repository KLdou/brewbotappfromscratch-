using BrewBotApp.Application.Notifications;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class ReminderSendRepository : IReminderSendRepository
{
    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;
    private readonly ReminderReconciliationRepository reconciliationRepository;

    public ReminderSendRepository(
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

    internal ReminderSendRepository(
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

    internal static IQueryable<NotificationDeliveryRow> BuildDeliveryByIdQueryable(
        IQueryable<NotificationDeliveryRow> deliveries,
        Guid ownerId,
        Guid deliveryId
    ) => deliveries.AsTracking().Where(d => d.UserId == ownerId && d.Id == deliveryId);

    internal static IQueryable<NotificationRow> BuildNotificationsByIdsQueryable(
        IQueryable<NotificationRow> notifications,
        Guid ownerId,
        IReadOnlyCollection<Guid> notificationIds
    ) =>
        notifications
            .AsTracking()
            .Where(n => n.UserId == ownerId && notificationIds.Contains(n.Id));

    public async Task<ReminderSendPrepareResult> PrepareAsync(
        ClaimedReminderDelivery claim,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(claim);
        ValidateClaimInputs(claim);

        this.EnsureCleanTransactionBoundary("a reminder send prepare operation");

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        ReminderSendPrepareResult result;
        NotificationDeliveryRow? committedDelivery = null;
        var reportCommittedSuppressed = false;
        var suppressedField = string.Empty;
        var shouldCommit = false;

        try
        {
            await this.reconciliationRepository.AcquireOwnerLocksAsync(
                claim.Scope.UserId,
                cancellationToken
            );

            var normalizedNow = InventoryAuditJson.TruncateToUtcMicroseconds(
                this.timeProvider.GetUtcNow()
            );

            this.DetachUnchangedOwnerEntities(claim.Scope.UserId);

            var delivery = await BuildDeliveryByIdQueryable(
                    this.unitOfWork.GetTable<NotificationDeliveryRow>(),
                    claim.Scope.UserId,
                    claim.DeliveryId
                )
                .SingleOrDefaultAsync(cancellationToken);

            var tokenError = ValidatePersistedClaim(delivery, claim, normalizedNow);
            if (tokenError is not null)
            {
                this.dbContext.ChangeTracker.Clear();
                await transaction.RollbackCleanAsync(cancellationToken);
                return ReminderSendPrepareResult.Terminal(tokenError);
            }

            var preReconcileItems = await ReminderDispatchRepository
                .BuildDeliveryItemsWithScopeQueryable(
                    this.unitOfWork.GetTable<NotificationDeliveryItemRow>(),
                    this.unitOfWork.GetTable<NotificationRow>(),
                    claim.Scope.UserId,
                    [delivery!.Id]
                )
                .ToListAsync(cancellationToken);

            if (!ValidatePersistedScopeMembership(preReconcileItems, claim.Scope, out _))
            {
                this.dbContext.ChangeTracker.Clear();
                await transaction.RollbackCleanAsync(cancellationToken);
                return ReminderSendPrepareResult.Terminal(
                    ReminderSendResult.StaleClaim(claim.DeliveryId, "Scope")
                );
            }

            var reconcileResult =
                await this.reconciliationRepository.ReconcileInActiveTransactionAsync(
                    claim.Scope,
                    normalizedNow,
                    cancellationToken
                );

            if (!reconcileResult.IsSuccess)
            {
                var failure = MapReconciliationFailure(claim.DeliveryId, reconcileResult.Error!);
                this.dbContext.ChangeTracker.Clear();
                await transaction.RollbackCleanAsync(cancellationToken);
                return ReminderSendPrepareResult.Terminal(failure);
            }

            var outcome = reconcileResult.Value!;
            var hasReconciliationMutations =
                outcome.ClosedCount > 0
                || outcome.RepeatUpdatedCount > 0
                || outcome.InsertedCount > 0
                || outcome.InvalidatedDeliveryCount > 0;

            delivery = await this.ReloadTrackedDeliveryAfterReconciliationAsync(
                claim.Scope.UserId,
                claim.DeliveryId,
                cancellationToken
            );

            if (delivery is null)
            {
                this.dbContext.ChangeTracker.Clear();
                await transaction.RollbackCleanAsync(cancellationToken);
                return ReminderSendPrepareResult.Terminal(
                    ReminderSendResult.StaleClaim(claim.DeliveryId, "DeliveryId")
                );
            }

            if (
                !string.Equals(
                    delivery.Status,
                    ReminderDispatchDeliveryStatuses.InFlight,
                    StringComparison.Ordinal
                )
            )
            {
                committedDelivery = delivery;
                reportCommittedSuppressed = true;
                suppressedField = "Reconciliation";
                result = ReminderSendPrepareResult.Terminal(
                    ReminderSendResult.Suppressed(
                        delivery.Id,
                        suppressedField,
                        delivery.ConcurrencyVersion
                    )
                );
                var entry = this.dbContext.Entry(delivery);
                shouldCommit =
                    hasReconciliationMutations
                    || (
                        entry.State != EntityState.Detached && entry.State != EntityState.Unchanged
                    );
            }
            else
            {
                var postReconcileError = ValidatePersistedClaim(delivery, claim, normalizedNow);
                if (postReconcileError is not null)
                {
                    this.dbContext.ChangeTracker.Clear();
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return ReminderSendPrepareResult.Terminal(postReconcileError);
                }

                var dueIds = outcome
                    .EffectiveDueItems.Where(i => i.IsDue)
                    .Select(i => i.NotificationId)
                    .ToHashSet();

                var itemProjections = await ReminderDispatchRepository
                    .BuildDeliveryItemsWithScopeQueryable(
                        this.unitOfWork.GetTable<NotificationDeliveryItemRow>(),
                        this.unitOfWork.GetTable<NotificationRow>(),
                        claim.Scope.UserId,
                        [delivery.Id]
                    )
                    .ToListAsync(cancellationToken);

                var membershipValid = ValidateMembership(
                    itemProjections,
                    claim.Scope,
                    dueIds,
                    out var orderedNotificationIds
                );

                if (!membershipValid)
                {
                    SuppressDelivery(delivery, normalizedNow);
                    committedDelivery = delivery;
                    reportCommittedSuppressed = true;
                    suppressedField = "DeliveryItems";
                    result = ReminderSendPrepareResult.Terminal(
                        ReminderSendResult.Suppressed(
                            delivery.Id,
                            suppressedField,
                            delivery.ConcurrencyVersion + 1L
                        )
                    );
                    shouldCommit = true;
                }
                else
                {
                    var recipientResolution = await ReminderDispatchRecipientStore.ResolveAsync(
                        this.unitOfWork,
                        claim.Scope.UserId,
                        cancellationToken
                    );

                    if (
                        !recipientResolution.IsAvailable
                        || recipientResolution.Recipient!.IdentityId != delivery.IdentityId
                    )
                    {
                        SuppressDelivery(delivery, normalizedNow);
                        committedDelivery = delivery;
                        reportCommittedSuppressed = true;
                        suppressedField = recipientResolution.UnavailableField ?? "IdentityId";
                        result = ReminderSendPrepareResult.Terminal(
                            ReminderSendResult.Suppressed(
                                delivery.Id,
                                suppressedField,
                                delivery.ConcurrencyVersion + 1L
                            )
                        );
                        shouldCommit = true;
                    }
                    else if (recipientResolution.Recipient!.TelegramChatId != claim.TelegramChatId)
                    {
                        this.dbContext.ChangeTracker.Clear();
                        await transaction.RollbackCleanAsync(cancellationToken);
                        return ReminderSendPrepareResult.Terminal(
                            ReminderSendResult.StaleClaim(delivery.Id, "TelegramChatId")
                        );
                    }
                    else
                    {
                        var memberNotifications = await BuildNotificationsByIdsQueryable(
                                this.unitOfWork.GetTable<NotificationRow>(),
                                claim.Scope.UserId,
                                orderedNotificationIds
                            )
                            .ToListAsync(cancellationToken);

                        if (memberNotifications.Count != orderedNotificationIds.Count)
                        {
                            SuppressDelivery(delivery, normalizedNow);
                            committedDelivery = delivery;
                            reportCommittedSuppressed = true;
                            suppressedField = "DeliveryItems";
                            result = ReminderSendPrepareResult.Terminal(
                                ReminderSendResult.Suppressed(
                                    delivery.Id,
                                    suppressedField,
                                    delivery.ConcurrencyVersion + 1L
                                )
                            );
                            shouldCommit = true;
                        }
                        else if (
                            memberNotifications.Any(n =>
                                n.ConcurrencyVersion < 1L || n.ConcurrencyVersion == long.MaxValue
                            )
                        )
                        {
                            this.dbContext.ChangeTracker.Clear();
                            await transaction.RollbackCleanAsync(cancellationToken);
                            return ReminderSendPrepareResult.Terminal(
                                ReminderSendResult.InvalidData(
                                    delivery.Id,
                                    "NotificationConcurrencyVersion"
                                )
                            );
                        }
                        else
                        {
                            var recipient = recipientResolution.Recipient!;
                            var permitNonce = GenerateDistinctNonce(claim.LeaseOwner);
                            var nextVersion = delivery.ConcurrencyVersion + 1L;

                            delivery.LeaseOwner = permitNonce;
                            delivery.UpdatedAt = normalizedNow;
                            committedDelivery = delivery;

                            result = ReminderSendPrepareResult.Prepared(
                                new ReminderSendPreparedPermit(
                                    claim.Scope,
                                    delivery.Id,
                                    delivery.IdentityId,
                                    recipient.TelegramChatId,
                                    delivery.DeliveryKey,
                                    delivery.Body,
                                    permitNonce,
                                    delivery.LeaseUntil!.Value,
                                    nextVersion,
                                    delivery.Attempts,
                                    orderedNotificationIds
                                )
                            );
                            shouldCommit = true;
                        }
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
            if (committedDelivery is not null)
            {
                if (result.IsPrepared)
                {
                    result = ReminderSendPrepareResult.Prepared(
                        result.Permit! with
                        {
                            ConcurrencyVersion = committedDelivery.ConcurrencyVersion,
                        }
                    );
                }
                else if (reportCommittedSuppressed)
                {
                    result = ReminderSendPrepareResult.Terminal(
                        ReminderSendResult.Suppressed(
                            committedDelivery.Id,
                            suppressedField,
                            committedDelivery.ConcurrencyVersion
                        )
                    );
                }
            }

            return result;
        }
        catch (DbUpdateConcurrencyException ex) when (!EfUnitOfWork.HasCleanupFailure(ex))
        {
            this.dbContext.ChangeTracker.Clear();
            return ReminderSendPrepareResult.Terminal(
                ReminderSendResult.Conflict(claim.DeliveryId, "ConcurrencyVersion")
            );
        }
        catch
        {
            this.dbContext.ChangeTracker.Clear();
            throw;
        }
    }

    public async Task<ReminderSendResult> FinalizeAsync(
        ReminderSendPreparedPermit permit,
        ReminderSendTransportResult outcome,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(permit);
        ArgumentNullException.ThrowIfNull(outcome);

        this.EnsureCleanTransactionBoundary("a reminder send finalize operation");

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        ReminderSendResult result;

        try
        {
            await this.reconciliationRepository.AcquireOwnerLocksAsync(
                permit.Scope.UserId,
                cancellationToken
            );

            var normalizedNow = InventoryAuditJson.TruncateToUtcMicroseconds(
                this.timeProvider.GetUtcNow()
            );

            this.DetachUnchangedOwnerEntities(permit.Scope.UserId);

            var delivery = await BuildDeliveryByIdQueryable(
                    this.unitOfWork.GetTable<NotificationDeliveryRow>(),
                    permit.Scope.UserId,
                    permit.DeliveryId
                )
                .SingleOrDefaultAsync(cancellationToken);

            var fenceError = ValidatePermitFence(delivery, permit);
            if (fenceError is not null)
            {
                this.dbContext.ChangeTracker.Clear();
                await transaction.RollbackCleanAsync(cancellationToken);
                return fenceError;
            }

            if (delivery!.ConcurrencyVersion < 1L || delivery.ConcurrencyVersion == long.MaxValue)
            {
                this.dbContext.ChangeTracker.Clear();
                await transaction.RollbackCleanAsync(cancellationToken);
                return ReminderSendResult.InvalidData(
                    permit.DeliveryId,
                    "ConcurrencyVersion",
                    transportAttempted: true
                );
            }

            var itemProjections = await ReminderDispatchRepository
                .BuildDeliveryItemsWithScopeQueryable(
                    this.unitOfWork.GetTable<NotificationDeliveryItemRow>(),
                    this.unitOfWork.GetTable<NotificationRow>(),
                    permit.Scope.UserId,
                    [delivery.Id]
                )
                .ToListAsync(cancellationToken);

            if (
                !ValidatePersistedScopeMembership(
                    itemProjections,
                    permit.Scope,
                    out var persistedNotificationIds
                )
                || persistedNotificationIds.Count != permit.NotificationIds.Count
                || !persistedNotificationIds.SequenceEqual(permit.NotificationIds)
            )
            {
                this.dbContext.ChangeTracker.Clear();
                await transaction.RollbackCleanAsync(cancellationToken);
                return ReminderSendResult.StaleClaim(
                    permit.DeliveryId,
                    "DeliveryItems",
                    transportAttempted: true
                );
            }

            var nextVersion = delivery.ConcurrencyVersion + 1L;
            var notifications = await BuildNotificationsByIdsQueryable(
                    this.unitOfWork.GetTable<NotificationRow>(),
                    permit.Scope.UserId,
                    persistedNotificationIds
                )
                .ToListAsync(cancellationToken);

            if (notifications.Count != persistedNotificationIds.Count)
            {
                this.dbContext.ChangeTracker.Clear();
                await transaction.RollbackCleanAsync(cancellationToken);
                return ReminderSendResult.StaleClaim(
                    permit.DeliveryId,
                    "DeliveryItems",
                    transportAttempted: true
                );
            }

            if (
                notifications.Any(n =>
                    n.ConcurrencyVersion < 1L || n.ConcurrencyVersion == long.MaxValue
                )
            )
            {
                this.dbContext.ChangeTracker.Clear();
                await transaction.RollbackCleanAsync(cancellationToken);
                return ReminderSendResult.InvalidData(
                    permit.DeliveryId,
                    "NotificationConcurrencyVersion",
                    transportAttempted: true
                );
            }

            switch (outcome.Kind)
            {
                case ReminderSendTransportOutcomeKind.Sent:
                {
                    delivery.Status = ReminderDispatchDeliveryStatuses.Sent;
                    delivery.SentAt = normalizedNow;
                    delivery.TelegramMessageId = outcome.ExternalMessageId;
                    delivery.LeaseOwner = null;
                    delivery.LeaseUntil = null;
                    delivery.ErrorCode = null;
                    delivery.UpdatedAt = normalizedNow;

                    foreach (var notification in notifications)
                    {
                        if (string.Equals(notification.Status, "Pending", StringComparison.Ordinal))
                        {
                            notification.Status = "Sent";
                            notification.UpdatedAt = normalizedNow;
                        }
                        else if (
                            string.Equals(notification.Status, "Sent", StringComparison.Ordinal)
                        )
                        {
                            notification.UpdatedAt = normalizedNow;
                            var entry = this.dbContext.Entry(notification);
                            if (entry.State != EntityState.Detached)
                            {
                                entry.Property(n => n.UpdatedAt).IsModified = true;
                            }
                        }
                    }

                    result = ReminderSendResult.Sent(
                        delivery.Id,
                        nextVersion,
                        normalizedNow,
                        outcome.ExternalMessageId
                    );
                    break;
                }

                case ReminderSendTransportOutcomeKind.TransientFailure:
                {
                    var errorCode = ReminderSendPolicy.NormalizeErrorCode(
                        outcome.ErrorCode,
                        ReminderSendPolicy.TransientFallbackErrorCode
                    );

                    if (delivery.Attempts >= ReminderSendPolicy.MaxAttempts)
                    {
                        MarkFailed(delivery, notifications, errorCode, normalizedNow);
                        result = ReminderSendResult.Failed(delivery.Id, nextVersion, errorCode);
                    }
                    else
                    {
                        if (
                            !ReminderSendPolicy.TryComputeRetryNotBefore(
                                normalizedNow,
                                delivery.Attempts,
                                out var notBeforeUtc
                            )
                        )
                        {
                            this.dbContext.ChangeTracker.Clear();
                            await transaction.RollbackCleanAsync(cancellationToken);
                            return ReminderSendResult.InvalidData(
                                delivery.Id,
                                "NotBefore",
                                transportAttempted: true
                            );
                        }

                        delivery.Status = ReminderDispatchDeliveryStatuses.Retry;
                        delivery.NotBefore = notBeforeUtc;
                        delivery.LeaseOwner = null;
                        delivery.LeaseUntil = null;
                        delivery.ErrorCode = errorCode;
                        delivery.UpdatedAt = normalizedNow;

                        result = ReminderSendResult.RetryScheduled(
                            delivery.Id,
                            nextVersion,
                            notBeforeUtc,
                            errorCode
                        );
                    }

                    break;
                }

                case ReminderSendTransportOutcomeKind.PermanentFailure:
                {
                    var errorCode = ReminderSendPolicy.NormalizeErrorCode(
                        outcome.ErrorCode,
                        ReminderSendPolicy.PermanentFallbackErrorCode
                    );
                    MarkFailed(delivery, notifications, errorCode, normalizedNow);
                    result = ReminderSendResult.Failed(delivery.Id, nextVersion, errorCode);
                    break;
                }

                case ReminderSendTransportOutcomeKind.Ambiguous:
                {
                    var errorCode = ReminderSendPolicy.NormalizeErrorCode(
                        outcome.ErrorCode,
                        ReminderSendPolicy.AmbiguousFallbackErrorCode
                    );
                    delivery.LeaseOwner = GenerateDistinctNonce(permit.PermitNonce);
                    delivery.ErrorCode = errorCode;
                    delivery.UpdatedAt = normalizedNow;
                    result = ReminderSendResult.Ambiguous(delivery.Id, nextVersion, errorCode);
                    break;
                }

                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(outcome),
                        outcome.Kind,
                        "Unsupported transport outcome kind."
                    );
            }
        }
        catch
        {
            this.dbContext.ChangeTracker.Clear();
            throw;
        }

        try
        {
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch (DbUpdateConcurrencyException ex) when (!EfUnitOfWork.HasCleanupFailure(ex))
        {
            this.dbContext.ChangeTracker.Clear();
            return ReminderSendResult.Conflict(
                permit.DeliveryId,
                "ConcurrencyVersion",
                transportAttempted: true
            );
        }
        catch
        {
            this.dbContext.ChangeTracker.Clear();
            throw;
        }
    }

    private void EnsureCleanTransactionBoundary(string operationName)
    {
        if (this.dbContext.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException(
                $"Cannot start {operationName} when a database transaction is already active."
            );
        }

        if (this.dbContext.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException(
                $"Cannot start {operationName} when the scoped DbContext has pending unsaved changes."
            );
        }

        BrewSessionTransactionGuard.EnsureAutoDetectChangesEnabled(this.dbContext, operationName);
    }

    private void DetachUnchangedOwnerEntities(Guid ownerId)
    {
        foreach (
            var entry in this.dbContext.ChangeTracker.Entries<NotificationDeliveryRow>().ToList()
        )
        {
            if (entry.Entity.UserId == ownerId && entry.State == EntityState.Unchanged)
            {
                entry.State = EntityState.Detached;
            }
        }

        foreach (var entry in this.dbContext.ChangeTracker.Entries<NotificationRow>().ToList())
        {
            if (entry.Entity.UserId == ownerId && entry.State == EntityState.Unchanged)
            {
                entry.State = EntityState.Detached;
            }
        }
    }

    private async Task<NotificationDeliveryRow?> ReloadTrackedDeliveryAfterReconciliationAsync(
        Guid ownerId,
        Guid deliveryId,
        CancellationToken cancellationToken
    )
    {
        var tracked = this
            .dbContext.ChangeTracker.Entries<NotificationDeliveryRow>()
            .ToList()
            .FirstOrDefault(e =>
                e.Entity.UserId == ownerId
                && e.Entity.Id == deliveryId
                && e.State != EntityState.Detached
                && e.State != EntityState.Deleted
            );

        if (tracked is not null && tracked.State != EntityState.Unchanged)
        {
            return tracked.Entity;
        }

        if (tracked is not null && tracked.State == EntityState.Unchanged)
        {
            tracked.State = EntityState.Detached;
        }

        return await BuildDeliveryByIdQueryable(
                this.unitOfWork.GetTable<NotificationDeliveryRow>(),
                ownerId,
                deliveryId
            )
            .SingleOrDefaultAsync(cancellationToken);
    }

    private static void ValidateClaimInputs(ClaimedReminderDelivery claim)
    {
        if (claim.Scope is null)
        {
            throw new ArgumentException("Claim scope is required.", nameof(claim));
        }

        if (claim.Scope.UserId == Guid.Empty)
        {
            throw new ArgumentException("Claim scope UserId must not be empty.", nameof(claim));
        }

        if (claim.Scope.BrewPlanId == Guid.Empty)
        {
            throw new ArgumentException("Claim scope BrewPlanId must not be empty.", nameof(claim));
        }

        if (claim.DeliveryId == Guid.Empty)
        {
            throw new ArgumentException("Claim DeliveryId must not be empty.", nameof(claim));
        }

        if (claim.LeaseOwner == Guid.Empty)
        {
            throw new ArgumentException("Claim LeaseOwner must not be empty.", nameof(claim));
        }

        if (string.IsNullOrWhiteSpace(claim.DeliveryKey))
        {
            throw new ArgumentException("Claim DeliveryKey must not be empty.", nameof(claim));
        }
    }

    private static ReminderSendResult? ValidatePersistedClaim(
        NotificationDeliveryRow? delivery,
        ClaimedReminderDelivery claim,
        DateTimeOffset normalizedNow
    )
    {
        if (delivery is null)
        {
            return ReminderSendResult.StaleClaim(claim.DeliveryId, "DeliveryId");
        }

        if (
            !string.Equals(
                delivery.Status,
                ReminderDispatchDeliveryStatuses.InFlight,
                StringComparison.Ordinal
            )
        )
        {
            return ReminderSendResult.StaleClaim(claim.DeliveryId, "Status");
        }

        if (delivery.LeaseOwner != claim.LeaseOwner)
        {
            return ReminderSendResult.StaleClaim(claim.DeliveryId, "LeaseOwner");
        }

        if (delivery.ConcurrencyVersion != claim.ConcurrencyVersion)
        {
            return ReminderSendResult.StaleClaim(claim.DeliveryId, "ConcurrencyVersion");
        }

        if (
            !delivery.LeaseUntil.HasValue
            || delivery.LeaseUntil.Value != claim.LeaseUntilUtc
            || delivery.LeaseUntil.Value <= normalizedNow
        )
        {
            return ReminderSendResult.StaleClaim(claim.DeliveryId, "LeaseUntil");
        }

        if (!string.Equals(delivery.DeliveryKey, claim.DeliveryKey, StringComparison.Ordinal))
        {
            return ReminderSendResult.StaleClaim(claim.DeliveryId, "DeliveryKey");
        }

        if (delivery.IdentityId != claim.IdentityId)
        {
            return ReminderSendResult.StaleClaim(claim.DeliveryId, "IdentityId");
        }

        if (claim.TelegramChatId <= 0L)
        {
            return ReminderSendResult.StaleClaim(claim.DeliveryId, "TelegramChatId");
        }

        if (string.IsNullOrWhiteSpace(delivery.Body))
        {
            return ReminderSendResult.InvalidData(claim.DeliveryId, "Body");
        }

        if (delivery.ConcurrencyVersion < 1L || delivery.ConcurrencyVersion >= long.MaxValue - 1L)
        {
            return ReminderSendResult.InvalidData(claim.DeliveryId, "ConcurrencyVersion");
        }

        if (delivery.Attempts < 1 || delivery.Attempts == int.MaxValue)
        {
            return ReminderSendResult.InvalidData(claim.DeliveryId, "Attempts");
        }

        return null;
    }

    private static ReminderSendResult? ValidatePermitFence(
        NotificationDeliveryRow? delivery,
        ReminderSendPreparedPermit permit
    )
    {
        if (delivery is null)
        {
            return ReminderSendResult.StaleClaim(
                permit.DeliveryId,
                "DeliveryId",
                transportAttempted: true
            );
        }

        if (
            !string.Equals(
                delivery.Status,
                ReminderDispatchDeliveryStatuses.InFlight,
                StringComparison.Ordinal
            )
        )
        {
            return ReminderSendResult.StaleClaim(
                permit.DeliveryId,
                "Status",
                transportAttempted: true
            );
        }

        if (delivery.LeaseOwner != permit.PermitNonce)
        {
            return ReminderSendResult.StaleClaim(
                permit.DeliveryId,
                "LeaseOwner",
                transportAttempted: true
            );
        }

        if (delivery.ConcurrencyVersion != permit.ConcurrencyVersion)
        {
            return ReminderSendResult.StaleClaim(
                permit.DeliveryId,
                "ConcurrencyVersion",
                transportAttempted: true
            );
        }

        if (!string.Equals(delivery.DeliveryKey, permit.DeliveryKey, StringComparison.Ordinal))
        {
            return ReminderSendResult.StaleClaim(
                permit.DeliveryId,
                "DeliveryKey",
                transportAttempted: true
            );
        }

        if (delivery.IdentityId != permit.IdentityId)
        {
            return ReminderSendResult.StaleClaim(
                permit.DeliveryId,
                "IdentityId",
                transportAttempted: true
            );
        }

        if (!delivery.LeaseUntil.HasValue || delivery.LeaseUntil.Value != permit.LeaseUntilUtc)
        {
            return ReminderSendResult.StaleClaim(
                permit.DeliveryId,
                "LeaseUntil",
                transportAttempted: true
            );
        }

        return null;
    }

    private static bool ValidatePersistedScopeMembership(
        IReadOnlyList<ReminderDispatchRepository.DeliveryItemScopeProjection> items,
        ReminderReconciliationScope scope,
        out List<Guid> orderedNotificationIds
    )
    {
        orderedNotificationIds = [];
        if (items.Count == 0)
        {
            return false;
        }

        var ordered = items.OrderBy(i => i.Position).ToList();
        var seen = new HashSet<Guid>();
        for (var index = 0; index < ordered.Count; index++)
        {
            var item = ordered[index];
            if (
                item.Position != index
                || item.NotificationUserId != scope.UserId
                || item.BrewPlanId != scope.BrewPlanId
                || item.BrewSessionId != scope.BrewSessionId
                || !seen.Add(item.NotificationId)
            )
            {
                orderedNotificationIds.Clear();
                return false;
            }

            orderedNotificationIds.Add(item.NotificationId);
        }

        return true;
    }

    private static bool ValidateMembership(
        IReadOnlyList<ReminderDispatchRepository.DeliveryItemScopeProjection> items,
        ReminderReconciliationScope scope,
        HashSet<Guid> dueIds,
        out List<Guid> orderedNotificationIds
    )
    {
        orderedNotificationIds = [];
        if (items.Count == 0)
        {
            return false;
        }

        var ordered = items.OrderBy(i => i.Position).ToList();
        var seen = new HashSet<Guid>();
        for (var index = 0; index < ordered.Count; index++)
        {
            var item = ordered[index];
            var isDeliverable =
                string.Equals(item.NotificationStatus, "Pending", StringComparison.Ordinal)
                || string.Equals(item.NotificationStatus, "Sent", StringComparison.Ordinal);

            if (
                item.Position != index
                || item.NotificationUserId != scope.UserId
                || item.BrewPlanId != scope.BrewPlanId
                || item.BrewSessionId != scope.BrewSessionId
                || !isDeliverable
                || !dueIds.Contains(item.NotificationId)
                || !seen.Add(item.NotificationId)
            )
            {
                orderedNotificationIds.Clear();
                return false;
            }

            orderedNotificationIds.Add(item.NotificationId);
        }

        return true;
    }

    private static void SuppressDelivery(
        NotificationDeliveryRow delivery,
        DateTimeOffset normalizedNow
    )
    {
        delivery.Status = ReminderDispatchDeliveryStatuses.Cancelled;
        delivery.LeaseOwner = null;
        delivery.LeaseUntil = null;
        delivery.ErrorCode = ReminderSendPolicy.SuppressedErrorCode;
        delivery.UpdatedAt = normalizedNow;
    }

    private static void MarkFailed(
        NotificationDeliveryRow delivery,
        IReadOnlyList<NotificationRow> notifications,
        string errorCode,
        DateTimeOffset normalizedNow
    )
    {
        delivery.Status = ReminderDispatchDeliveryStatuses.Failed;
        delivery.LeaseOwner = null;
        delivery.LeaseUntil = null;
        delivery.ErrorCode = errorCode;
        delivery.UpdatedAt = normalizedNow;

        foreach (var notification in notifications)
        {
            if (
                string.Equals(notification.Status, "Pending", StringComparison.Ordinal)
                || string.Equals(notification.Status, "Sent", StringComparison.Ordinal)
            )
            {
                notification.Status = "Failed";
                notification.UpdatedAt = normalizedNow;
            }
        }
    }

    private static Guid GenerateDistinctNonce(Guid priorLeaseOwner)
    {
        var nonce = Guid.NewGuid();
        while (nonce == Guid.Empty || nonce == priorLeaseOwner)
        {
            nonce = Guid.NewGuid();
        }

        return nonce;
    }

    private static ReminderSendResult MapReconciliationFailure(
        Guid deliveryId,
        ReminderReconciliationError error
    ) =>
        error.Kind switch
        {
            ReminderReconciliationFailureKind.NotFound => ReminderSendResult.NotFound(
                deliveryId,
                error.Field
            ),
            ReminderReconciliationFailureKind.Conflict => ReminderSendResult.Conflict(
                deliveryId,
                error.Field
            ),
            _ => ReminderSendResult.InvalidData(deliveryId, error.Field),
        };
}
