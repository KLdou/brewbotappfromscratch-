using System.Data;
using System.Data.Common;
using System.Linq.Expressions;
using System.Text.Json;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Notifications;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class ReminderAcknowledgementWriteRepositoryTests
{
    private const string dummyConnectionString =
        "Host=localhost;Port=5432;Database=brewbot_unit_test;Username=unit_test_user;Password=dummy-non-secret-placeholder";

    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid otherOwnerId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid planId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid sessionId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid stepId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid identityId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly DateTimeOffset baseNow = new(2026, 12, 29, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task DependencyInjection_registers_reminder_acknowledgement_commands_and_repository_with_ValidateOnBuild()
    {
        var services = new ServiceCollection();
        services.AddBrewBotApplication();
        services.AddBrewBotPersistence(dummyConnectionString);
        services.AddScoped<IApplicationActorContext>(_ => new FixedActor(ownerId, true));

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        await using var scope = provider.CreateAsyncScope();

        Assert.IsType<ReminderAcknowledgementCommands>(
            scope.ServiceProvider.GetRequiredService<IReminderAcknowledgementCommands>()
        );
        Assert.IsType<ReminderAcknowledgementWriteRepository>(
            scope.ServiceProvider.GetRequiredService<IReminderAcknowledgementWriteRepository>()
        );
    }

    [Fact]
    public void Queries_translate_to_postgres_sql_and_restrict_to_owner()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(dummyConnectionString)
            .Options;
        using var dbContext = new BrewBotDbContext(options);

        var targetId = Guid.NewGuid();
        var opId = Guid.NewGuid();

        var existingOpSql = ReminderAcknowledgementWriteRepository
            .BuildExistingOperationQueryable(
                dbContext.Set<DomainOperationRow>(),
                ownerId,
                "ack-key-1"
            )
            .ToQueryString();
        Assert.Contains("domain_operation", existingOpSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", existingOpSql, StringComparison.OrdinalIgnoreCase);

        var scopeSql = ReminderAcknowledgementWriteRepository
            .BuildScopeProjectionQueryable(dbContext.Set<NotificationRow>(), ownerId, targetId)
            .ToQueryString();
        Assert.Contains("notification", scopeSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", scopeSql, StringComparison.OrdinalIgnoreCase);

        var trackedSql = ReminderAcknowledgementWriteRepository
            .BuildTrackedNotificationQueryable(dbContext.Set<NotificationRow>(), ownerId, targetId)
            .ToQueryString();
        Assert.Contains("notification", trackedSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", trackedSql, StringComparison.OrdinalIgnoreCase);

        var sentEvidenceSql = ReminderAcknowledgementWriteRepository
            .BuildHasSuccessfulSentEvidenceQueryable(
                dbContext.Set<NotificationDeliveryRow>(),
                dbContext.Set<NotificationDeliveryItemRow>(),
                ownerId,
                targetId
            )
            .ToQueryString();
        Assert.Contains(
            "notification_delivery",
            sentEvidenceSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "notification_delivery_item",
            sentEvidenceSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains("Sent", sentEvidenceSql, StringComparison.Ordinal);
        Assert.Contains("sent_at", sentEvidenceSql, StringComparison.OrdinalIgnoreCase);

        var unsentDeliveriesSql = ReminderAcknowledgementWriteRepository
            .BuildAffectedUnsentDeliveriesQueryable(
                dbContext.Set<NotificationDeliveryRow>(),
                dbContext.Set<NotificationDeliveryItemRow>(),
                ownerId,
                targetId
            )
            .ToQueryString();
        Assert.Contains("Pending", unsentDeliveriesSql, StringComparison.Ordinal);
        Assert.Contains("Retry", unsentDeliveriesSql, StringComparison.Ordinal);
        Assert.Contains("InFlight", unsentDeliveriesSql, StringComparison.Ordinal);

        var auditsSql = ReminderAcknowledgementWriteRepository
            .BuildOperationAuditsQueryable(dbContext.Set<DomainAuditRow>(), ownerId, opId)
            .ToQueryString();
        Assert.Contains("domain_audit", auditsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", auditsSql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AcknowledgeReminderAsync_commits_without_extra_savechanges_and_handles_concurrency_conflict_without_rollback_on_faulted_tx()
    {
        var store = new OfflineAckStore();
        var notification = CreateNotification(
            ownerId,
            planId,
            brewSessionId: null,
            stepId: null,
            kind: ReminderSchedule.KindPlanOverdue,
            status: ReminderNotificationStatuses.Sent,
            version: 2L
        );
        store.Notifications.Add(notification);

        var sentDelivery = CreateDelivery(ownerId, "Sent", sentAt: baseNow.AddMinutes(-5));
        store.Deliveries.Add(sentDelivery);
        store.DeliveryItems.Add(CreateDeliveryItem(ownerId, sentDelivery.Id, notification.Id, 0));

        var (service, uow) = CreateHarness(store, ownerId, baseNow);
        uow.ThrowOnCommit = new DbUpdateConcurrencyException("simulated conflict");

        var conflict = await service.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("ack-conflict-1", notification.Id, 2L)
        );

        Assert.False(conflict.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, conflict.Error!.Kind);
        Assert.Equal("ExpectedNotificationConcurrencyVersion", conflict.Error.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.Equal(1, uow.CommitCallCount);
        Assert.Equal(0, uow.RollbackCallCount);
        Assert.Empty(store.Operations);
        Assert.Empty(store.Audits);
    }

    [Fact]
    public async Task AcknowledgeReminderAsync_acknowledges_plan_reminder_with_canonical_locks_and_invalidates_pending_envelopes()
    {
        var store = new OfflineAckStore();
        var notification = CreateNotification(
            ownerId,
            planId,
            brewSessionId: null,
            stepId: null,
            kind: ReminderSchedule.KindPlanOverdue,
            status: ReminderNotificationStatuses.Sent,
            version: 2L
        );
        store.Notifications.Add(notification);

        var sentDelivery = CreateDelivery(ownerId, "Sent", sentAt: baseNow.AddMinutes(-10));
        var pendingRepeat = CreateDelivery(ownerId, "Pending", withLease: false);
        var inFlightRepeat = CreateDelivery(ownerId, "InFlight", withLease: true);
        store.Deliveries.AddRange([sentDelivery, pendingRepeat, inFlightRepeat]);
        store.DeliveryItems.AddRange([
            CreateDeliveryItem(ownerId, sentDelivery.Id, notification.Id, 0),
            CreateDeliveryItem(ownerId, pendingRepeat.Id, notification.Id, 0),
            CreateDeliveryItem(ownerId, inFlightRepeat.Id, notification.Id, 0),
        ]);

        var lockOrder = new List<string>();
        var nowWithSubMicro = baseNow.AddTicks(1234567);
        var (service, _) = CreateHarness(store, ownerId, nowWithSubMicro, lockOrder);

        var result = await service.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("ack-plan-1", notification.Id, 2L)
        );

        Assert.True(result.IsSuccess);
        Assert.Equal(notification.Id, result.Value!.NotificationId);
        Assert.Equal(ReminderNotificationStatuses.Acknowledged, result.Value.Status);
        Assert.Equal(3L, result.Value.NotificationConcurrencyVersion);
        Assert.False(result.Value.WasReplayed);
        Assert.Equal(
            SessionReminderValidation.NormalizeUtcToMicroseconds(nowWithSubMicro),
            result.Value.AcknowledgedAtUtc
        );
        Assert.Equal(result.Value.AcknowledgedAtUtc, result.Value.CommittedAt);

        Assert.Equal(["idempotency", "account", "plan"], lockOrder);

        Assert.Equal(ReminderNotificationStatuses.Acknowledged, notification.Status);
        Assert.Equal(result.Value.AcknowledgedAtUtc, notification.AcknowledgedAt);
        Assert.Equal(3L, notification.ConcurrencyVersion);

        Assert.Equal("Sent", sentDelivery.Status);
        Assert.Equal("Cancelled", pendingRepeat.Status);
        Assert.Equal("Cancelled", inFlightRepeat.Status);
        Assert.Null(inFlightRepeat.LeaseOwner);
        Assert.Null(inFlightRepeat.LeaseUntil);

        var op = Assert.Single(store.Operations);
        Assert.Equal("ReminderAcknowledgement", op.Kind);
        Assert.Equal(planId, op.TargetPlanId);
        Assert.Null(op.TargetSessionId);

        var audit = Assert.Single(store.Audits);
        Assert.Equal("Notification", audit.EntityKind);
        Assert.Equal(notification.Id, audit.EntityId);
        Assert.Equal("ReminderAcknowledgement", audit.Action);
    }

    [Fact]
    public async Task AcknowledgeReminderAsync_acknowledges_session_reminder_acquires_session_lock_and_preserves_mixed_summary_siblings()
    {
        var store = new OfflineAckStore();
        var target = CreateNotification(
            ownerId,
            planId,
            brewSessionId: sessionId,
            stepId: stepId,
            kind: "MashPh",
            status: ReminderNotificationStatuses.Sent,
            version: 4L
        );
        var sibling = CreateNotification(
            ownerId,
            planId,
            brewSessionId: sessionId,
            stepId: stepId,
            kind: "IodineTest",
            status: ReminderNotificationStatuses.Sent,
            version: 7L
        );
        store.Notifications.AddRange([target, sibling]);

        var mixedSentSummary = CreateDelivery(ownerId, "Sent", sentAt: baseNow.AddMinutes(-5));
        var mixedPendingRepeat = CreateDelivery(ownerId, "Retry", withLease: false);
        var siblingOnlyPending = CreateDelivery(ownerId, "Pending", withLease: false);
        store.Deliveries.AddRange([mixedSentSummary, mixedPendingRepeat, siblingOnlyPending]);
        store.DeliveryItems.AddRange([
            CreateDeliveryItem(ownerId, mixedSentSummary.Id, target.Id, 0),
            CreateDeliveryItem(ownerId, mixedSentSummary.Id, sibling.Id, 1),
            CreateDeliveryItem(ownerId, mixedPendingRepeat.Id, target.Id, 0),
            CreateDeliveryItem(ownerId, mixedPendingRepeat.Id, sibling.Id, 1),
            CreateDeliveryItem(ownerId, siblingOnlyPending.Id, sibling.Id, 0),
        ]);

        var lockOrder = new List<string>();
        var (service, _) = CreateHarness(store, ownerId, baseNow, lockOrder);

        var result = await service.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("ack-session-1", target.Id, 4L)
        );

        Assert.True(result.IsSuccess);
        Assert.Equal(["idempotency", "account", "plan", "session"], lockOrder);
        Assert.Equal(ReminderNotificationStatuses.Acknowledged, target.Status);
        Assert.Equal(5L, target.ConcurrencyVersion);

        // Sibling remains untouched and eligible
        Assert.Equal(ReminderNotificationStatuses.Sent, sibling.Status);
        Assert.Null(sibling.AcknowledgedAt);
        Assert.Equal(7L, sibling.ConcurrencyVersion);

        // Sent history retained, mixed unsent envelope cancelled, sibling-only envelope untouched
        Assert.Equal("Sent", mixedSentSummary.Status);
        Assert.Equal("Cancelled", mixedPendingRepeat.Status);
        Assert.Equal("Pending", siblingOnlyPending.Status);

        var op = Assert.Single(store.Operations);
        Assert.Equal(planId, op.TargetPlanId);
        Assert.Equal(sessionId, op.TargetSessionId);
    }

    [Fact]
    public async Task AcknowledgeReminderAsync_rejects_foreign_unknown_custom_pending_closed_stale_already_ack_and_unsent_evidence()
    {
        var store = new OfflineAckStore();
        var foreign = CreateNotification(
            otherOwnerId,
            planId,
            null,
            null,
            ReminderSchedule.KindPlanOverdue,
            "Sent",
            1L
        );
        var custom = CreateNotification(ownerId, planId, null, null, "Custom", "Sent", 1L);
        var pending = CreateNotification(
            ownerId,
            planId,
            null,
            null,
            ReminderSchedule.KindPlanOverdue,
            "Pending",
            1L
        );
        var cancelled = CreateNotification(
            ownerId,
            planId,
            null,
            null,
            ReminderSchedule.KindPlanOverdue,
            "Cancelled",
            1L
        );
        var alreadyAck = CreateNotification(
            ownerId,
            planId,
            null,
            null,
            ReminderSchedule.KindPlanOverdue,
            "Acknowledged",
            2L,
            acknowledgedAt: baseNow.AddMinutes(-1)
        );
        var sentWithoutEvidence = CreateNotification(
            ownerId,
            planId,
            null,
            null,
            ReminderSchedule.KindPlanOverdue,
            "Sent",
            3L
        );
        var sentWithEvidence = CreateNotification(
            ownerId,
            planId,
            null,
            null,
            ReminderSchedule.KindPlanOverdue,
            "Sent",
            5L
        );
        store.Notifications.AddRange([
            foreign,
            custom,
            pending,
            cancelled,
            alreadyAck,
            sentWithoutEvidence,
            sentWithEvidence,
        ]);

        var sentDelivery = CreateDelivery(ownerId, "Sent", sentAt: baseNow.AddMinutes(-5));
        store.Deliveries.Add(sentDelivery);
        store.DeliveryItems.AddRange([
            CreateDeliveryItem(ownerId, sentDelivery.Id, custom.Id, 0),
            CreateDeliveryItem(ownerId, sentDelivery.Id, sentWithEvidence.Id, 1),
        ]);

        var (service, _) = CreateHarness(store, ownerId, baseNow);

        var unknownRes = await service.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("k-unknown", Guid.NewGuid(), 1L)
        );
        Assert.Equal(CommandFailureKind.NotFound, unknownRes.Error!.Kind);
        Assert.Equal("NotificationId", unknownRes.Error.Field);

        var foreignRes = await service.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("k-foreign", foreign.Id, 1L)
        );
        Assert.Equal(CommandFailureKind.NotFound, foreignRes.Error!.Kind);

        var customRes = await service.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("k-custom", custom.Id, 1L)
        );
        Assert.Equal(CommandFailureKind.Conflict, customRes.Error!.Kind);
        Assert.Equal("NotificationId", customRes.Error.Field);

        var pendingRes = await service.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("k-pending", pending.Id, 1L)
        );
        Assert.Equal(CommandFailureKind.Conflict, pendingRes.Error!.Kind);

        var cancelledRes = await service.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("k-cancelled", cancelled.Id, 1L)
        );
        Assert.Equal(CommandFailureKind.Conflict, cancelledRes.Error!.Kind);

        var alreadyAckRes = await service.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("k-already", alreadyAck.Id, 2L)
        );
        Assert.Equal(CommandFailureKind.Conflict, alreadyAckRes.Error!.Kind);
        Assert.Equal("NotificationId", alreadyAckRes.Error.Field);

        var noEvidenceRes = await service.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("k-noev", sentWithoutEvidence.Id, 3L)
        );
        Assert.Equal(CommandFailureKind.Conflict, noEvidenceRes.Error!.Kind);
        Assert.Equal("NotificationId", noEvidenceRes.Error.Field);

        var staleRes = await service.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("k-stale", sentWithEvidence.Id, 4L)
        );
        Assert.Equal(CommandFailureKind.Conflict, staleRes.Error!.Kind);
        Assert.Equal("ExpectedNotificationConcurrencyVersion", staleRes.Error.Field);

        Assert.Empty(store.Operations);
        Assert.Empty(store.Audits);
    }

    [Fact]
    public async Task AcknowledgeReminderAsync_replays_stably_after_subsequent_changes_and_fails_closed_on_corrupt_evidence()
    {
        var store = new OfflineAckStore();
        var notification = CreateNotification(
            ownerId,
            planId,
            null,
            null,
            ReminderSchedule.KindPlanOverdue,
            "Sent",
            2L
        );
        store.Notifications.Add(notification);

        var sentDelivery = CreateDelivery(ownerId, "Sent", sentAt: baseNow.AddMinutes(-5));
        store.Deliveries.Add(sentDelivery);
        store.DeliveryItems.Add(CreateDeliveryItem(ownerId, sentDelivery.Id, notification.Id, 0));

        var (service, _) = CreateHarness(store, ownerId, baseNow);

        var first = await service.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("ack-replay-1", notification.Id, 2L)
        );
        Assert.True(first.IsSuccess);

        // Subsequent mutation to notification should not affect replay
        notification.Status = "Cancelled";
        notification.ConcurrencyVersion = 99L;

        var replayed = await service.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("ack-replay-1", notification.Id, 2L)
        );
        Assert.True(replayed.IsSuccess);
        Assert.True(replayed.Value!.WasReplayed);
        Assert.Equal(first.Value!.NotificationId, replayed.Value.NotificationId);
        Assert.Equal(first.Value.Status, replayed.Value.Status);
        Assert.Equal(first.Value.AcknowledgedAtUtc, replayed.Value.AcknowledgedAtUtc);
        Assert.Equal(
            first.Value.NotificationConcurrencyVersion,
            replayed.Value.NotificationConcurrencyVersion
        );
        Assert.Equal(first.Value.OperationId, replayed.Value.OperationId);
        Assert.Equal(first.Value.CommittedAt, replayed.Value.CommittedAt);

        // Mismatched intent on same key -> Conflict
        var mismatch = await service.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("ack-replay-1", notification.Id, 3L)
        );
        Assert.False(mismatch.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, mismatch.Error!.Kind);
        Assert.Equal("IdempotencyKey", mismatch.Error.Field);

        // Corrupt audit JSON -> InvalidData (fail closed)
        store.Audits[0].Details = JsonDocument.Parse("{\"schemaVersion\":999}");
        var corrupt = await service.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("ack-replay-1", notification.Id, 2L)
        );
        Assert.False(corrupt.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, corrupt.Error!.Kind);
        Assert.Equal("IdempotencyKey", corrupt.Error.Field);
    }

    [Fact]
    public async Task AcknowledgeReminderAsync_with_real_EfUnitOfWork_commits_replays_repeatedly_and_rolls_back_on_conflict()
    {
        var session = new ReminderAcknowledgementTestSession();
        var notification = CreateNotification(
            ownerId,
            planId,
            sessionId,
            stepId: null,
            kind: ReminderSchedule.KindWaterSalts,
            status: ReminderNotificationStatuses.Sent,
            version: 2L
        );
        notification.DeduplicationKey = $"{ReminderSchedule.KindWaterSalts}:{sessionId:D}";
        var sibling = CreateNotification(
            ownerId,
            planId,
            sessionId,
            stepId,
            kind: ReminderSchedule.KindStepDue,
            status: ReminderNotificationStatuses.Pending,
            version: 1L
        );
        sibling.DeduplicationKey = $"{ReminderSchedule.KindStepDue}:{sessionId:D}:{stepId:D}";
        session.Notifications.AddRange([notification, sibling]);

        var sentDelivery = CreateDelivery(ownerId, "Sent", sentAt: baseNow.AddMinutes(-5));
        var pendingMixed = CreateDelivery(ownerId, "InFlight", sentAt: null, withLease: true);
        var originalLeaseOwner = pendingMixed.LeaseOwner;
        session.Deliveries.AddRange([sentDelivery, pendingMixed]);
        session.DeliveryItems.AddRange([
            CreateDeliveryItem(ownerId, sentDelivery.Id, notification.Id, 0),
            CreateDeliveryItem(ownerId, pendingMixed.Id, notification.Id, 0),
            CreateDeliveryItem(ownerId, pendingMixed.Id, sibling.Id, 1),
        ]);

        var (service, _) = CreateEfHarness(session, ownerId, baseNow);

        // 1. Conflict rollback with real EfUnitOfWork: 1 flush, 1 rollback, 0 commits, no durable mutations
        session.FlushFailure = new DbUpdateConcurrencyException("simulated conflict");
        var conflict = await service.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("ack-ef-1", notification.Id, 2L)
        );
        Assert.False(conflict.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, conflict.Error!.Kind);
        Assert.Equal("ExpectedNotificationConcurrencyVersion", conflict.Error.Field);
        Assert.Equal(1, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Equal("Sent", session.Notifications[0].Status);
        Assert.Null(session.Notifications[0].AcknowledgedAt);
        Assert.Equal(2L, session.Notifications[0].ConcurrencyVersion);
        Assert.Equal("InFlight", session.Deliveries[1].Status);
        Assert.Equal(originalLeaseOwner, session.Deliveries[1].LeaseOwner);
        Assert.NotNull(session.Deliveries[1].LeaseUntil);
        Assert.Empty(session.Operations);
        Assert.Empty(session.Audits);

        // 2. Success commit on fresh EfUnitOfWork scope: 1 additional flush, 1 commit, WaterSalts without step succeeds
        session.FlushFailure = null;
        var (retryService, _) = CreateEfHarness(session, ownerId, baseNow);
        var first = await retryService.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("ack-ef-1", notification.Id, 2L)
        );
        Assert.True(first.IsSuccess);
        Assert.False(first.Value!.WasReplayed);
        Assert.Equal(2, session.FlushCount);
        Assert.Equal(1, session.CommitCount);
        Assert.Equal("Acknowledged", session.Notifications[0].Status);
        Assert.Equal("Cancelled", session.Deliveries[1].Status);
        Assert.Null(session.Deliveries[1].LeaseOwner);
        Assert.Null(session.Deliveries[1].LeaseUntil);
        Assert.Equal("Pending", session.Notifications[1].Status);

        // Actual reconciliation excludes acknowledged notification and keeps sibling eligible
        var desired = new[]
        {
            new ReminderSchedule.Candidate(
                ownerId,
                planId,
                sessionId,
                StepId: null,
                Kind: notification.Kind,
                DeduplicationKey: notification.DeduplicationKey,
                PlannedAtUtc: notification.PlannedAt,
                BasisActualStartAtUtc: null,
                DelaySeconds: null,
                RepeatSeconds: 300
            ),
            new ReminderSchedule.Candidate(
                ownerId,
                planId,
                sessionId,
                StepId: stepId,
                Kind: sibling.Kind,
                DeduplicationKey: sibling.DeduplicationKey,
                PlannedAtUtc: sibling.PlannedAt,
                BasisActualStartAtUtc: null,
                DelaySeconds: null,
                RepeatSeconds: 300
            ),
        };
        var existing = session
            .Notifications.Select(n => new ExistingReminderNotification(
                n.Id,
                n.UserId,
                n.BrewPlanId,
                n.BrewSessionId,
                n.StepId,
                n.Kind,
                n.DeduplicationKey,
                n.PlannedAt,
                BasisActualStartAtUtc: null,
                DelaySeconds: null,
                n.ScheduleGeneration,
                n.RepeatSeconds,
                n.Status,
                n.AcknowledgedAt,
                n.ConcurrencyVersion
            ))
            .ToList();
        var decision = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(
                new ReminderReconciliationScope(ownerId, planId, sessionId),
                desired,
                existing,
                baseNow.AddMinutes(1)
            )
        );
        Assert.DoesNotContain(
            decision.EffectiveDueItems,
            i => i.NotificationId == notification.Id && i.IsDue
        );
        Assert.Contains(decision.EffectiveDueItems, i => i.NotificationId == sibling.Id && i.IsDue);

        // 3. Repeated identical replay on the same scope without replacing evidence: 0 flushes, 0 commits
        var replay1 = await retryService.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("ack-ef-1", notification.Id, 2L)
        );
        Assert.True(replay1.IsSuccess);
        Assert.True(replay1.Value!.WasReplayed);
        Assert.Equal(first.Value.OperationId, replay1.Value.OperationId);

        var replay2 = await retryService.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("ack-ef-1", notification.Id, 2L)
        );
        Assert.True(replay2.IsSuccess);
        Assert.True(replay2.Value!.WasReplayed);
        Assert.Equal(first.Value.OperationId, replay2.Value.OperationId);
        Assert.Equal(2, session.FlushCount);
        Assert.Equal(1, session.CommitCount);
    }

    [Theory]
    [InlineData("missing_invalidated_array")]
    [InlineData("malformed_guid")]
    [InlineData("empty_guid")]
    [InlineData("duplicate_guid")]
    [InlineData("mismatched_step")]
    [InlineData("shifted_timestamps")]
    public async Task AcknowledgeReminderAsync_replay_rejects_isolated_evidence_corruption(
        string corruptionCase
    )
    {
        var session = new ReminderAcknowledgementTestSession();
        var notification = CreateNotification(
            ownerId,
            planId,
            sessionId,
            stepId,
            kind: ReminderSchedule.KindStepDue,
            status: ReminderNotificationStatuses.Sent,
            version: 2L
        );
        session.Notifications.Add(notification);
        var sentDelivery = CreateDelivery(ownerId, "Sent", sentAt: baseNow.AddMinutes(-5));
        session.Deliveries.Add(sentDelivery);
        session.DeliveryItems.Add(CreateDeliveryItem(ownerId, sentDelivery.Id, notification.Id, 0));

        var (service, _) = CreateEfHarness(session, ownerId, baseNow);
        var first = await service.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("ack-corrupt-1", notification.Id, 2L)
        );
        Assert.True(first.IsSuccess);

        var raw = session.Audits[0].Details!.RootElement.GetRawText();
        var node = System.Text.Json.Nodes.JsonNode.Parse(raw)!.AsObject();
        switch (corruptionCase)
        {
            case "missing_invalidated_array":
                node.Remove("invalidatedDeliveryIds");
                break;
            case "malformed_guid":
                node["invalidatedDeliveryIds"] = new System.Text.Json.Nodes.JsonArray("not-a-guid");
                break;
            case "empty_guid":
                node["invalidatedDeliveryIds"] = new System.Text.Json.Nodes.JsonArray(
                    Guid.Empty.ToString("D")
                );
                break;
            case "duplicate_guid":
                var dup = Guid.NewGuid().ToString("D");
                node["invalidatedDeliveryIds"] = new System.Text.Json.Nodes.JsonArray(dup, dup);
                break;
            case "mismatched_step":
                node["after"]!["stepId"] = Guid.NewGuid().ToString("D");
                break;
            case "shifted_timestamps":
                var shifted = baseNow.AddSeconds(10).ToUniversalTime().ToString("O");
                node["acknowledgedAtUtc"] = shifted;
                node["after"]!["acknowledgedAtUtc"] = shifted;
                break;
        }

        session.Audits[0].Details?.Dispose();
        session.Audits[0].Details = JsonDocument.Parse(node.ToJsonString());

        var replay = await service.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("ack-corrupt-1", notification.Id, 2L)
        );
        Assert.False(replay.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, replay.Error!.Kind);
        Assert.Equal("IdempotencyKey", replay.Error.Field);
    }

    [Fact]
    public async Task AcknowledgeReminderAsync_rejects_invalid_managed_shape_and_sent_with_existing_acknowledgement()
    {
        var session = new ReminderAcknowledgementTestSession();
        var planOverdueWithSession = CreateNotification(
            ownerId,
            planId,
            sessionId,
            stepId: null,
            kind: ReminderSchedule.KindPlanOverdue,
            status: ReminderNotificationStatuses.Sent,
            version: 1L
        );
        var stepDueWithoutStep = CreateNotification(
            ownerId,
            planId,
            sessionId,
            stepId: null,
            kind: ReminderSchedule.KindStepDue,
            status: ReminderNotificationStatuses.Sent,
            version: 1L
        );
        var sentWithExistingAck = CreateNotification(
            ownerId,
            planId,
            brewSessionId: null,
            stepId: null,
            kind: ReminderSchedule.KindPlanOverdue,
            status: ReminderNotificationStatuses.Sent,
            version: 1L,
            acknowledgedAt: baseNow.AddMinutes(-2)
        );
        session.Notifications.AddRange([
            planOverdueWithSession,
            stepDueWithoutStep,
            sentWithExistingAck,
        ]);

        var sentDelivery = CreateDelivery(ownerId, "Sent", sentAt: baseNow.AddMinutes(-5));
        session.Deliveries.Add(sentDelivery);
        session.DeliveryItems.AddRange([
            CreateDeliveryItem(ownerId, sentDelivery.Id, planOverdueWithSession.Id, 0),
            CreateDeliveryItem(ownerId, sentDelivery.Id, stepDueWithoutStep.Id, 1),
            CreateDeliveryItem(ownerId, sentDelivery.Id, sentWithExistingAck.Id, 2),
        ]);

        var (service, _) = CreateEfHarness(session, ownerId, baseNow);

        var r1 = await service.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("k-shape-1", planOverdueWithSession.Id, 1L)
        );
        Assert.False(r1.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, r1.Error!.Kind);

        var r2 = await service.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("k-shape-2", stepDueWithoutStep.Id, 1L)
        );
        Assert.False(r2.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, r2.Error!.Kind);

        var r3 = await service.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("k-sent-ack", sentWithExistingAck.Id, 1L)
        );
        Assert.False(r3.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, r3.Error!.Kind);

        Assert.Empty(session.Operations);
        Assert.Empty(session.Audits);
    }

    [Fact]
    public async Task AcknowledgeReminderAsync_maps_clean_idempotency_unique_violation_to_Conflict()
    {
        var session = new ReminderAcknowledgementTestSession();
        var notification = CreateNotification(
            ownerId,
            planId,
            sessionId,
            stepId: null,
            kind: ReminderSchedule.KindWaterSalts,
            status: ReminderNotificationStatuses.Sent,
            version: 2L
        );
        session.Notifications.Add(notification);
        var sentDelivery = CreateDelivery(ownerId, "Sent", sentAt: baseNow.AddMinutes(-5));
        session.Deliveries.Add(sentDelivery);
        session.DeliveryItems.Add(CreateDeliveryItem(ownerId, sentDelivery.Id, notification.Id, 0));

        var pg = new PostgresException(
            "duplicate idempotency key",
            "ERROR",
            "ERROR",
            PostgresErrorCodes.UniqueViolation,
            constraintName: "uq_domain_operation_idempotency"
        );
        session.FlushFailure = new DbUpdateException("simulated unique conflict", pg);

        var (service, _) = CreateEfHarness(session, ownerId, baseNow);
        var result = await service.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("ack-unique-clean", notification.Id, 2L)
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, result.Error!.Kind);
        Assert.Equal("IdempotencyKey", result.Error.Field);
        Assert.Equal(1, session.RollbackCount);
        Assert.Empty(session.Operations);
    }

    [Fact]
    public async Task AcknowledgeReminderAsync_rethrows_concurrency_failure_with_attached_rollback_cleanup_cause()
    {
        var session = new ReminderAcknowledgementTestSession();
        var notification = CreateNotification(
            ownerId,
            planId,
            sessionId,
            stepId: null,
            kind: ReminderSchedule.KindWaterSalts,
            status: ReminderNotificationStatuses.Sent,
            version: 2L
        );
        session.Notifications.Add(notification);
        var sentDelivery = CreateDelivery(ownerId, "Sent", sentAt: baseNow.AddMinutes(-5));
        session.Deliveries.Add(sentDelivery);
        session.DeliveryItems.Add(CreateDeliveryItem(ownerId, sentDelivery.Id, notification.Id, 0));

        var original = new DbUpdateConcurrencyException("simulated conflict");
        var cleanup = new InvalidOperationException("simulated rollback failure");
        session.FlushFailure = original;
        session.RollbackFailure = cleanup;

        var (service, _) = CreateEfHarness(session, ownerId, baseNow);
        var thrown = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            service.AcknowledgeReminderAsync(
                new AcknowledgeReminderCommand("ack-concurrency-cleanup", notification.Id, 2L)
            )
        );

        Assert.Same(original, thrown);
        Assert.True(EfUnitOfWork.HasCleanupFailure(thrown));
        Assert.Same(cleanup, thrown.Data[EfUnitOfWork.PersistenceCleanupFailureDataKey]);
        Assert.Equal(1, session.RollbackCount);
    }

    [Fact]
    public async Task AcknowledgeReminderAsync_rethrows_unique_violation_with_attached_disposal_cleanup_cause()
    {
        var session = new ReminderAcknowledgementTestSession();
        var notification = CreateNotification(
            ownerId,
            planId,
            sessionId,
            stepId: null,
            kind: ReminderSchedule.KindWaterSalts,
            status: ReminderNotificationStatuses.Sent,
            version: 2L
        );
        session.Notifications.Add(notification);
        var sentDelivery = CreateDelivery(ownerId, "Sent", sentAt: baseNow.AddMinutes(-5));
        session.Deliveries.Add(sentDelivery);
        session.DeliveryItems.Add(CreateDeliveryItem(ownerId, sentDelivery.Id, notification.Id, 0));

        var pg = new PostgresException(
            "duplicate idempotency key",
            "ERROR",
            "ERROR",
            PostgresErrorCodes.UniqueViolation,
            constraintName: "uq_domain_operation_idempotency"
        );
        var original = new DbUpdateException("simulated unique conflict", pg);
        var cleanup = new IOException("simulated disposal failure");
        session.FlushFailure = original;
        session.DisposeTransactionFailure = cleanup;

        var (service, _) = CreateEfHarness(session, ownerId, baseNow);
        var thrown = await Assert.ThrowsAsync<DbUpdateException>(() =>
            service.AcknowledgeReminderAsync(
                new AcknowledgeReminderCommand("ack-unique-cleanup", notification.Id, 2L)
            )
        );

        Assert.Same(original, thrown);
        Assert.True(EfUnitOfWork.HasCleanupFailure(thrown));
        Assert.Same(cleanup, thrown.Data[EfUnitOfWork.PersistenceCleanupFailureDataKey]);
        Assert.Equal(1, session.RollbackCount);
    }

    private static (
        ReminderAcknowledgementCommands Service,
        EfUnitOfWork UnitOfWork
    ) CreateEfHarness(
        ReminderAcknowledgementTestSession session,
        Guid actorUserId,
        DateTimeOffset now
    )
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(dummyConnectionString)
            .Options;
        var dbContext = new BrewBotDbContext(options);
        var clock = new FixedTimeProvider(now);
        var uow = new EfUnitOfWork(session, clock);
        var primitives = new ReminderAcknowledgementWriteRepository.LockPrimitives(
            AcquireIdempotencyLockAsync: (_, _, _, _) => Task.CompletedTask,
            AcquireAccountLockAsync: (_, _, _) => Task.CompletedTask,
            AcquirePlanLockAsync: (_, _, _) => Task.CompletedTask,
            AcquireSessionLockAsync: (_, _, _) => Task.CompletedTask
        );
        var repo = new ReminderAcknowledgementWriteRepository(uow, dbContext, clock, primitives);
        var service = new ReminderAcknowledgementCommands(
            new CommandAccessService(new FixedActor(actorUserId, canMutateDomain: true)),
            repo
        );
        return (service, uow);
    }

    private static (
        ReminderAcknowledgementCommands Service,
        OfflineAckUnitOfWork UnitOfWork
    ) CreateHarness(
        OfflineAckStore store,
        Guid actorUserId,
        DateTimeOffset now,
        List<string>? lockOrder = null
    )
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(dummyConnectionString)
            .Options;
        var dbContext = new BrewBotDbContext(options);
        var uow = new OfflineAckUnitOfWork(store);
        var primitives = new ReminderAcknowledgementWriteRepository.LockPrimitives(
            AcquireIdempotencyLockAsync: (_, _, _, _) =>
            {
                lockOrder?.Add("idempotency");
                return Task.CompletedTask;
            },
            AcquireAccountLockAsync: (_, _, _) =>
            {
                lockOrder?.Add("account");
                return Task.CompletedTask;
            },
            AcquirePlanLockAsync: (_, _, _) =>
            {
                lockOrder?.Add("plan");
                return Task.CompletedTask;
            },
            AcquireSessionLockAsync: (_, _, _) =>
            {
                lockOrder?.Add("session");
                return Task.CompletedTask;
            }
        );
        var repo = new ReminderAcknowledgementWriteRepository(
            uow,
            dbContext,
            new FixedTimeProvider(now),
            primitives
        );
        var access = new CommandAccessService(new FixedActor(actorUserId, true));
        return (new ReminderAcknowledgementCommands(access, repo), uow);
    }

    private static NotificationRow CreateNotification(
        Guid userId,
        Guid? brewPlanId,
        Guid? brewSessionId,
        Guid? stepId,
        string kind,
        string status,
        long version,
        DateTimeOffset? acknowledgedAt = null
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            BrewPlanId = brewPlanId,
            BrewSessionId = brewSessionId,
            StepId = stepId,
            Kind = kind,
            DeduplicationKey = $"rem:{Guid.NewGuid():N}",
            PlannedAt = baseNow.AddMinutes(-15),
            ScheduleGeneration = 1,
            RepeatSeconds = 300,
            Status = status,
            AcknowledgedAt = acknowledgedAt,
            CreatedAt = baseNow.AddMinutes(-20),
            UpdatedAt = baseNow.AddMinutes(-10),
            ConcurrencyVersion = version,
        };

    private static NotificationDeliveryRow CreateDelivery(
        Guid userId,
        string status,
        DateTimeOffset? sentAt = null,
        bool withLease = false
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            IdentityId = identityId,
            DeliveryKey = $"del:{Guid.NewGuid():N}",
            Kind = "CatchUp",
            Body = "Reminder",
            Status = status,
            NotBefore = baseNow.AddMinutes(-15),
            SentAt = sentAt,
            LeaseOwner = withLease ? Guid.NewGuid() : null,
            LeaseUntil = withLease ? baseNow.AddMinutes(5) : null,
            Attempts = status == "Sent" ? 1 : 0,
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

    private sealed class FixedActor(Guid userId, bool canMutateDomain) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;
        public bool CanMutateDomain { get; } = canMutateDomain;
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class OfflineAckStore
    {
        public List<NotificationRow> Notifications { get; } = [];
        public List<NotificationDeliveryRow> Deliveries { get; } = [];
        public List<NotificationDeliveryItemRow> DeliveryItems { get; } = [];
        public List<DomainOperationRow> Operations { get; } = [];
        public List<DomainAuditRow> Audits { get; } = [];
    }

    private sealed class OfflineAckUnitOfWork(OfflineAckStore store) : IUnitOfWork
    {
        private readonly List<object> pendingAdds = [];

        public int SaveChangesCallCount { get; private set; }
        public int CommitCallCount { get; private set; }
        public int RollbackCallCount { get; private set; }
        public Exception? ThrowOnCommit { get; set; }

        public IQueryable<TEntity> GetTable<TEntity>()
            where TEntity : class
        {
            if (typeof(TEntity) == typeof(NotificationRow))
            {
                return new AsyncTestQueryable<TEntity>(store.Notifications.Cast<TEntity>());
            }

            if (typeof(TEntity) == typeof(NotificationDeliveryRow))
            {
                return new AsyncTestQueryable<TEntity>(store.Deliveries.Cast<TEntity>());
            }

            if (typeof(TEntity) == typeof(NotificationDeliveryItemRow))
            {
                return new AsyncTestQueryable<TEntity>(store.DeliveryItems.Cast<TEntity>());
            }

            if (typeof(TEntity) == typeof(DomainOperationRow))
            {
                return new AsyncTestQueryable<TEntity>(store.Operations.Cast<TEntity>());
            }

            if (typeof(TEntity) == typeof(DomainAuditRow))
            {
                return new AsyncTestQueryable<TEntity>(store.Audits.Cast<TEntity>());
            }

            return new AsyncTestQueryable<TEntity>(Array.Empty<TEntity>());
        }

        public IRepository<TEntity> GetRepository<TEntity>()
            where TEntity : class => throw new NotSupportedException();

        public void Add<TEntity>(TEntity entity)
            where TEntity : class => this.pendingAdds.Add(entity);

        public void AddRange<TEntity>(IEnumerable<TEntity> entities)
            where TEntity : class => this.pendingAdds.AddRange(entities.Cast<object>());

        public void Remove<TEntity>(TEntity entity)
            where TEntity : class { }

        public void RemoveRange<TEntity>(IEnumerable<TEntity> entities)
            where TEntity : class { }

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            this.SaveChangesCallCount++;
            FlushPending();
            return Task.CompletedTask;
        }

        public Task<TResult> ExecuteAsync<TResult>(
            Func<IUnitOfWorkScope, CancellationToken, Task<TResult>> action,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        ) => Task.FromResult<IUnitOfWorkTransaction>(new OfflineTransaction(this));

        internal void FlushPending()
        {
            foreach (var item in this.pendingAdds)
            {
                switch (item)
                {
                    case DomainOperationRow op:
                        store.Operations.Add(op);
                        break;
                    case DomainAuditRow audit:
                        store.Audits.Add(audit);
                        break;
                }
            }

            this.pendingAdds.Clear();
        }

        internal void ClearPending() => this.pendingAdds.Clear();

        private sealed class OfflineTransaction(OfflineAckUnitOfWork owner) : IUnitOfWorkTransaction
        {
            public Task CommitAsync(CancellationToken cancellationToken = default)
            {
                owner.CommitCallCount++;
                if (owner.ThrowOnCommit is not null)
                {
                    owner.ClearPending();
                    throw owner.ThrowOnCommit;
                }

                owner.FlushPending();
                return Task.CompletedTask;
            }

            public Task RollbackCleanAsync(CancellationToken cancellationToken = default)
            {
                owner.RollbackCallCount++;
                owner.ClearPending();
                return Task.CompletedTask;
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class AsyncTestQueryable<T>(IEnumerable<T> items)
        : IOrderedQueryable<T>,
            IAsyncEnumerable<T>
    {
        private readonly IQueryable<T> inner = items.AsQueryable();

        public Type ElementType => typeof(T);
        public Expression Expression => this.inner.Expression;
        public IQueryProvider Provider => new AsyncTestQueryProvider(this.inner.Provider);

        public IEnumerator<T> GetEnumerator() => this.inner.GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
            this.inner.GetEnumerator();

        public IAsyncEnumerator<T> GetAsyncEnumerator(
            CancellationToken cancellationToken = default
        ) => new AsyncEnumerator(this.inner.GetEnumerator());

        private sealed class AsyncEnumerator(IEnumerator<T> inner) : IAsyncEnumerator<T>
        {
            public T Current => inner.Current;

            public ValueTask DisposeAsync()
            {
                inner.Dispose();
                return ValueTask.CompletedTask;
            }

            public ValueTask<bool> MoveNextAsync() => ValueTask.FromResult(inner.MoveNext());
        }

        private sealed class AsyncTestQueryProvider(IQueryProvider inner) : IAsyncQueryProvider
        {
            public IQueryable CreateQuery(Expression expression) => inner.CreateQuery(expression);

            public IQueryable<TElement> CreateQuery<TElement>(Expression expression) =>
                new AsyncTestQueryable<TElement>(inner.CreateQuery<TElement>(expression));

            public object? Execute(Expression expression) => inner.Execute(expression);

            public TResult Execute<TResult>(Expression expression) =>
                inner.Execute<TResult>(expression);

            public TResult ExecuteAsync<TResult>(
                Expression expression,
                CancellationToken cancellationToken = default
            )
            {
                var resultType = typeof(TResult).GetGenericArguments()[0];
                var executionResult = typeof(IQueryProvider)
                    .GetMethod(nameof(IQueryProvider.Execute), 1, [typeof(Expression)])!
                    .MakeGenericMethod(resultType)
                    .Invoke(inner, [expression]);

                return (TResult)
                    typeof(Task)
                        .GetMethod(nameof(Task.FromResult))!
                        .MakeGenericMethod(resultType)
                        .Invoke(null, [executionResult])!;
            }
        }
    }
}
