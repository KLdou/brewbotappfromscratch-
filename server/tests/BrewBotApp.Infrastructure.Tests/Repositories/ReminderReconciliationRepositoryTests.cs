using BrewBotApp.Application.Notifications;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class ReminderReconciliationRepositoryTests
{
    private const string dummyConnectionString =
        "Host=localhost;Port=5432;Database=brewbot_unit_test;Username=unit_test_user;Password=dummy-non-secret-placeholder";

    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid otherOwnerId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid planId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid otherPlanId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid planRevisionId = Guid.Parse(
        "55555555-5555-5555-5555-555555555555"
    );
    private static readonly Guid sessionId = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private static readonly Guid identityId = Guid.Parse("99999999-9999-9999-9999-999999999999");
    private static readonly DateTimeOffset baseNow = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AddBrewBotPersistence_registers_IReminderReconciliationRepository_as_scoped()
    {
        var services = new ServiceCollection();
        services.AddBrewBotPersistence(dummyConnectionString);
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();

        var repo = scope.ServiceProvider.GetService<IReminderReconciliationRepository>();
        Assert.NotNull(repo);
        Assert.IsType<ReminderReconciliationRepository>(repo);
    }

    [Fact]
    public void Queries_translate_to_postgres_sql_and_restrict_joins_to_owner()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(dummyConnectionString)
            .Options;
        using var dbContext = new BrewBotDbContext(options);

        var targetIds = new[] { Guid.NewGuid() };
        var trackedSql = ReminderReconciliationRepository
            .BuildTrackedNotificationsQueryable(
                dbContext.Set<NotificationRow>(),
                ownerId,
                targetIds
            )
            .ToQueryString();
        Assert.Contains("notification", trackedSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", trackedSql, StringComparison.OrdinalIgnoreCase);

        var deliveriesSql = ReminderReconciliationRepository
            .BuildAffectedUnsentDeliveriesQueryable(
                dbContext.Set<NotificationDeliveryRow>(),
                dbContext.Set<NotificationDeliveryItemRow>(),
                ownerId,
                targetIds
            )
            .ToQueryString();
        Assert.Contains("notification_delivery", deliveriesSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "notification_delivery_item",
            deliveriesSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains("user_id", deliveriesSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Pending", deliveriesSql, StringComparison.Ordinal);
        Assert.Contains("Retry", deliveriesSql, StringComparison.Ordinal);
        Assert.Contains("InFlight", deliveriesSql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReconcileScopeAsync_acquires_owner_locks_via_production_orchestration_in_account_plan_session_order()
    {
        var recorded = new List<(string Stage, Guid OwnerId)>();
        var (repo, session, dbContext) = CreateHarness(
            baseNow,
            new ReminderReconciliationRepository.OwnerLockPrimitives(
                AcquireAccountLockAsync: (_, id, _) =>
                {
                    recorded.Add(("account", id));
                    return Task.CompletedTask;
                },
                AcquirePlanLockAsync: (_, id, _) =>
                {
                    recorded.Add(("plan", id));
                    return Task.CompletedTask;
                },
                AcquireSessionLockAsync: (_, id, _) =>
                {
                    recorded.Add(("session", id));
                    return Task.CompletedTask;
                }
            )
        );
        SeedPlanScope(session, scheduledAt: baseNow.AddHours(1));

        var result = await repo.ReconcileScopeAsync(
            new ReminderReconciliationScope(ownerId, planId, null)
        );

        Assert.True(result.IsSuccess);
        Assert.Equal([("account", ownerId), ("plan", ownerId), ("session", ownerId)], recorded);
        Assert.Equal(1, session.FlushCount);
        Assert.Equal(1, session.CommitCount);
        Assert.False(dbContext.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task ReconcileScopeAsync_validates_scope_and_maps_only_exact_missing_scope_exceptions()
    {
        var (repo, session, dbContext) = CreateHarness(baseNow);
        session.Settings.Add(
            CreateSettings(otherOwnerId, remindersEnabled: true, repeatSeconds: 300)
        );
        session.Plans.Add(CreatePlan(otherOwnerId, planId, scheduledAt: baseNow.AddHours(1)));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.ReconcileScopeAsync(new ReminderReconciliationScope(Guid.Empty, planId, null))
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.ReconcileScopeAsync(new ReminderReconciliationScope(ownerId, Guid.Empty, null))
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.ReconcileScopeAsync(new ReminderReconciliationScope(ownerId, planId, Guid.Empty))
        );

        var missingSettings = await repo.ReconcileScopeAsync(
            new ReminderReconciliationScope(ownerId, planId, null)
        );
        Assert.False(missingSettings.IsSuccess);
        Assert.Null(missingSettings.Value);
        Assert.Equal(ReminderReconciliationFailureKind.NotFound, missingSettings.Error?.Kind);
        Assert.Equal("UserSettings", missingSettings.Error?.Field);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.False(dbContext.ChangeTracker.HasChanges());

        session.Settings.Add(CreateSettings(ownerId, remindersEnabled: true, repeatSeconds: 300));
        var missingPlan = await repo.ReconcileScopeAsync(
            new ReminderReconciliationScope(ownerId, planId, null)
        );
        Assert.False(missingPlan.IsSuccess);
        Assert.Equal(ReminderReconciliationFailureKind.NotFound, missingPlan.Error?.Kind);
        Assert.Equal("BrewPlanId", missingPlan.Error?.Field);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(2, session.RollbackCount);

        var missingSession = await repo.ReconcileScopeAsync(
            new ReminderReconciliationScope(ownerId, planId, sessionId)
        );
        Assert.False(missingSession.IsSuccess);
        Assert.Equal(ReminderReconciliationFailureKind.NotFound, missingSession.Error?.Kind);
        Assert.Equal("BrewSessionId", missingSession.Error?.Field);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(3, session.RollbackCount);

        // Arbitrary InvalidOperationException containing "was not found" must NOT be mapped to NotFound.
        session.OnTableAccess = t =>
        {
            if (t == typeof(UserSettingsRow))
            {
                throw new InvalidOperationException("Arbitrary provider row was not found.");
            }
        };
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.ReconcileScopeAsync(new ReminderReconciliationScope(ownerId, planId, null))
        );
        Assert.Equal("Arbitrary provider row was not found.", ex.Message);
        Assert.Equal(4, session.RollbackCount);
        Assert.False(dbContext.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task ReconcileScopeAsync_flushes_once_on_mutation_and_zero_on_noop_rerun()
    {
        var (repo, session, dbContext) = CreateHarness(baseNow);
        SeedPlanScope(session, scheduledAt: baseNow.AddHours(-1));
        var scope = new ReminderReconciliationScope(ownerId, planId, null);

        var first = await repo.ReconcileScopeAsync(scope);
        Assert.True(first.IsSuccess);
        Assert.Equal(1, first.Value!.InsertedCount);
        Assert.Equal(0, first.Value.ClosedCount);
        Assert.Equal(1, session.FlushCount);
        Assert.Equal(1, session.CommitCount);
        Assert.Equal(0, session.RollbackCount);
        Assert.Single(session.Notifications);
        var inserted = session.Notifications[0];
        Assert.NotEqual(Guid.Empty, inserted.Id);
        Assert.Equal(ReminderNotificationStatuses.Pending, inserted.Status);
        Assert.Equal(1L, inserted.ConcurrencyVersion);
        Assert.Single(first.Value.EffectiveDueItems);
        Assert.Equal(inserted.Id, first.Value.EffectiveDueItems[0].NotificationId);
        Assert.True(first.Value.EffectiveDueItems[0].IsDue);
        Assert.False(dbContext.ChangeTracker.HasChanges());

        var second = await repo.ReconcileScopeAsync(scope);
        Assert.True(second.IsSuccess);
        Assert.Equal(0, second.Value!.InsertedCount);
        Assert.Equal(0, second.Value.ClosedCount);
        Assert.Equal(0, second.Value.RepeatUpdatedCount);
        Assert.Equal(1, session.FlushCount);
        Assert.Equal(1, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Equal(1L, session.Notifications[0].ConcurrencyVersion);
        Assert.Equal(inserted.Id, second.Value.EffectiveDueItems[0].NotificationId);
        Assert.False(dbContext.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task ReconcileScopeAsync_handles_A_to_B_to_A_generation_progression_with_resolved_ids()
    {
        var (repo, session, _) = CreateHarness(baseNow);
        var timeA = baseNow.AddHours(1);
        var timeB = baseNow.AddHours(2);
        SeedPlanScope(session, scheduledAt: timeA);
        var scope = new ReminderReconciliationScope(ownerId, planId, null);

        var r1 = await repo.ReconcileScopeAsync(scope);
        Assert.True(r1.IsSuccess);
        var gen1 = session.Notifications.Single(n => n.ScheduleGeneration == 1);
        Assert.Equal(ReminderNotificationStatuses.Pending, gen1.Status);

        session.Plans[0].ScheduledAt = timeB;
        var r2 = await repo.ReconcileScopeAsync(scope);
        Assert.True(r2.IsSuccess);
        Assert.Equal(1, r2.Value!.ClosedCount);
        Assert.Equal(1, r2.Value.InsertedCount);
        Assert.Equal(ReminderNotificationStatuses.Superseded, gen1.Status);
        var gen2 = session.Notifications.Single(n => n.ScheduleGeneration == 2);
        Assert.Equal(ReminderNotificationStatuses.Pending, gen2.Status);
        Assert.Equal(gen2.Id, r2.Value.EffectiveDueItems.Single().NotificationId);

        session.Plans[0].ScheduledAt = timeA;
        var r3 = await repo.ReconcileScopeAsync(scope);
        Assert.True(r3.IsSuccess);
        Assert.Equal(1, r3.Value!.ClosedCount);
        Assert.Equal(1, r3.Value.InsertedCount);
        Assert.Equal(ReminderNotificationStatuses.Superseded, gen2.Status);
        var gen3 = session.Notifications.Single(n => n.ScheduleGeneration == 3);
        Assert.Equal(ReminderNotificationStatuses.Pending, gen3.Status);
        Assert.Equal(gen3.Id, r3.Value.EffectiveDueItems.Single().NotificationId);
        Assert.Equal(3, session.FlushCount);
        Assert.Equal(3, session.CommitCount);
    }

    [Fact]
    public async Task ReconcileScopeAsync_preserves_acknowledged_notification_without_churn()
    {
        var (repo, session, _) = CreateHarness(baseNow);
        var scheduledAt = baseNow.AddHours(-1);
        SeedPlanScope(session, scheduledAt: scheduledAt);
        var scope = new ReminderReconciliationScope(ownerId, planId, null);

        var r1 = await repo.ReconcileScopeAsync(scope);
        Assert.True(r1.IsSuccess);
        var row = session.Notifications.Single();
        row.Status = ReminderNotificationStatuses.Acknowledged;
        row.AcknowledgedAt = baseNow.AddMinutes(-5);
        row.ConcurrencyVersion = 2L;

        var r2 = await repo.ReconcileScopeAsync(scope);
        Assert.True(r2.IsSuccess);
        Assert.Equal(0, r2.Value!.ClosedCount);
        Assert.Equal(0, r2.Value.InsertedCount);
        Assert.Equal(0, r2.Value.RepeatUpdatedCount);
        Assert.Equal(1, session.FlushCount);
        Assert.Equal(ReminderNotificationStatuses.Acknowledged, row.Status);
        Assert.Equal(2L, row.ConcurrencyVersion);
        Assert.Empty(r2.Value.EffectiveDueItems);
    }

    [Fact]
    public async Task ReconcileScopeAsync_updates_repeat_on_sent_notification_and_invalidates_stale_queued_repeat()
    {
        var (repo, session, _) = CreateHarness(baseNow);
        SeedPlanScope(session, scheduledAt: baseNow.AddHours(-1), repeatSeconds: 300);
        var scope = new ReminderReconciliationScope(ownerId, planId, null);

        var r1 = await repo.ReconcileScopeAsync(scope);
        Assert.True(r1.IsSuccess);
        var notification = session.Notifications.Single();
        notification.Status = ReminderNotificationStatuses.Sent;

        var sentDelivery = CreateDelivery(ownerId, "Sent", withLease: false);
        sentDelivery.SentAt = baseNow.AddMinutes(-2);
        var queuedRepeatDelivery = CreateDelivery(ownerId, "Pending", withLease: false);
        session.Deliveries.AddRange([sentDelivery, queuedRepeatDelivery]);
        session.DeliveryItems.AddRange([
            CreateDeliveryItem(ownerId, sentDelivery.Id, notification.Id, 0),
            CreateDeliveryItem(ownerId, queuedRepeatDelivery.Id, notification.Id, 0),
        ]);

        // Change repeat interval so notification gets a repeat update
        session.Settings[0].RepeatSeconds = 600;
        var r2 = await repo.ReconcileScopeAsync(scope);

        Assert.True(r2.IsSuccess);
        Assert.Equal(0, r2.Value!.ClosedCount);
        Assert.Equal(0, r2.Value.InsertedCount);
        Assert.Equal(1, r2.Value.RepeatUpdatedCount);
        Assert.Equal(1, r2.Value.InvalidatedDeliveryCount);
        Assert.Equal(600, notification.RepeatSeconds);
        Assert.Equal(ReminderNotificationStatuses.Sent, notification.Status);
        Assert.Equal("Sent", sentDelivery.Status);
        Assert.Equal("Cancelled", queuedRepeatDelivery.Status);
        Assert.Equal(2, session.FlushCount);
        Assert.Equal(2, session.CommitCount);
    }

    [Fact]
    public async Task ReconcileScopeAsync_invalidates_unsent_mixed_envelopes_only_and_preserves_sent_and_unrelated()
    {
        var (repo, session, _) = CreateHarness(baseNow);
        var timeA = baseNow.AddHours(1);
        SeedPlanScope(session, scheduledAt: timeA);
        var scope = new ReminderReconciliationScope(ownerId, planId, null);

        var r1 = await repo.ReconcileScopeAsync(scope);
        Assert.True(r1.IsSuccess);
        var targetNotification = session.Notifications.Single();

        var unrelatedNotification = new NotificationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = otherPlanId,
            Kind = "PlanOverdue",
            DeduplicationKey = $"plan:{otherPlanId:N}:overdue",
            PlannedAt = baseNow.AddHours(-1),
            ScheduleGeneration = 1,
            RepeatSeconds = 300,
            Status = ReminderNotificationStatuses.Pending,
            CreatedAt = baseNow.AddHours(-1),
            UpdatedAt = baseNow.AddHours(-1),
            ConcurrencyVersion = 1L,
        };
        session.Notifications.Add(unrelatedNotification);

        var pendingDelivery = CreateDelivery(ownerId, "Pending", withLease: false);
        var retryDelivery = CreateDelivery(ownerId, "Retry", withLease: false);
        var inFlightDelivery = CreateDelivery(ownerId, "InFlight", withLease: true);
        var sentDelivery = CreateDelivery(ownerId, "Sent", withLease: false);
        sentDelivery.SentAt = baseNow.AddMinutes(-10);
        var unrelatedDelivery = CreateDelivery(ownerId, "Pending", withLease: false);

        session.Deliveries.AddRange([
            pendingDelivery,
            retryDelivery,
            inFlightDelivery,
            sentDelivery,
            unrelatedDelivery,
        ]);

        session.DeliveryItems.AddRange([
            CreateDeliveryItem(ownerId, pendingDelivery.Id, targetNotification.Id, 0),
            CreateDeliveryItem(ownerId, pendingDelivery.Id, unrelatedNotification.Id, 1),
            CreateDeliveryItem(ownerId, retryDelivery.Id, targetNotification.Id, 0),
            CreateDeliveryItem(ownerId, inFlightDelivery.Id, targetNotification.Id, 0),
            CreateDeliveryItem(ownerId, sentDelivery.Id, targetNotification.Id, 0),
            CreateDeliveryItem(ownerId, unrelatedDelivery.Id, unrelatedNotification.Id, 0),
        ]);

        session.Plans[0].ScheduledAt = baseNow.AddHours(3);
        var r2 = await repo.ReconcileScopeAsync(scope);

        Assert.True(r2.IsSuccess);
        Assert.Equal(3, r2.Value!.InvalidatedDeliveryCount);
        Assert.Equal("Cancelled", pendingDelivery.Status);
        Assert.Equal("Cancelled", retryDelivery.Status);
        Assert.Equal("Cancelled", inFlightDelivery.Status);
        Assert.Null(inFlightDelivery.LeaseOwner);
        Assert.Null(inFlightDelivery.LeaseUntil);
        Assert.Equal("Sent", sentDelivery.Status);
        Assert.Equal("Pending", unrelatedDelivery.Status);
        Assert.Equal(ReminderNotificationStatuses.Pending, unrelatedNotification.Status);
        Assert.Equal(6, session.DeliveryItems.Count);
    }

    [Fact]
    public async Task ReconcileScopeAsync_returns_Conflict_with_one_rollback_and_no_result_on_real_EfUnitOfWork_flush_conflict()
    {
        var (repo, session, dbContext) = CreateHarness(baseNow);
        SeedPlanScope(session, scheduledAt: baseNow.AddHours(1));
        var scope = new ReminderReconciliationScope(ownerId, planId, null);

        var r1 = await repo.ReconcileScopeAsync(scope);
        Assert.True(r1.IsSuccess);
        var originalId = session.Notifications.Single().Id;

        session.Plans[0].ScheduledAt = baseNow.AddHours(2);
        session.FlushFailureAt = 2;
        session.FlushFailure = new DbUpdateConcurrencyException("Simulated concurrency conflict.");

        var r2 = await repo.ReconcileScopeAsync(scope);
        Assert.False(r2.IsSuccess);
        Assert.Null(r2.Value);
        Assert.Equal(ReminderReconciliationFailureKind.Conflict, r2.Error?.Kind);
        Assert.Equal("ConcurrencyVersion", r2.Error?.Field);
        Assert.Equal(1, session.RollbackCount);
        Assert.Single(session.Notifications);
        Assert.Equal(originalId, session.Notifications[0].Id);
        Assert.Equal(ReminderNotificationStatuses.Pending, session.Notifications[0].Status);
        Assert.False(dbContext.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task ReconcileScopeAsync_preserves_original_unrelated_flush_failure_without_masking()
    {
        var (repo, session, dbContext) = CreateHarness(baseNow);
        SeedPlanScope(session, scheduledAt: baseNow.AddHours(1));
        var scope = new ReminderReconciliationScope(ownerId, planId, null);

        session.FlushFailureAt = 1;
        session.FlushFailure = new IOException("Simulated transport drop.");

        var ex = await Assert.ThrowsAsync<IOException>(() => repo.ReconcileScopeAsync(scope));
        Assert.Equal("Simulated transport drop.", ex.Message);
        Assert.Equal(1, session.RollbackCount);
        Assert.Empty(session.Notifications);
        Assert.False(dbContext.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task ReconcileScopeAsync_preserves_cancellation_on_flush_without_masking()
    {
        var (repo, session, dbContext) = CreateHarness(baseNow);
        SeedPlanScope(session, scheduledAt: baseNow.AddHours(1));
        var scope = new ReminderReconciliationScope(ownerId, planId, null);

        using var cts = new CancellationTokenSource();
        session.OnFlush = _ =>
        {
            cts.Cancel();
            throw new OperationCanceledException(cts.Token);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repo.ReconcileScopeAsync(scope, cts.Token)
        );
        Assert.Equal(1, session.RollbackCount);
        Assert.Empty(session.Notifications);
        Assert.False(dbContext.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task ReconcileScopeAsync_maps_clean_unique_violation_to_Conflict_and_clears_tracker()
    {
        var (repo, session, dbContext) = CreateHarness(baseNow);
        SeedPlanScope(session, scheduledAt: baseNow.AddHours(1));
        var scope = new ReminderReconciliationScope(ownerId, planId, null);

        var pg = new PostgresException(
            "duplicate deduplication key",
            "ERROR",
            "ERROR",
            PostgresErrorCodes.UniqueViolation,
            constraintName: "uq_notification_deduplication_key"
        );
        session.FlushFailureAt = 1;
        session.FlushFailure = new DbUpdateException("Simulated unique conflict.", pg);

        var result = await repo.ReconcileScopeAsync(scope);

        Assert.False(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal(ReminderReconciliationFailureKind.Conflict, result.Error?.Kind);
        Assert.Equal("DeduplicationKey", result.Error?.Field);
        Assert.Equal(1, session.RollbackCount);
        Assert.Empty(session.Notifications);
        Assert.False(dbContext.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task ReconcileScopeAsync_rethrows_concurrency_failure_with_attached_rollback_cleanup_cause()
    {
        var (repo, session, dbContext) = CreateHarness(baseNow);
        SeedPlanScope(session, scheduledAt: baseNow.AddHours(1));
        var scope = new ReminderReconciliationScope(ownerId, planId, null);

        var original = new DbUpdateConcurrencyException("Simulated concurrency conflict.");
        var cleanup = new InvalidOperationException("Simulated rollback failure.");
        session.FlushFailureAt = 1;
        session.FlushFailure = original;
        session.RollbackFailure = cleanup;

        var thrown = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            repo.ReconcileScopeAsync(scope)
        );

        Assert.Same(original, thrown);
        Assert.True(EfUnitOfWork.HasCleanupFailure(thrown));
        Assert.Same(cleanup, thrown.Data[EfUnitOfWork.PersistenceCleanupFailureDataKey]);
        Assert.Equal(1, session.RollbackCount);
        Assert.False(dbContext.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task ReconcileScopeAsync_rethrows_unique_violation_with_attached_disposal_cleanup_cause()
    {
        var (repo, session, dbContext) = CreateHarness(baseNow);
        SeedPlanScope(session, scheduledAt: baseNow.AddHours(1));
        var scope = new ReminderReconciliationScope(ownerId, planId, null);

        var pg = new PostgresException(
            "duplicate deduplication key",
            "ERROR",
            "ERROR",
            PostgresErrorCodes.UniqueViolation,
            constraintName: "uq_notification_deduplication_key"
        );
        var original = new DbUpdateException("Simulated unique conflict.", pg);
        var cleanup = new IOException("Simulated transaction disposal failure.");
        session.FlushFailureAt = 1;
        session.FlushFailure = original;
        session.DisposeTransactionFailure = cleanup;

        var thrown = await Assert.ThrowsAsync<DbUpdateException>(() =>
            repo.ReconcileScopeAsync(scope)
        );

        Assert.Same(original, thrown);
        Assert.True(EfUnitOfWork.HasCleanupFailure(thrown));
        Assert.Same(cleanup, thrown.Data[EfUnitOfWork.PersistenceCleanupFailureDataKey]);
        Assert.Equal(1, session.RollbackCount);
        Assert.False(dbContext.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task ReconcileInActiveTransactionAsync_stages_without_flushing_or_nesting()
    {
        var (repo, session, _) = CreateHarness(baseNow);
        SeedPlanScope(session, scheduledAt: baseNow.AddHours(-1));
        var scope = new ReminderReconciliationScope(ownerId, planId, null);

        var result = await repo.ReconcileInActiveTransactionAsync(scope, baseNow);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value!.InsertedCount);
        Assert.Equal(0, session.BeginCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(0, session.FlushCount);
    }

    [Fact]
    public async Task ReconcileScopeAsync_skips_same_owner_custom_outside_scope_and_replay_is_noop()
    {
        var (repo, session, dbContext) = CreateHarness(baseNow);
        SeedPlanScope(session, scheduledAt: baseNow.AddHours(-1));
        var planOverdueKey = $"{ReminderSchedule.KindPlanOverdue}:{planId:D}";

        var customOutsideScope = new NotificationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = null,
            BrewSessionId = null,
            StepId = null,
            Kind = ReminderReconciliation.KindCustom,
            DeduplicationKey = planOverdueKey,
            PlannedAt = baseNow.AddHours(-2),
            ScheduleGeneration = 1,
            RepeatSeconds = null,
            Status = ReminderNotificationStatuses.Pending,
            CreatedAt = baseNow.AddHours(-2),
            UpdatedAt = baseNow.AddHours(-2),
            ConcurrencyVersion = 1L,
        };
        session.Notifications.Add(customOutsideScope);

        var scope = new ReminderReconciliationScope(ownerId, planId, null);
        var first = await repo.ReconcileScopeAsync(scope);

        Assert.True(first.IsSuccess);
        Assert.Equal(1, first.Value!.InsertedCount);
        Assert.Equal(0, first.Value.ClosedCount);
        Assert.Equal(1, session.FlushCount);
        Assert.Equal(1, session.CommitCount);

        var inserted = session.Notifications.Single(n => n.Id != customOutsideScope.Id);
        Assert.Equal(2, inserted.ScheduleGeneration);
        Assert.Equal(ReminderSchedule.KindPlanOverdue, inserted.Kind);
        Assert.Equal(ReminderNotificationStatuses.Pending, customOutsideScope.Status);
        Assert.Equal(1L, customOutsideScope.ConcurrencyVersion);

        var due = Assert.Single(first.Value.EffectiveDueItems);
        Assert.Equal(inserted.Id, due.NotificationId);
        Assert.Equal(2, due.ScheduleGeneration);
        Assert.False(dbContext.ChangeTracker.HasChanges());

        // Replay must be an idempotent no-op with zero flushes/commits.
        var replay = await repo.ReconcileScopeAsync(scope);
        Assert.True(replay.IsSuccess);
        Assert.Equal(0, replay.Value!.InsertedCount);
        Assert.Equal(0, replay.Value.ClosedCount);
        Assert.Equal(0, replay.Value.RepeatUpdatedCount);
        Assert.Equal(1, session.FlushCount);
        Assert.Equal(1, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        var replayDue = Assert.Single(replay.Value.EffectiveDueItems);
        Assert.Equal(inserted.Id, replayDue.NotificationId);
        Assert.Equal(2, replayDue.ScheduleGeneration);
    }

    [Fact]
    public async Task ReconcileScopeAsync_changed_schedule_skips_occupied_and_racing_unique_violation_remains_conflict()
    {
        var (repo, session, dbContext) = CreateHarness(baseNow);
        SeedPlanScope(session, scheduledAt: baseNow.AddHours(2));
        var planOverdueKey = $"{ReminderSchedule.KindPlanOverdue}:{planId:D}";

        // Existing active managed gen 1 at old schedule, plus same-owner Custom outside scope at gen 2, plus other-owner at gen 3.
        session.Notifications.Add(
            new NotificationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                BrewSessionId = null,
                StepId = null,
                Kind = ReminderSchedule.KindPlanOverdue,
                DeduplicationKey = planOverdueKey,
                PlannedAt = baseNow.AddHours(1),
                ScheduleGeneration = 1,
                RepeatSeconds = 300,
                Status = ReminderNotificationStatuses.Pending,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
                ConcurrencyVersion = 1L,
            }
        );
        session.Notifications.Add(
            new NotificationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = null,
                BrewSessionId = null,
                StepId = null,
                Kind = ReminderReconciliation.KindCustom,
                DeduplicationKey = planOverdueKey,
                PlannedAt = baseNow,
                ScheduleGeneration = 2,
                RepeatSeconds = null,
                Status = ReminderNotificationStatuses.Pending,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
                ConcurrencyVersion = 1L,
            }
        );
        session.Notifications.Add(
            new NotificationRow
            {
                Id = Guid.NewGuid(),
                UserId = otherOwnerId,
                BrewPlanId = null,
                BrewSessionId = null,
                StepId = null,
                Kind = ReminderReconciliation.KindCustom,
                DeduplicationKey = planOverdueKey,
                PlannedAt = baseNow,
                ScheduleGeneration = 3,
                RepeatSeconds = null,
                Status = ReminderNotificationStatuses.Pending,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
                ConcurrencyVersion = 1L,
            }
        );

        var scope = new ReminderReconciliationScope(ownerId, planId, null);

        // Simulate a concurrent race hitting uq_notification_logical on flush: must still map to Conflict/DeduplicationKey.
        var pg = new PostgresException(
            "duplicate logical notification",
            "ERROR",
            "ERROR",
            PostgresErrorCodes.UniqueViolation,
            constraintName: "uq_notification_logical"
        );
        session.FlushFailureAt = 1;
        session.FlushFailure = new DbUpdateException("Simulated unique race.", pg);

        var conflict = await repo.ReconcileScopeAsync(scope);
        Assert.False(conflict.IsSuccess);
        Assert.Equal(ReminderReconciliationFailureKind.Conflict, conflict.Error?.Kind);
        Assert.Equal("DeduplicationKey", conflict.Error?.Field);
        Assert.Equal(1, session.RollbackCount);
        Assert.False(dbContext.ChangeTracker.HasChanges());

        // Without race (fresh UnitOfWork), allocates gen 3 (skipping same-owner gen 2, unaffected by other-owner gen 3).
        var (repo2, session2, dbContext2) = CreateHarness(baseNow);
        SeedPlanScope(session2, scheduledAt: baseNow.AddHours(2));
        session2.Notifications.Add(
            new NotificationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                BrewSessionId = null,
                StepId = null,
                Kind = ReminderSchedule.KindPlanOverdue,
                DeduplicationKey = planOverdueKey,
                PlannedAt = baseNow.AddHours(1),
                ScheduleGeneration = 1,
                RepeatSeconds = 300,
                Status = ReminderNotificationStatuses.Pending,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
                ConcurrencyVersion = 1L,
            }
        );
        session2.Notifications.Add(
            new NotificationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = null,
                BrewSessionId = null,
                StepId = null,
                Kind = ReminderReconciliation.KindCustom,
                DeduplicationKey = planOverdueKey,
                PlannedAt = baseNow,
                ScheduleGeneration = 2,
                RepeatSeconds = null,
                Status = ReminderNotificationStatuses.Pending,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
                ConcurrencyVersion = 1L,
            }
        );
        session2.Notifications.Add(
            new NotificationRow
            {
                Id = Guid.NewGuid(),
                UserId = otherOwnerId,
                BrewPlanId = null,
                BrewSessionId = null,
                StepId = null,
                Kind = ReminderReconciliation.KindCustom,
                DeduplicationKey = planOverdueKey,
                PlannedAt = baseNow,
                ScheduleGeneration = 3,
                RepeatSeconds = null,
                Status = ReminderNotificationStatuses.Pending,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
                ConcurrencyVersion = 1L,
            }
        );

        var success = await repo2.ReconcileScopeAsync(scope);
        Assert.True(success.IsSuccess);
        Assert.Equal(1, success.Value!.ClosedCount);
        Assert.Equal(1, success.Value.InsertedCount);
        var inserted = session2.Notifications.Single(n =>
            n.UserId == ownerId && n.ScheduleGeneration == 3
        );
        Assert.Equal(ReminderSchedule.KindPlanOverdue, inserted.Kind);
        Assert.Equal(3, Assert.Single(success.Value.EffectiveDueItems).ScheduleGeneration);
        Assert.False(dbContext2.ChangeTracker.HasChanges());
    }

    private static (
        ReminderReconciliationRepository Repo,
        ReminderReconciliationRepositoryTestSession Session,
        BrewBotDbContext DbContext
    ) CreateHarness(
        DateTimeOffset now,
        ReminderReconciliationRepository.OwnerLockPrimitives? lockPrimitives = null
    )
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(dummyConnectionString)
            .Options;
        var dbContext = new BrewBotDbContext(options);
        var session = new ReminderReconciliationRepositoryTestSession();
        var timeProvider = new FixedTimeProvider(now);
        var uow = new EfUnitOfWork(session, timeProvider);
        var primitives =
            lockPrimitives
            ?? new ReminderReconciliationRepository.OwnerLockPrimitives(
                AcquireAccountLockAsync: (_, _, _) => Task.CompletedTask,
                AcquirePlanLockAsync: (_, _, _) => Task.CompletedTask,
                AcquireSessionLockAsync: (_, _, _) => Task.CompletedTask
            );
        var repo = new ReminderReconciliationRepository(uow, dbContext, timeProvider, primitives);
        return (repo, session, dbContext);
    }

    private static void SeedPlanScope(
        ReminderReconciliationRepositoryTestSession session,
        DateTimeOffset scheduledAt,
        int repeatSeconds = 300
    )
    {
        session.Settings.Add(CreateSettings(ownerId, remindersEnabled: true, repeatSeconds));
        session.Plans.Add(CreatePlan(ownerId, planId, scheduledAt));
    }

    private static UserSettingsRow CreateSettings(
        Guid userId,
        bool remindersEnabled,
        int repeatSeconds
    ) =>
        new()
        {
            UserId = userId,
            RemindersEnabled = remindersEnabled,
            RepeatSeconds = repeatSeconds,
        };

    private static BrewPlanRow CreatePlan(Guid userId, Guid id, DateTimeOffset scheduledAt) =>
        new()
        {
            Id = id,
            UserId = userId,
            Status = "Planned",
            SchedulePrecision = "Instant",
            ScheduledAt = scheduledAt,
            ScheduleTimeZone = "UTC",
        };

    private static NotificationDeliveryRow CreateDelivery(
        Guid userId,
        string status,
        bool withLease
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            IdentityId = identityId,
            DeliveryKey = $"delivery:{Guid.NewGuid():N}",
            Kind = "CatchUp",
            Body = "Reminder summary",
            Status = status,
            NotBefore = baseNow,
            LeaseOwner = withLease ? Guid.NewGuid() : null,
            LeaseUntil = withLease ? baseNow.AddMinutes(5) : null,
            Attempts = 0,
            CreatedAt = baseNow.AddMinutes(-15),
            UpdatedAt = baseNow.AddMinutes(-15),
            ConcurrencyVersion = 1L,
        };

    private static NotificationDeliveryItemRow CreateDeliveryItem(
        Guid userId,
        Guid deliveryId,
        Guid notificationId,
        int position
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            DeliveryId = deliveryId,
            NotificationId = notificationId,
            Position = position,
            CreatedAt = baseNow.AddMinutes(-15),
        };

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
