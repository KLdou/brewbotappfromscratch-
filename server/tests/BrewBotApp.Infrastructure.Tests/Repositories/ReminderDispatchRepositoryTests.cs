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

public sealed class ReminderDispatchRepositoryTests
{
    private const string dummyConnectionString =
        "Host=localhost;Port=5432;Database=brewbot_unit_test;Username=unit_test_user;Password=dummy-non-secret-placeholder";

    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid otherOwnerId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid planId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid otherPlanId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid identityId = Guid.Parse("99999999-9999-9999-9999-999999999999");
    private static readonly Guid otherIdentityId = Guid.Parse(
        "88888888-8888-8888-8888-888888888888"
    );
    private static readonly Guid workerId1 = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid workerId2 = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly DateTimeOffset baseNow = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AddBrewBotPersistence_registers_IReminderDispatchRepository_as_scoped()
    {
        var services = new ServiceCollection();
        services.AddBrewBotPersistence(dummyConnectionString);
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();

        var repo = scope.ServiceProvider.GetService<IReminderDispatchRepository>();
        Assert.NotNull(repo);
        Assert.IsType<ReminderDispatchRepository>(repo);
    }

    [Fact]
    public async Task TryClaimAsync_rejects_empty_ids_and_nonpositive_or_overflowing_lease()
    {
        var (repo, session, _) = CreateHarness(baseNow);
        SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.TryClaimAsync(
                new ReminderReconciliationScope(Guid.Empty, planId, null),
                workerId1,
                TimeSpan.FromMinutes(1)
            )
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, Guid.Empty, null),
                workerId1,
                TimeSpan.FromMinutes(1)
            )
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, Guid.Empty),
                workerId1,
                TimeSpan.FromMinutes(1)
            )
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                Guid.Empty,
                TimeSpan.FromMinutes(1)
            )
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                workerId1,
                TimeSpan.Zero
            )
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                workerId1,
                TimeSpan.FromSeconds(-1)
            )
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                workerId1,
                TimeSpan.MaxValue
            )
        );
    }

    [Fact]
    public async Task TryClaimAsync_acquires_owner_locks_before_reading_clock_and_claims_new_overdue_plan_delivery()
    {
        var events = new List<string>();
        var clock = new CallbackTimeProvider(baseNow.AddTicks(9), () => events.Add("clock"));
        var (repo, session, dbContext) = CreateHarness(
            clock,
            new ReminderReconciliationRepository.OwnerLockPrimitives(
                AcquireAccountLockAsync: (_, _, _) =>
                {
                    events.Add("account");
                    return Task.CompletedTask;
                },
                AcquirePlanLockAsync: (_, _, _) =>
                {
                    events.Add("plan");
                    return Task.CompletedTask;
                },
                AcquireSessionLockAsync: (_, _, _) =>
                {
                    events.Add("session");
                    return Task.CompletedTask;
                }
            )
        );
        SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-15));

        var result = await repo.TryClaimAsync(
            new ReminderReconciliationScope(ownerId, planId, null),
            workerId1,
            TimeSpan.FromMinutes(5)
        );

        Assert.Equal(ReminderDispatchClaimStatus.Claimed, result.Status);
        Assert.NotNull(result.Claim);
        Assert.Equal(["account", "plan", "session", "clock"], events);
        Assert.Equal(baseNow, result.Claim.ClaimedAtUtc);
        Assert.Equal(baseNow.AddMinutes(5), result.Claim.LeaseUntilUtc);
        Assert.Equal(workerId1, result.Claim.LeaseOwner);
        Assert.Equal(1L, result.Claim.ConcurrencyVersion);
        Assert.Equal(1, result.Claim.Attempts);
        Assert.Equal(ReminderDispatchDeliveryKinds.CatchUp, result.Claim.DeliveryKind);
        Assert.Contains("перенос или отмену плана", result.Claim.Body, StringComparison.Ordinal);
        Assert.Single(result.Claim.NotificationIds);
        Assert.Equal(1, session.FlushCount);
        Assert.Equal(1, session.CommitCount);
        Assert.Single(session.Deliveries);
        Assert.Single(session.DeliveryItems);
        Assert.Equal(0, session.DeliveryItems[0].Position);
        Assert.False(dbContext.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task TryClaimAsync_rejects_unavailable_or_denied_recipient_and_ignores_ChangedByUserId()
    {
        var (repo, session, _) = CreateHarness(baseNow);
        SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));
        session.TelegramAccess.Clear();
        session.TelegramAccess.Add(
            new TelegramAccessRow
            {
                Id = Guid.NewGuid(),
                TelegramUserId = 999999L,
                Allowed = true,
                ChangedByUserId = ownerId,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
                ConcurrencyVersion = 1L,
            }
        );

        var result = await repo.TryClaimAsync(
            new ReminderReconciliationScope(ownerId, planId, null),
            workerId1,
            TimeSpan.FromMinutes(2)
        );

        Assert.Equal(ReminderDispatchClaimStatus.UnavailableRecipient, result.Status);
        Assert.Null(result.Claim);
        Assert.Empty(session.Deliveries);
        Assert.Equal(1, session.CommitCount); // reconciliation insert was persisted
    }

    [Fact]
    public async Task TryClaimAsync_does_not_overlap_active_InFlight_lease_or_bypass_Retry_NotBefore()
    {
        var (repo, session, _) = CreateHarness(baseNow);
        SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));

        var first = await repo.TryClaimAsync(
            new ReminderReconciliationScope(ownerId, planId, null),
            workerId1,
            TimeSpan.FromMinutes(5)
        );
        Assert.Equal(ReminderDispatchClaimStatus.Claimed, first.Status);

        var second = await repo.TryClaimAsync(
            new ReminderReconciliationScope(ownerId, planId, null),
            workerId2,
            TimeSpan.FromMinutes(5)
        );
        Assert.Equal(ReminderDispatchClaimStatus.None, second.Status);
        Assert.Single(session.Deliveries);

        // Transition to Retry with future NotBefore
        session.Deliveries[0].Status = ReminderDispatchDeliveryStatuses.Retry;
        session.Deliveries[0].LeaseOwner = null;
        session.Deliveries[0].LeaseUntil = null;
        session.Deliveries[0].NotBefore = baseNow.AddMinutes(3);

        var third = await repo.TryClaimAsync(
            new ReminderReconciliationScope(ownerId, planId, null),
            workerId2,
            TimeSpan.FromMinutes(5)
        );
        Assert.Equal(ReminderDispatchClaimStatus.None, third.Status);
    }

    [Fact]
    public async Task TryClaimAsync_reclaims_expired_lease_with_same_delivery_and_new_version_even_when_worker_reused()
    {
        var currentNow = baseNow;
        var clock = new CallbackTimeProvider(() => currentNow);
        var (repo, session, _) = CreateHarness(clock);
        SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));

        var first = await repo.TryClaimAsync(
            new ReminderReconciliationScope(ownerId, planId, null),
            workerId1,
            TimeSpan.FromMinutes(2)
        );
        Assert.Equal(ReminderDispatchClaimStatus.Claimed, first.Status);

        currentNow = baseNow.AddMinutes(3);
        var reclaimed = await repo.TryClaimAsync(
            new ReminderReconciliationScope(ownerId, planId, null),
            workerId1,
            TimeSpan.FromMinutes(2)
        );

        Assert.Equal(ReminderDispatchClaimStatus.Claimed, reclaimed.Status);
        Assert.NotNull(reclaimed.Claim);
        Assert.Equal(first.Claim!.DeliveryId, reclaimed.Claim.DeliveryId);
        Assert.Equal(first.Claim.DeliveryKey, reclaimed.Claim.DeliveryKey);
        Assert.Equal(first.Claim.Body, reclaimed.Claim.Body);
        Assert.Equal(first.Claim.NotificationIds, reclaimed.Claim.NotificationIds);
        Assert.Equal(2, reclaimed.Claim.Attempts);
        Assert.Equal(2L, reclaimed.Claim.ConcurrencyVersion);
    }

    [Fact]
    public async Task TryClaimAsync_never_reuses_lease_for_another_identity()
    {
        var (repo, session, _) = CreateHarness(baseNow);
        SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));
        var first = await repo.TryClaimAsync(
            new ReminderReconciliationScope(ownerId, planId, null),
            workerId1,
            TimeSpan.FromMinutes(1)
        );
        Assert.Equal(ReminderDispatchClaimStatus.Claimed, first.Status);

        session.Deliveries[0].IdentityId = otherIdentityId;
        session.Deliveries[0].LeaseUntil = baseNow.AddSeconds(-1);

        var second = await repo.TryClaimAsync(
            new ReminderReconciliationScope(ownerId, planId, null),
            workerId2,
            TimeSpan.FromMinutes(1)
        );
        Assert.Equal(ReminderDispatchClaimStatus.InvalidData, second.Status);
        Assert.Equal("IdentityId", second.Field);
    }

    [Fact]
    public async Task TryClaimAsync_maps_reconciliation_invalid_data_at_long_MaxValue_without_writes()
    {
        var (repo, session, _) = CreateHarness(baseNow);
        SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));
        session.Notifications.Add(
            new NotificationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                BrewSessionId = null,
                Kind = ReminderSchedule.KindPlanOverdue,
                DeduplicationKey = "stale-max-version",
                PlannedAt = baseNow.AddHours(-1),
                ScheduleGeneration = 1,
                RepeatSeconds = 300,
                Status = ReminderNotificationStatuses.Pending,
                CreatedAt = baseNow.AddHours(-1),
                UpdatedAt = baseNow.AddHours(-1),
                ConcurrencyVersion = long.MaxValue,
            }
        );

        var result = await repo.TryClaimAsync(
            new ReminderReconciliationScope(ownerId, planId, null),
            workerId1,
            TimeSpan.FromMinutes(2)
        );

        Assert.Equal(ReminderDispatchClaimStatus.InvalidData, result.Status);
        Assert.Empty(session.Deliveries);
        Assert.Equal(0, session.CommitCount);
    }

    [Fact]
    public async Task TryClaimAsync_maps_concurrency_conflict_and_clears_tracker()
    {
        var (repo, session, dbContext) = CreateHarness(baseNow);
        SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));
        session.FlushFailure = new DbUpdateConcurrencyException("simulated");

        var result = await repo.TryClaimAsync(
            new ReminderReconciliationScope(ownerId, planId, null),
            workerId1,
            TimeSpan.FromMinutes(2)
        );

        Assert.Equal(ReminderDispatchClaimStatus.Conflict, result.Status);
        Assert.Equal("ConcurrencyVersion", result.Field);
        Assert.False(dbContext.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task TryClaimAsync_maps_clean_unique_violation_to_Conflict_and_clears_tracker()
    {
        var (repo, session, dbContext) = CreateHarness(baseNow);
        SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));
        var pg = new PostgresException(
            "duplicate delivery key",
            "ERROR",
            "ERROR",
            PostgresErrorCodes.UniqueViolation,
            constraintName: "uq_notification_delivery_key"
        );
        session.FlushFailure = new DbUpdateException("simulated unique conflict", pg);

        var result = await repo.TryClaimAsync(
            new ReminderReconciliationScope(ownerId, planId, null),
            workerId1,
            TimeSpan.FromMinutes(2)
        );

        Assert.Equal(ReminderDispatchClaimStatus.Conflict, result.Status);
        Assert.Equal("DeliveryKey", result.Field);
        Assert.Equal(1, session.RollbackCount);
        Assert.False(dbContext.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task TryClaimAsync_rethrows_concurrency_failure_with_attached_rollback_cleanup_cause()
    {
        var (repo, session, dbContext) = CreateHarness(baseNow);
        SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));
        var original = new DbUpdateConcurrencyException("simulated conflict");
        var cleanup = new InvalidOperationException("simulated rollback failure");
        session.FlushFailure = original;
        session.RollbackFailure = cleanup;

        var thrown = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                workerId1,
                TimeSpan.FromMinutes(2)
            )
        );

        Assert.Same(original, thrown);
        Assert.True(EfUnitOfWork.HasCleanupFailure(thrown));
        Assert.Same(cleanup, thrown.Data[EfUnitOfWork.PersistenceCleanupFailureDataKey]);
        Assert.Equal(1, session.RollbackCount);
        Assert.False(dbContext.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task TryClaimAsync_rethrows_unique_violation_with_attached_disposal_cleanup_cause()
    {
        var (repo, session, dbContext) = CreateHarness(baseNow);
        SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));
        var pg = new PostgresException(
            "duplicate delivery key",
            "ERROR",
            "ERROR",
            PostgresErrorCodes.UniqueViolation,
            constraintName: "uq_notification_delivery_key"
        );
        var original = new DbUpdateException("simulated unique conflict", pg);
        var cleanup = new IOException("simulated disposal failure");
        session.FlushFailure = original;
        session.DisposeTransactionFailure = cleanup;

        var thrown = await Assert.ThrowsAsync<DbUpdateException>(() =>
            repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                workerId1,
                TimeSpan.FromMinutes(2)
            )
        );

        Assert.Same(original, thrown);
        Assert.True(EfUnitOfWork.HasCleanupFailure(thrown));
        Assert.Same(cleanup, thrown.Data[EfUnitOfWork.PersistenceCleanupFailureDataKey]);
        Assert.Equal(1, session.RollbackCount);
        Assert.False(dbContext.ChangeTracker.HasChanges());
    }

    [Fact]
    public void Queries_translate_to_postgres_sql_and_are_owner_filtered()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(dummyConnectionString)
            .Options;
        using var dbContext = new BrewBotDbContext(options);

        var recipientSql = ReminderDispatchRecipientStore
            .BuildRecipientQueryable(
                dbContext.Set<AppUserRow>(),
                dbContext.Set<UserIdentityRow>(),
                ownerId
            )
            .ToQueryString();
        Assert.Contains("app_user", recipientSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_identity", recipientSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Telegram", recipientSql, StringComparison.Ordinal);

        var allowlistSql = ReminderDispatchRecipientStore
            .BuildTelegramAllowlistQueryable(dbContext.Set<TelegramAccessRow>(), 123456789L)
            .ToQueryString();
        Assert.Contains("telegram_access", allowlistSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(
            "changed_by_user_id",
            allowlistSql,
            StringComparison.OrdinalIgnoreCase
        );

        var ids = new[] { Guid.NewGuid() };
        var deliveriesSql = ReminderDispatchRepository
            .BuildCandidateUnsentDeliveriesQueryable(
                dbContext.Set<NotificationDeliveryRow>(),
                dbContext.Set<NotificationDeliveryItemRow>(),
                ownerId,
                ids
            )
            .ToQueryString();
        Assert.Contains("notification_delivery", deliveriesSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", deliveriesSql, StringComparison.OrdinalIgnoreCase);

        var itemsSql = ReminderDispatchRepository
            .BuildDeliveryItemsWithScopeQueryable(
                dbContext.Set<NotificationDeliveryItemRow>(),
                dbContext.Set<NotificationRow>(),
                ownerId,
                ids
            )
            .ToQueryString();
        Assert.Contains("notification_delivery_item", itemsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("notification", itemsSql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TryClaimAsync_persists_retirements_when_disabled_and_returns_None()
    {
        var (repo, session, _) = CreateHarness(baseNow);
        SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));

        var initial = await repo.TryClaimAsync(
            new ReminderReconciliationScope(ownerId, planId, null),
            workerId1,
            TimeSpan.FromMinutes(2)
        );
        Assert.Equal(ReminderDispatchClaimStatus.Claimed, initial.Status);

        session.Settings[0].RemindersEnabled = false;

        var result = await repo.TryClaimAsync(
            new ReminderReconciliationScope(ownerId, planId, null),
            workerId2,
            TimeSpan.FromMinutes(2)
        );

        Assert.Equal(ReminderDispatchClaimStatus.None, result.Status);
        Assert.Equal(ReminderNotificationStatuses.Cancelled, session.Notifications[0].Status);
        Assert.Equal(ReminderDispatchDeliveryStatuses.Cancelled, session.Deliveries[0].Status);
        Assert.Equal(2, session.CommitCount);
    }

    [Fact]
    public async Task TryClaimAsync_rejects_malformed_cross_scope_delivery_items_without_partial_claim()
    {
        var (repo, session, _) = CreateHarness(baseNow);
        SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));

        var first = await repo.TryClaimAsync(
            new ReminderReconciliationScope(ownerId, planId, null),
            workerId1,
            TimeSpan.FromMinutes(1)
        );
        Assert.Equal(ReminderDispatchClaimStatus.Claimed, first.Status);

        var foreignNotifId = Guid.NewGuid();
        session.Notifications.Add(
            new NotificationRow
            {
                Id = foreignNotifId,
                UserId = ownerId,
                BrewPlanId = otherPlanId,
                BrewSessionId = null,
                Kind = ReminderSchedule.KindPlanOverdue,
                DeduplicationKey = "other-plan",
                PlannedAt = baseNow.AddMinutes(-10),
                ScheduleGeneration = 1,
                RepeatSeconds = 300,
                Status = ReminderNotificationStatuses.Pending,
                CreatedAt = baseNow.AddMinutes(-10),
                UpdatedAt = baseNow.AddMinutes(-10),
                ConcurrencyVersion = 1L,
            }
        );
        session.DeliveryItems.Add(
            new NotificationDeliveryItemRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                DeliveryId = first.Claim!.DeliveryId,
                NotificationId = foreignNotifId,
                Position = 1,
                CreatedAt = baseNow,
            }
        );
        session.Deliveries[0].LeaseUntil = baseNow.AddSeconds(-1);

        var second = await repo.TryClaimAsync(
            new ReminderReconciliationScope(ownerId, planId, null),
            workerId2,
            TimeSpan.FromMinutes(1)
        );

        Assert.Equal(ReminderDispatchClaimStatus.InvalidData, second.Status);
        Assert.Equal("DeliveryItems", second.Field);
    }

    [Fact]
    public async Task TryClaimAsync_rejects_mismatched_positive_chat_denied_archived_and_invalid_external_id_without_claim()
    {
        // 1. Mismatched positive chat id
        {
            var (repo, session, _) = CreateHarness(baseNow);
            SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));
            session.Identities[0].TelegramChatId = 987654321L;

            var result = await repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                workerId1,
                TimeSpan.FromMinutes(2)
            );

            Assert.Equal(ReminderDispatchClaimStatus.UnavailableRecipient, result.Status);
            Assert.Equal("TelegramChatId", result.Field);
            Assert.Empty(session.Deliveries);
        }

        // 2. Denied in TelegramAccess
        {
            var (repo, session, _) = CreateHarness(baseNow);
            SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));
            session.TelegramAccess[0].Allowed = false;

            var result = await repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                workerId1,
                TimeSpan.FromMinutes(2)
            );

            Assert.Equal(ReminderDispatchClaimStatus.UnavailableRecipient, result.Status);
            Assert.Equal("TelegramAccess", result.Field);
            Assert.Empty(session.Deliveries);
        }

        // 3. Archived user
        {
            var (repo, session, _) = CreateHarness(baseNow);
            SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));
            session.Users[0].ArchivedAt = baseNow.AddMinutes(-1);

            var result = await repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                workerId1,
                TimeSpan.FromMinutes(2)
            );

            Assert.Equal(ReminderDispatchClaimStatus.UnavailableRecipient, result.Status);
            Assert.Equal("AppUser", result.Field);
            Assert.Empty(session.Deliveries);
        }

        // 4. Archived identity
        {
            var (repo, session, _) = CreateHarness(baseNow);
            SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));
            session.Identities[0].ArchivedAt = baseNow.AddMinutes(-1);

            var result = await repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                workerId1,
                TimeSpan.FromMinutes(2)
            );

            Assert.Equal(ReminderDispatchClaimStatus.UnavailableRecipient, result.Status);
            Assert.Equal("UserIdentity", result.Field);
            Assert.Empty(session.Deliveries);
        }

        // 5. Invalid ExternalUserId (leading zero)
        {
            var (repo, session, _) = CreateHarness(baseNow);
            SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));
            session.Identities[0].ExternalUserId = "0123456789";

            var result = await repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                workerId1,
                TimeSpan.FromMinutes(2)
            );

            Assert.Equal(ReminderDispatchClaimStatus.UnavailableRecipient, result.Status);
            Assert.Equal("ExternalUserId", result.Field);
            Assert.Empty(session.Deliveries);
        }
    }

    [Fact]
    public async Task TryClaimAsync_rejects_sub_microsecond_lease_before_transaction_and_allows_ten_ticks()
    {
        var (repo, session, _) = CreateHarness(baseNow);
        SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                workerId1,
                TimeSpan.FromTicks(1)
            )
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                workerId1,
                TimeSpan.FromTicks(9)
            )
        );
        Assert.Equal(0, session.BeginCount);

        var claimed = await repo.TryClaimAsync(
            new ReminderReconciliationScope(ownerId, planId, null),
            workerId1,
            TimeSpan.FromTicks(10)
        );

        Assert.Equal(ReminderDispatchClaimStatus.Claimed, claimed.Status);
        Assert.NotNull(claimed.Claim);
        Assert.Equal(baseNow.AddTicks(10), claimed.Claim.LeaseUntilUtc);
        Assert.True(claimed.Claim.LeaseUntilUtc > claimed.Claim.ClaimedAtUtc);
    }

    [Fact]
    public async Task TryClaimAsync_rejects_reclaim_when_envelope_contains_member_outside_dueIds_without_mutation()
    {
        // Case A: Sent notification not due yet
        {
            var (repo, session, _) = CreateHarness(baseNow);
            SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));

            var first = await repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                workerId1,
                TimeSpan.FromMinutes(1)
            );
            Assert.Equal(ReminderDispatchClaimStatus.Claimed, first.Status);

            var notDueSentId = Guid.NewGuid();
            session.Notifications.Add(
                new NotificationRow
                {
                    Id = notDueSentId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    BrewSessionId = null,
                    Kind = "Custom",
                    DeduplicationKey = "sent-not-due",
                    PlannedAt = baseNow.AddMinutes(30),
                    ScheduleGeneration = 1,
                    RepeatSeconds = 300,
                    Status = ReminderNotificationStatuses.Sent,
                    CreatedAt = baseNow.AddMinutes(-20),
                    UpdatedAt = baseNow.AddSeconds(-30),
                    ConcurrencyVersion = 1L,
                }
            );
            session.DeliveryItems.Add(
                new NotificationDeliveryItemRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    DeliveryId = first.Claim!.DeliveryId,
                    NotificationId = notDueSentId,
                    Position = 1,
                    CreatedAt = baseNow,
                }
            );
            session.Deliveries[0].LeaseUntil = baseNow.AddSeconds(-1);
            var commitsBefore = session.CommitCount;
            var attemptsBefore = session.Deliveries[0].Attempts;

            var second = await repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                workerId2,
                TimeSpan.FromMinutes(1)
            );

            Assert.Equal(ReminderDispatchClaimStatus.InvalidData, second.Status);
            Assert.Equal("DeliveryItems", second.Field);
            Assert.Equal(commitsBefore, session.CommitCount);
            Assert.Equal(attemptsBefore, session.Deliveries[0].Attempts);
        }

        // Case B: Unrelated future Custom notification
        {
            var (repo, session, _) = CreateHarness(baseNow);
            SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));

            var first = await repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                workerId1,
                TimeSpan.FromMinutes(1)
            );
            Assert.Equal(ReminderDispatchClaimStatus.Claimed, first.Status);

            var customId = Guid.NewGuid();
            session.Notifications.Add(
                new NotificationRow
                {
                    Id = customId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    BrewSessionId = null,
                    Kind = "Custom",
                    DeduplicationKey = "custom-future",
                    PlannedAt = baseNow.AddMinutes(30),
                    ScheduleGeneration = 1,
                    RepeatSeconds = null,
                    Status = ReminderNotificationStatuses.Pending,
                    CreatedAt = baseNow.AddMinutes(-5),
                    UpdatedAt = baseNow.AddMinutes(-5),
                    ConcurrencyVersion = 1L,
                }
            );
            session.DeliveryItems.Add(
                new NotificationDeliveryItemRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    DeliveryId = first.Claim!.DeliveryId,
                    NotificationId = customId,
                    Position = 1,
                    CreatedAt = baseNow,
                }
            );
            session.Deliveries[0].LeaseUntil = baseNow.AddSeconds(-1);
            var commitsBefore = session.CommitCount;

            var second = await repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                workerId2,
                TimeSpan.FromMinutes(1)
            );

            Assert.Equal(ReminderDispatchClaimStatus.InvalidData, second.Status);
            Assert.Equal("DeliveryItems", second.Field);
            Assert.Equal(commitsBefore, session.CommitCount);
        }
    }

    [Fact]
    public async Task TryClaimAsync_rejects_malformed_duplicate_ids_noncontiguous_positions_and_overlapping_candidates_without_mutation()
    {
        // Case A: Duplicate NotificationId in one delivery
        {
            var (repo, session, _) = CreateHarness(baseNow);
            SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));
            var first = await repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                workerId1,
                TimeSpan.FromMinutes(1)
            );
            Assert.Equal(ReminderDispatchClaimStatus.Claimed, first.Status);

            session.DeliveryItems.Add(
                new NotificationDeliveryItemRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    DeliveryId = first.Claim!.DeliveryId,
                    NotificationId = first.Claim.NotificationIds[0],
                    Position = 1,
                    CreatedAt = baseNow,
                }
            );
            session.Deliveries[0].LeaseUntil = baseNow.AddSeconds(-1);
            var commitsBefore = session.CommitCount;

            var second = await repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                workerId2,
                TimeSpan.FromMinutes(1)
            );

            Assert.Equal(ReminderDispatchClaimStatus.InvalidData, second.Status);
            Assert.Equal("DeliveryItems", second.Field);
            Assert.Equal(commitsBefore, session.CommitCount);
        }

        // Case B: Noncontiguous positions (starts at 1 instead of 0)
        {
            var (repo, session, _) = CreateHarness(baseNow);
            SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));
            var first = await repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                workerId1,
                TimeSpan.FromMinutes(1)
            );
            Assert.Equal(ReminderDispatchClaimStatus.Claimed, first.Status);

            session.DeliveryItems[0].Position = 1;
            session.Deliveries[0].LeaseUntil = baseNow.AddSeconds(-1);
            var commitsBefore = session.CommitCount;

            var second = await repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                workerId2,
                TimeSpan.FromMinutes(1)
            );

            Assert.Equal(ReminderDispatchClaimStatus.InvalidData, second.Status);
            Assert.Equal("DeliveryItems", second.Field);
            Assert.Equal(commitsBefore, session.CommitCount);
        }

        // Case C: Overlapping candidate envelopes for the same due member
        {
            var (repo, session, _) = CreateHarness(baseNow);
            SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddMinutes(-10));
            var first = await repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                workerId1,
                TimeSpan.FromMinutes(1)
            );
            Assert.Equal(ReminderDispatchClaimStatus.Claimed, first.Status);

            var secondDeliveryId = Guid.NewGuid();
            session.Deliveries.Add(
                new NotificationDeliveryRow
                {
                    Id = secondDeliveryId,
                    UserId = ownerId,
                    IdentityId = identityId,
                    DeliveryKey = $"reminder:{secondDeliveryId:N}",
                    Kind = ReminderDispatchDeliveryKinds.CatchUp,
                    Body = "duplicate envelope",
                    Status = ReminderDispatchDeliveryStatuses.Retry,
                    NotBefore = baseNow.AddSeconds(-5),
                    Attempts = 1,
                    CreatedAt = baseNow.AddSeconds(1),
                    UpdatedAt = baseNow.AddSeconds(1),
                    ConcurrencyVersion = 1L,
                }
            );
            session.DeliveryItems.Add(
                new NotificationDeliveryItemRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    DeliveryId = secondDeliveryId,
                    NotificationId = first.Claim!.NotificationIds[0],
                    Position = 0,
                    CreatedAt = baseNow.AddSeconds(1),
                }
            );
            session.Deliveries[0].LeaseUntil = baseNow.AddSeconds(-1);
            var commitsBefore = session.CommitCount;

            var second = await repo.TryClaimAsync(
                new ReminderReconciliationScope(ownerId, planId, null),
                workerId2,
                TimeSpan.FromMinutes(1)
            );

            Assert.Equal(ReminderDispatchClaimStatus.InvalidData, second.Status);
            Assert.Equal("DeliveryItems", second.Field);
            Assert.Equal(commitsBefore, session.CommitCount);
        }
    }

    [Fact]
    public async Task TryClaimAsync_claims_multi_member_session_reclaims_at_expiry_and_handles_staged_cancellation_keeping_remaining_due_member()
    {
        var currentNow = baseNow;
        var clock = new CallbackTimeProvider(() => currentNow);
        var (repo, session, _) = CreateHarness(clock);
        var sessionId = Guid.Parse("55555555-5555-5555-5555-555555555555");
        var step1Id = Guid.Parse("66666666-6666-6666-6666-666666666666");
        var step2Id = Guid.Parse("77777777-7777-7777-7777-777777777777");

        SeedActivePlanWithDueReminder(session, scheduledAt: baseNow.AddHours(-2));
        session.Plans[0].Status = "Started";
        session.Sessions.Add(
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                Status = "Brewing",
                StartedAt = baseNow.AddHours(-2),
                CreatedAt = baseNow.AddHours(-2),
                UpdatedAt = baseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
        session.SessionSteps.Add(
            new BrewSessionStepRow
            {
                Id = step1Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                Kind = "Timed",
                NameSnapshot = "Mash",
                Position = 1,
                Status = "Active",
                ActualStartAt = baseNow.AddMinutes(-30),
                EstimatedEndAt = baseNow.AddMinutes(-15),
                CreatedAt = baseNow.AddHours(-2),
                UpdatedAt = baseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
        session.SessionSteps.Add(
            new BrewSessionStepRow
            {
                Id = step2Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                Kind = "Timed",
                NameSnapshot = "Boil",
                Position = 2,
                Status = "Pending",
                EstimatedStartAt = baseNow.AddMinutes(-10),
                CreatedAt = baseNow.AddHours(-2),
                UpdatedAt = baseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );

        var scope = new ReminderReconciliationScope(ownerId, planId, sessionId);

        // 1. Initial multi-member claim
        var first = await repo.TryClaimAsync(scope, workerId1, TimeSpan.FromMinutes(2));
        Assert.Equal(ReminderDispatchClaimStatus.Claimed, first.Status);
        Assert.NotNull(first.Claim);
        Assert.Equal(ReminderDispatchDeliveryKinds.CatchUp, first.Claim.DeliveryKind);
        Assert.Equal(2, first.Claim.NotificationIds.Count);
        Assert.Equal(1, first.Claim.Attempts);
        Assert.Equal(1L, first.Claim.ConcurrencyVersion);

        // 2. A competing worker cannot reclaim one microsecond before the persisted expiry.
        currentNow = first.Claim.LeaseUntilUtc.AddTicks(-10);
        var early = await repo.TryClaimAsync(scope, workerId2, TimeSpan.FromMinutes(2));
        Assert.Equal(ReminderDispatchClaimStatus.None, early.Status);
        Assert.Null(early.Claim);

        // Re-claim at the exact persisted expiry.
        currentNow = first.Claim.LeaseUntilUtc;
        var reclaimed = await repo.TryClaimAsync(scope, workerId2, TimeSpan.FromMinutes(2));
        Assert.Equal(ReminderDispatchClaimStatus.Claimed, reclaimed.Status);
        Assert.NotNull(reclaimed.Claim);
        Assert.Equal(first.Claim.DeliveryId, reclaimed.Claim.DeliveryId);
        Assert.Equal(first.Claim.DeliveryKey, reclaimed.Claim.DeliveryKey);
        Assert.Equal(first.Claim.NotificationIds, reclaimed.Claim.NotificationIds);
        Assert.Equal(2, reclaimed.Claim.Attempts);
        Assert.Equal(2L, reclaimed.Claim.ConcurrencyVersion);

        // Completing the timed step retires its envelope, but the water salts check stays due.
        session.SessionSteps[0].Status = "Completed";
        session.SessionSteps[0].ActualEndAt = currentNow;
        var afterCancel = await repo.TryClaimAsync(scope, workerId2, TimeSpan.FromMinutes(2));
        Assert.Equal(ReminderDispatchClaimStatus.Claimed, afterCancel.Status);
        Assert.NotNull(afterCancel.Claim);
        Assert.NotEqual(first.Claim.DeliveryId, afterCancel.Claim.DeliveryId);
        Assert.Single(afterCancel.Claim.NotificationIds);
        Assert.Equal(
            ReminderSchedule.KindWaterSalts,
            session.Notifications.Single(n => n.Id == afterCancel.Claim.NotificationIds[0]).Kind
        );
        Assert.Contains(
            afterCancel.Claim.NotificationIds[0],
            session
                .Notifications.Where(n => n.Status == ReminderNotificationStatuses.Pending)
                .Select(n => n.Id)
        );
        Assert.Equal(ReminderDispatchDeliveryStatuses.Cancelled, session.Deliveries[0].Status);
    }

    private static (
        ReminderDispatchRepository Repo,
        ReminderDispatchRepositoryTestSession Session,
        BrewBotDbContext DbContext
    ) CreateHarness(
        DateTimeOffset now,
        ReminderReconciliationRepository.OwnerLockPrimitives? locks = null
    ) => CreateHarness(new CallbackTimeProvider(() => now), locks);

    private static (
        ReminderDispatchRepository Repo,
        ReminderDispatchRepositoryTestSession Session,
        BrewBotDbContext DbContext
    ) CreateHarness(
        TimeProvider clock,
        ReminderReconciliationRepository.OwnerLockPrimitives? locks = null
    )
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(dummyConnectionString)
            .Options;
        var dbContext = new BrewBotDbContext(options, clock);
        var session = new ReminderDispatchRepositoryTestSession();
        var unitOfWork = new EfUnitOfWork(session, clock);
        var noOpLocks =
            locks
            ?? new ReminderReconciliationRepository.OwnerLockPrimitives(
                (_, _, _) => Task.CompletedTask,
                (_, _, _) => Task.CompletedTask,
                (_, _, _) => Task.CompletedTask
            );
        var repo = new ReminderDispatchRepository(unitOfWork, dbContext, clock, noOpLocks);
        return (repo, session, dbContext);
    }

    private static void SeedActivePlanWithDueReminder(
        ReminderDispatchRepositoryTestSession session,
        DateTimeOffset scheduledAt
    )
    {
        session.Users.Add(
            new AppUserRow
            {
                Id = ownerId,
                DisplayName = "Brewer",
                IsAdmin = false,
                CreatedAt = baseNow.AddDays(-1),
                UpdatedAt = baseNow.AddDays(-1),
                ConcurrencyVersion = 1L,
                ArchivedAt = null,
            }
        );
        session.Identities.Add(
            new UserIdentityRow
            {
                Id = identityId,
                UserId = ownerId,
                Provider = "Telegram",
                ExternalUserId = "123456789",
                TelegramChatId = 123456789L,
                CreatedAt = baseNow.AddDays(-1),
                UpdatedAt = baseNow.AddDays(-1),
                ConcurrencyVersion = 1L,
                ArchivedAt = null,
            }
        );
        session.TelegramAccess.Add(
            new TelegramAccessRow
            {
                Id = Guid.NewGuid(),
                TelegramUserId = 123456789L,
                Allowed = true,
                ChangedByUserId = null,
                CreatedAt = baseNow.AddDays(-1),
                UpdatedAt = baseNow.AddDays(-1),
                ConcurrencyVersion = 1L,
            }
        );
        session.Settings.Add(
            new UserSettingsRow
            {
                UserId = ownerId,
                RemindersEnabled = true,
                RepeatSeconds = 300,
                CreatedAt = baseNow.AddDays(-1),
                UpdatedAt = baseNow.AddDays(-1),
                ConcurrencyVersion = 1L,
            }
        );
        session.Plans.Add(
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                Status = "Planned",
                SchedulePrecision = "Instant",
                ScheduledAt = scheduledAt,
                CreatedAt = baseNow.AddDays(-1),
                UpdatedAt = baseNow.AddDays(-1),
                ConcurrencyVersion = 1L,
            }
        );
    }

    private sealed class CallbackTimeProvider : TimeProvider
    {
        private readonly Func<DateTimeOffset> getNow;
        private readonly Action? onRead;

        public CallbackTimeProvider(DateTimeOffset fixedNow, Action? onRead = null)
            : this(() => fixedNow, onRead) { }

        public CallbackTimeProvider(Func<DateTimeOffset> getNow, Action? onRead = null)
        {
            this.getNow = getNow;
            this.onRead = onRead;
        }

        public override DateTimeOffset GetUtcNow()
        {
            this.onRead?.Invoke();
            return this.getNow();
        }
    }
}
