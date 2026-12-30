using System.Linq.Expressions;
using BrewBotApp.Application.Notifications;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class ReminderStoreTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid otherOwnerId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid planId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid otherPlanId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid planRevisionId = Guid.Parse(
        "55555555-5555-5555-5555-555555555555"
    );
    private static readonly Guid otherRevisionId = Guid.Parse(
        "66666666-6666-6666-6666-666666666666"
    );
    private static readonly Guid sessionId = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private static readonly Guid otherSessionId = Guid.Parse(
        "88888888-8888-8888-8888-888888888888"
    );
    private static readonly DateTimeOffset baseNow = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task LoadReconciliationDecisionAsync_rejects_empty_ids_missing_settings_and_foreign_or_mismatched_parents()
    {
        var uow = new InMemoryReminderUnitOfWork();
        uow.Settings.Add(CreateSettings(otherOwnerId, remindersEnabled: true, repeatSeconds: 300));
        uow.Plans.Add(CreatePlan(otherOwnerId, planId));
        uow.Sessions.Add(CreateSession(otherOwnerId, planId, sessionId));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            ReminderStore.LoadReconciliationDecisionAsync(
                uow,
                new ReminderReconciliationScope(Guid.Empty, planId, null),
                baseNow
            )
        );

        await Assert.ThrowsAsync<ArgumentException>(() =>
            ReminderStore.LoadReconciliationDecisionAsync(
                uow,
                new ReminderReconciliationScope(ownerId, Guid.Empty, null),
                baseNow
            )
        );

        await Assert.ThrowsAsync<ArgumentException>(() =>
            ReminderStore.LoadReconciliationDecisionAsync(
                uow,
                new ReminderReconciliationScope(ownerId, planId, Guid.Empty),
                baseNow
            )
        );

        // Missing settings for ownerId (otherOwnerId has settings) -> must throw, not retire
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ReminderStore.LoadReconciliationDecisionAsync(
                uow,
                new ReminderReconciliationScope(ownerId, planId, null),
                baseNow
            )
        );

        // Add settings for ownerId, but plan belongs to otherOwnerId -> must throw
        uow.Settings.Add(CreateSettings(ownerId, remindersEnabled: true, repeatSeconds: 300));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ReminderStore.LoadReconciliationDecisionAsync(
                uow,
                new ReminderReconciliationScope(ownerId, planId, null),
                baseNow
            )
        );

        // Add owned plan, but session belongs to otherOwnerId or otherPlanId -> must throw
        uow.Plans.Add(CreatePlan(ownerId, planId));
        uow.Sessions.Add(CreateSession(ownerId, otherPlanId, otherSessionId));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ReminderStore.LoadReconciliationDecisionAsync(
                uow,
                new ReminderReconciliationScope(ownerId, planId, sessionId),
                baseNow
            )
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ReminderStore.LoadReconciliationDecisionAsync(
                uow,
                new ReminderReconciliationScope(ownerId, planId, otherSessionId),
                baseNow
            )
        );

        Assert.Equal(0, uow.MutationCount);
    }

    [Fact]
    public async Task LoadReconciliationDecisionAsync_plan_scope_respects_date_boundary_isolation_and_retires_when_terminal_session_exists()
    {
        var uow = new InMemoryReminderUnitOfWork();
        uow.Settings.Add(CreateSettings(ownerId, remindersEnabled: true, repeatSeconds: 600));
        uow.Plans.Add(
            CreatePlan(
                ownerId,
                planId,
                status: "Planned",
                schedulePrecision: "Date",
                scheduledOn: new DateOnly(2026, 12, 29),
                scheduleTimeZone: "UTC"
            )
        );

        // Adversarial rows: foreign owner, other plan, session-scoped notification on same plan, Custom notification
        uow.Notifications.Add(
            CreateNotification(
                ownerId,
                planId,
                brewSessionId: null,
                stepId: null,
                kind: ReminderReconciliation.KindCustom,
                dedupKey: $"Custom:{planId:D}",
                plannedAt: baseNow,
                status: ReminderNotificationStatuses.Pending,
                repeatSeconds: null
            )
        );
        uow.Notifications.Add(
            CreateNotification(
                ownerId,
                planId,
                brewSessionId: sessionId,
                stepId: null,
                kind: ReminderSchedule.KindWaterSalts,
                dedupKey: $"{ReminderSchedule.KindWaterSalts}:{sessionId:D}",
                plannedAt: baseNow,
                status: ReminderNotificationStatuses.Pending,
                repeatSeconds: 300
            )
        );
        uow.Notifications.Add(
            CreateNotification(
                otherOwnerId,
                planId,
                brewSessionId: null,
                stepId: null,
                kind: ReminderSchedule.KindPlanOverdue,
                dedupKey: $"{ReminderSchedule.KindPlanOverdue}:{planId:D}",
                plannedAt: baseNow,
                status: ReminderNotificationStatuses.Pending,
                repeatSeconds: 300
            )
        );

        var scope = new ReminderReconciliationScope(ownerId, planId, null);
        var decision = await ReminderStore.LoadReconciliationDecisionAsync(uow, scope, baseNow);

        Assert.Empty(decision.Closures);
        var insert = Assert.Single(decision.Inserts);
        Assert.Equal(ReminderSchedule.KindPlanOverdue, insert.Kind);
        // Date precision 2026-12-29 UTC -> overdue at 2026-12-30T00:00:00Z
        Assert.Equal(new DateTimeOffset(2026, 12, 30, 0, 0, 0, TimeSpan.Zero), insert.PlannedAtUtc);
        Assert.Equal(600, insert.RepeatSeconds);
        Assert.Single(decision.EffectiveDueItems);
        Assert.False(decision.EffectiveDueItems[0].IsDue);

        // Now add an active PlanOverdue notification and a terminal (Cancelled) owned session for the plan -> must retire
        var activePlanNotif = CreateNotification(
            ownerId,
            planId,
            brewSessionId: null,
            stepId: null,
            kind: ReminderSchedule.KindPlanOverdue,
            dedupKey: $"{ReminderSchedule.KindPlanOverdue}:{planId:D}",
            plannedAt: new DateTimeOffset(2026, 12, 30, 0, 0, 0, TimeSpan.Zero),
            status: ReminderNotificationStatuses.Pending,
            repeatSeconds: null,
            concurrencyVersion: 7L
        );
        uow.Notifications.Add(activePlanNotif);
        uow.Sessions.Add(CreateSession(ownerId, planId, sessionId, status: "Cancelled"));

        var retired = await ReminderStore.LoadReconciliationDecisionAsync(uow, scope, baseNow);
        Assert.Empty(retired.Inserts);
        var closure = Assert.Single(retired.Closures);
        Assert.Equal(activePlanNotif.Id, closure.NotificationId);
        Assert.Equal(7L, closure.ExpectedConcurrencyVersion);
        Assert.Equal(ReminderNotificationStatuses.Cancelled, closure.TargetStatus);
        Assert.Equal(0, uow.MutationCount);
    }

    [Fact]
    public async Task LoadReconciliationDecisionAsync_session_scope_uses_actual_start_plus_duration_vs_estimated_fallback_and_ignores_frozen_plan()
    {
        var uow = new InMemoryReminderUnitOfWork();
        uow.Settings.Add(CreateSettings(ownerId, remindersEnabled: true, repeatSeconds: 900));
        // Frozen plan must NOT suppress session reminders
        uow.Plans.Add(CreatePlan(ownerId, planId, frozenAt: baseNow.AddHours(-2)));

        var mashInStepId = Guid.Parse("a1000000-0000-0000-0000-000000000001");
        var fallbackStepId = Guid.Parse("a1000000-0000-0000-0000-000000000002");
        var zeroDurationStepId = Guid.Parse("a1000000-0000-0000-0000-000000000003");
        var completedStepId = Guid.Parse("a1000000-0000-0000-0000-000000000004");

        var planStepWithDurationId = Guid.Parse("b1000000-0000-0000-0000-000000000001");
        var planStepZeroDurationId = Guid.Parse("b1000000-0000-0000-0000-000000000003");

        uow.Sessions.Add(
            CreateSession(
                ownerId,
                planId,
                sessionId,
                status: "Brewing",
                startedAt: baseNow.AddMinutes(-30),
                mashInStepId: mashInStepId
            )
        );

        // Wrong revision plan step with same ID must not leak into timing
        uow.PlanSteps.Add(
            CreatePlanStep(
                ownerId,
                planId,
                otherRevisionId,
                planStepWithDurationId,
                durationSeconds: 9999
            )
        );
        uow.PlanSteps.Add(
            CreatePlanStep(
                ownerId,
                planId,
                planRevisionId,
                planStepWithDurationId,
                durationSeconds: 1800
            )
        );
        uow.PlanSteps.Add(
            CreatePlanStep(
                ownerId,
                planId,
                planRevisionId,
                planStepZeroDurationId,
                durationSeconds: 0
            )
        );

        // Step 1: Active with plan step duration 1800s -> deadline = ActualStart + 1800s (not EstimatedEnd + 3600s)
        var step1Start = baseNow.AddMinutes(-10);
        uow.SessionSteps.Add(
            CreateSessionStep(
                ownerId,
                planId,
                sessionId,
                mashInStepId,
                planStepId: planStepWithDurationId,
                position: 1,
                status: "Active",
                actualStartAt: step1Start,
                estimatedEndAt: step1Start.AddSeconds(3600)
            )
        );

        // Step 2: Active without plan step -> fallback to EstimatedEndAt (different deadline)
        var step2Start = baseNow.AddMinutes(-5);
        var step2EstimatedEnd = step2Start.AddMinutes(45);
        uow.SessionSteps.Add(
            CreateSessionStep(
                ownerId,
                planId,
                sessionId,
                fallbackStepId,
                planStepId: null,
                position: 2,
                status: "Active",
                actualStartAt: step2Start,
                estimatedEndAt: step2EstimatedEnd
            )
        );

        // Step 3: Active with 0-second duration -> preserves 0 (not treated as omitted)
        var step3Start = baseNow.AddMinutes(-2);
        uow.SessionSteps.Add(
            CreateSessionStep(
                ownerId,
                planId,
                sessionId,
                zeroDurationStepId,
                planStepId: planStepZeroDurationId,
                position: 3,
                status: "Active",
                actualStartAt: step3Start,
                estimatedEndAt: step3Start.AddMinutes(20)
            )
        );

        // Step 4: Completed step with an existing active StepDue -> must be retired
        uow.SessionSteps.Add(
            CreateSessionStep(
                ownerId,
                planId,
                sessionId,
                completedStepId,
                planStepId: null,
                position: 4,
                status: "Completed",
                actualStartAt: baseNow.AddMinutes(-40),
                actualEndAt: baseNow.AddMinutes(-20)
            )
        );

        var staleCompletedStepNotif = CreateNotification(
            ownerId,
            planId,
            brewSessionId: sessionId,
            stepId: completedStepId,
            kind: ReminderSchedule.KindStepDue,
            dedupKey: $"{ReminderSchedule.KindStepDue}:{sessionId:D}:{completedStepId:D}",
            plannedAt: baseNow.AddMinutes(-25),
            status: ReminderNotificationStatuses.Sent,
            repeatSeconds: 300,
            concurrencyVersion: 9L
        );
        uow.Notifications.Add(staleCompletedStepNotif);

        var scope = new ReminderReconciliationScope(ownerId, planId, sessionId);
        var decision = await ReminderStore.LoadReconciliationDecisionAsync(uow, scope, baseNow);

        var closure = Assert.Single(decision.Closures);
        Assert.Equal(staleCompletedStepNotif.Id, closure.NotificationId);
        Assert.Equal(9L, closure.ExpectedConcurrencyVersion);
        Assert.Equal(ReminderNotificationStatuses.Cancelled, closure.TargetStatus);

        var step1Due = Assert.Single(
            decision.Inserts,
            i => i.Kind == ReminderSchedule.KindStepDue && i.StepId == mashInStepId
        );
        Assert.Equal(step1Start.AddSeconds(1800), step1Due.PlannedAtUtc);
        Assert.Equal(1800, step1Due.DelaySeconds);

        var step2Due = Assert.Single(
            decision.Inserts,
            i => i.Kind == ReminderSchedule.KindStepDue && i.StepId == fallbackStepId
        );
        Assert.Equal(step2EstimatedEnd, step2Due.PlannedAtUtc);
        Assert.Null(step2Due.DelaySeconds);

        var step3Due = Assert.Single(
            decision.Inserts,
            i => i.Kind == ReminderSchedule.KindStepDue && i.StepId == zeroDurationStepId
        );
        Assert.Equal(step3Start, step3Due.PlannedAtUtc);
        Assert.Equal(0, step3Due.DelaySeconds);

        Assert.Equal(0, uow.MutationCount);
    }

    [Fact]
    public async Task LoadReconciliationInputAsync_projects_max_successful_sent_at_ignoring_non_sent_and_foreign_deliveries_and_preserves_repeat_updates()
    {
        var uow = new InMemoryReminderUnitOfWork();
        uow.Settings.Add(CreateSettings(ownerId, remindersEnabled: true, repeatSeconds: 600));
        uow.Plans.Add(CreatePlan(ownerId, planId));
        uow.Sessions.Add(
            CreateSession(
                ownerId,
                planId,
                sessionId,
                status: "Brewing",
                startedAt: baseNow.AddMinutes(-20)
            )
        );

        var sentNotif = CreateNotification(
            ownerId,
            planId,
            brewSessionId: sessionId,
            stepId: null,
            kind: ReminderSchedule.KindWaterSalts,
            dedupKey: $"{ReminderSchedule.KindWaterSalts}:{sessionId:D}",
            plannedAt: baseNow.AddMinutes(-20),
            basisActualStartAt: baseNow.AddMinutes(-20),
            status: ReminderNotificationStatuses.Sent,
            repeatSeconds: 300,
            concurrencyVersion: 42L
        );
        uow.Notifications.Add(sentNotif);

        var earlierSent = baseNow.AddMinutes(-15);
        var latestSent = baseNow.AddMinutes(-5);
        var ignoredFutureFailed = baseNow.AddMinutes(-1);

        AddDelivery(uow, ownerId, sentNotif.Id, "Sent", earlierSent);
        AddDelivery(uow, ownerId, sentNotif.Id, "Sent", latestSent);
        AddDelivery(uow, ownerId, sentNotif.Id, "Pending", ignoredFutureFailed);
        AddDelivery(uow, ownerId, sentNotif.Id, "Retry", ignoredFutureFailed);
        AddDelivery(uow, ownerId, sentNotif.Id, "Failed", ignoredFutureFailed);
        AddDelivery(uow, otherOwnerId, sentNotif.Id, "Sent", ignoredFutureFailed);

        var scope = new ReminderReconciliationScope(ownerId, planId, sessionId);
        var input = await ReminderStore.LoadReconciliationInputAsync(uow, scope, baseNow);

        var existing = Assert.Single(input.Existing);
        Assert.Equal(sentNotif.Id, existing.NotificationId);
        Assert.Equal(42L, existing.ConcurrencyVersion);
        Assert.Equal(300, existing.RepeatSeconds);
        Assert.Equal(latestSent, existing.LastSuccessfulSentAtUtc);

        var decision = ReminderReconciliation.Reconcile(input);
        var repeatUpdate = Assert.Single(decision.RepeatUpdates);
        Assert.Equal(sentNotif.Id, repeatUpdate.NotificationId);
        Assert.Equal(42L, repeatUpdate.ExpectedConcurrencyVersion);
        Assert.Equal(600, repeatUpdate.RepeatSeconds);
        Assert.Equal(0, uow.MutationCount);
    }

    [Fact]
    public async Task LoadReconciliationInputAsync_returns_null_last_successful_sent_at_when_only_non_sent_deliveries_exist()
    {
        var uow = new InMemoryReminderUnitOfWork();
        uow.Settings.Add(CreateSettings(ownerId, remindersEnabled: false, repeatSeconds: 300));
        uow.Plans.Add(CreatePlan(ownerId, planId));
        uow.Sessions.Add(CreateSession(ownerId, planId, sessionId, status: "Completed"));

        var notif = CreateNotification(
            ownerId,
            planId,
            brewSessionId: sessionId,
            stepId: null,
            kind: ReminderSchedule.KindWaterSalts,
            dedupKey: $"{ReminderSchedule.KindWaterSalts}:{sessionId:D}",
            plannedAt: baseNow.AddMinutes(-10),
            basisActualStartAt: baseNow.AddMinutes(-10),
            status: ReminderNotificationStatuses.Pending,
            repeatSeconds: null,
            concurrencyVersion: 3L
        );
        uow.Notifications.Add(notif);
        AddDelivery(uow, ownerId, notif.Id, "Pending", null);
        AddDelivery(uow, ownerId, notif.Id, "Failed", baseNow.AddMinutes(-2));

        var scope = new ReminderReconciliationScope(ownerId, planId, sessionId);
        var input = await ReminderStore.LoadReconciliationInputAsync(uow, scope, baseNow);

        var existing = Assert.Single(input.Existing);
        Assert.Null(existing.LastSuccessfulSentAtUtc);
        Assert.Null(existing.RepeatSeconds);

        var decision = ReminderReconciliation.Reconcile(input);
        var closure = Assert.Single(decision.Closures);
        Assert.Equal(notif.Id, closure.NotificationId);
        Assert.Equal(3L, closure.ExpectedConcurrencyVersion);
    }

    [Fact]
    public void QueryBuilders_translate_cleanly_to_Npgsql_sql_without_truncation()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(
                "Host=localhost;Database=brewbot_offline_sql;Username=unused;Password=unused"
            )
            .Options;
        using var db = new BrewBotDbContext(options);

        var planNotifSql = ReminderStore
            .BuildExistingNotificationsQueryable(
                db.Set<NotificationRow>(),
                db.Set<NotificationDeliveryItemRow>(),
                db.Set<NotificationDeliveryRow>(),
                new ReminderReconciliationScope(ownerId, planId, null)
            )
            .ToQueryString();

        Assert.Contains("notification", planNotifSql, StringComparison.Ordinal);
        Assert.Contains("notification_delivery_item", planNotifSql, StringComparison.Ordinal);
        Assert.Contains("notification_delivery", planNotifSql, StringComparison.Ordinal);
        Assert.Contains("IS NULL", planNotifSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Custom", planNotifSql, StringComparison.Ordinal);
        Assert.Contains("Sent", planNotifSql, StringComparison.Ordinal);
        Assert.DoesNotContain("LIMIT", planNotifSql, StringComparison.OrdinalIgnoreCase);

        var sessionNotifSql = ReminderStore
            .BuildExistingNotificationsQueryable(
                db.Set<NotificationRow>(),
                db.Set<NotificationDeliveryItemRow>(),
                db.Set<NotificationDeliveryRow>(),
                new ReminderReconciliationScope(ownerId, planId, sessionId)
            )
            .ToQueryString();

        Assert.Contains("brew_session_id", sessionNotifSql, StringComparison.Ordinal);
        Assert.DoesNotContain("LIMIT", sessionNotifSql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LoadReconciliationDecisionAsync_same_owner_custom_outside_scope_blocks_generation_one_while_other_owner_does_not()
    {
        var uow = new InMemoryReminderUnitOfWork();
        uow.Settings.Add(CreateSettings(ownerId, remindersEnabled: true, repeatSeconds: 300));
        uow.Plans.Add(
            CreatePlan(
                ownerId,
                planId,
                status: "Planned",
                schedulePrecision: "Instant",
                scheduledAt: baseNow.AddHours(1),
                scheduleTimeZone: "UTC"
            )
        );

        var planOverdueKey = $"{ReminderSchedule.KindPlanOverdue}:{planId:D}";

        // Same-owner Custom outside scope (null plan/session) occupies generation 1.
        uow.Notifications.Add(
            CreateNotification(
                ownerId,
                brewPlanId: null,
                brewSessionId: null,
                stepId: null,
                kind: ReminderReconciliation.KindCustom,
                dedupKey: planOverdueKey,
                plannedAt: baseNow.AddMinutes(-10),
                status: ReminderNotificationStatuses.Cancelled,
                repeatSeconds: null,
                scheduleGeneration: 1
            )
        );

        // Negative control: another owner occupying generation 2 on the same key must NOT influence ownerId.
        uow.Notifications.Add(
            CreateNotification(
                otherOwnerId,
                brewPlanId: null,
                brewSessionId: null,
                stepId: null,
                kind: ReminderReconciliation.KindCustom,
                dedupKey: planOverdueKey,
                plannedAt: baseNow.AddMinutes(-10),
                status: ReminderNotificationStatuses.Pending,
                repeatSeconds: null,
                scheduleGeneration: 2
            )
        );

        var scope = new ReminderReconciliationScope(ownerId, planId, null);
        var decision = await ReminderStore.LoadReconciliationDecisionAsync(uow, scope, baseNow);

        Assert.Empty(decision.Closures);
        Assert.Empty(decision.RepeatUpdates);
        var insert = Assert.Single(decision.Inserts);
        Assert.Equal(planOverdueKey, insert.DeduplicationKey);
        Assert.Equal(2, insert.ScheduleGeneration);
        var due = Assert.Single(decision.EffectiveDueItems);
        Assert.Equal(2, due.ScheduleGeneration);
        Assert.Equal(0, uow.MutationCount);
    }

    [Fact]
    public async Task LoadReconciliationDecisionAsync_changed_schedule_skips_occupied_generations_across_scopes_and_statuses()
    {
        var uow = new InMemoryReminderUnitOfWork();
        uow.Settings.Add(CreateSettings(ownerId, remindersEnabled: true, repeatSeconds: 300));
        uow.Plans.Add(
            CreatePlan(
                ownerId,
                planId,
                status: "Planned",
                schedulePrecision: "Instant",
                scheduledAt: baseNow.AddHours(3),
                scheduleTimeZone: "UTC"
            )
        );

        var planOverdueKey = $"{ReminderSchedule.KindPlanOverdue}:{planId:D}";

        // Active managed row at generation 1 with old time.
        var activeManaged = CreateNotification(
            ownerId,
            brewPlanId: planId,
            brewSessionId: null,
            stepId: null,
            kind: ReminderSchedule.KindPlanOverdue,
            dedupKey: planOverdueKey,
            plannedAt: baseNow.AddHours(1),
            status: ReminderNotificationStatuses.Pending,
            repeatSeconds: 300,
            scheduleGeneration: 1,
            concurrencyVersion: 4L
        );
        uow.Notifications.Add(activeManaged);

        // Same-owner Custom row in another plan occupies generation 2 (Acknowledged).
        uow.Notifications.Add(
            CreateNotification(
                ownerId,
                brewPlanId: otherPlanId,
                brewSessionId: null,
                stepId: null,
                kind: ReminderReconciliation.KindCustom,
                dedupKey: planOverdueKey,
                plannedAt: baseNow,
                status: ReminderNotificationStatuses.Acknowledged,
                repeatSeconds: null,
                scheduleGeneration: 2
            )
        );

        // Same-owner row in another session occupies generation 3 (Failed).
        uow.Notifications.Add(
            CreateNotification(
                ownerId,
                brewPlanId: otherPlanId,
                brewSessionId: otherSessionId,
                stepId: null,
                kind: ReminderReconciliation.KindCustom,
                dedupKey: planOverdueKey,
                plannedAt: baseNow,
                status: ReminderNotificationStatuses.Failed,
                repeatSeconds: null,
                scheduleGeneration: 3
            )
        );

        var scope = new ReminderReconciliationScope(ownerId, planId, null);
        var decision = await ReminderStore.LoadReconciliationDecisionAsync(uow, scope, baseNow);

        var closure = Assert.Single(decision.Closures);
        Assert.Equal(activeManaged.Id, closure.NotificationId);
        Assert.Equal(ReminderNotificationStatuses.Superseded, closure.TargetStatus);
        var insert = Assert.Single(decision.Inserts);
        Assert.Equal(4, insert.ScheduleGeneration);
        Assert.Equal(4, Assert.Single(decision.EffectiveDueItems).ScheduleGeneration);
    }

    [Fact]
    public void BuildOccupiedGenerationsQueryable_translates_to_postgres_sql_filtering_owner_and_keys_without_scope_or_kind_limits()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(
                "Host=localhost;Port=5432;Database=brewbot_unit_test;Username=unit_test_user;Password=dummy-non-secret-placeholder"
            )
            .Options;
        using var db = new BrewBotDbContext(options);

        var keys = new[]
        {
            $"{ReminderSchedule.KindPlanOverdue}:{planId:D}",
            $"{ReminderSchedule.KindWaterSalts}:{sessionId:D}",
        };

        var sql = ReminderStore
            .BuildOccupiedGenerationsQueryable(db.Set<NotificationRow>(), ownerId, keys)
            .ToQueryString();

        Assert.Contains("notification", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("deduplication_key", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("schedule_generation", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("brew_plan_id", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("brew_session_id", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Custom", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("LIMIT", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LoadReconciliationInputAsync_skips_occupancy_query_when_no_desired_keys_and_uses_single_filtered_query_otherwise()
    {
        var uow = new InMemoryReminderUnitOfWork();
        uow.Settings.Add(CreateSettings(ownerId, remindersEnabled: false, repeatSeconds: 300));
        uow.Plans.Add(
            CreatePlan(
                ownerId,
                planId,
                status: "Planned",
                schedulePrecision: "Instant",
                scheduledAt: baseNow.AddHours(1),
                scheduleTimeZone: "UTC"
            )
        );

        var scope = new ReminderReconciliationScope(ownerId, planId, null);
        var disabledInput = await ReminderStore.LoadReconciliationInputAsync(uow, scope, baseNow);
        Assert.Empty(disabledInput.Desired);
        Assert.NotNull(disabledInput.OccupiedGenerations);
        Assert.Empty(disabledInput.OccupiedGenerations);
        // Only existing notifications query ran; occupancy query was skipped.
        Assert.Equal(1, uow.NotificationTableAccessCount);

        // Now enable reminders on a session with multiple desired keys and verify single bounded occupancy query.
        uow.Settings[0].RemindersEnabled = true;
        var mashStepId = Guid.NewGuid();
        uow.Sessions.Add(
            CreateSession(
                ownerId,
                planId,
                sessionId,
                status: "Brewing",
                startedAt: baseNow,
                mashInStepId: mashStepId
            )
        );
        uow.SessionSteps.Add(
            CreateSessionStep(
                ownerId,
                planId,
                sessionId,
                mashStepId,
                planStepId: null,
                position: 1,
                status: "Active",
                estimatedStartAt: baseNow,
                estimatedEndAt: baseNow.AddHours(1),
                actualStartAt: baseNow
            )
        );

        var waterKey = $"{ReminderSchedule.KindWaterSalts}:{sessionId:D}";
        var unrelatedKey = $"{ReminderSchedule.KindPlanOverdue}:{otherPlanId:D}";
        uow.Notifications.Add(
            CreateNotification(
                ownerId,
                brewPlanId: null,
                brewSessionId: null,
                stepId: null,
                kind: ReminderReconciliation.KindCustom,
                dedupKey: waterKey,
                plannedAt: baseNow,
                status: ReminderNotificationStatuses.Cancelled,
                repeatSeconds: null,
                scheduleGeneration: 1
            )
        );
        uow.Notifications.Add(
            CreateNotification(
                ownerId,
                brewPlanId: otherPlanId,
                brewSessionId: null,
                stepId: null,
                kind: ReminderSchedule.KindPlanOverdue,
                dedupKey: unrelatedKey,
                plannedAt: baseNow,
                status: ReminderNotificationStatuses.Pending,
                repeatSeconds: 300,
                scheduleGeneration: 1
            )
        );
        uow.Notifications.Add(
            CreateNotification(
                otherOwnerId,
                brewPlanId: null,
                brewSessionId: null,
                stepId: null,
                kind: ReminderReconciliation.KindCustom,
                dedupKey: waterKey,
                plannedAt: baseNow,
                status: ReminderNotificationStatuses.Pending,
                repeatSeconds: null,
                scheduleGeneration: 2
            )
        );

        uow.ResetNotificationTableAccessCount();
        var sessionScope = new ReminderReconciliationScope(ownerId, planId, sessionId);
        var sessionInput = await ReminderStore.LoadReconciliationInputAsync(
            uow,
            sessionScope,
            baseNow
        );

        Assert.True(sessionInput.Desired.Count >= 2);
        // Existing query + 1 bounded occupancy query (no N+1).
        Assert.Equal(2, uow.NotificationTableAccessCount);
        Assert.Empty(sessionInput.Existing);
        var occupied = Assert.Single(sessionInput.OccupiedGenerations!);
        Assert.Equal(ownerId, occupied.UserId);
        Assert.Equal(waterKey, occupied.DeduplicationKey);
        Assert.Equal(1, occupied.ScheduleGeneration);
    }

    private static UserSettingsRow CreateSettings(
        Guid userId,
        bool remindersEnabled,
        int repeatSeconds
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TimeZone = "UTC",
            Language = "en",
            UnitSystem = "Metric",
            DensityUnit = "SG",
            RemindersEnabled = remindersEnabled,
            RepeatSeconds = repeatSeconds,
            CreatedAt = baseNow,
            UpdatedAt = baseNow,
            ConcurrencyVersion = 1L,
        };

    private static BrewPlanRow CreatePlan(
        Guid userId,
        Guid id,
        string status = "Planned",
        DateTimeOffset? archivedAt = null,
        DateTimeOffset? frozenAt = null,
        string schedulePrecision = "Instant",
        DateOnly? scheduledOn = null,
        DateTimeOffset? scheduledAt = null,
        string? scheduleTimeZone = null
    ) =>
        new()
        {
            Id = id,
            UserId = userId,
            SourceRecipeVersionId = Guid.NewGuid(),
            SourceRecipeName = "Test Recipe",
            Name = "Test Plan",
            Status = status,
            ArchivedAt = archivedAt,
            FrozenAt = frozenAt,
            SchedulePrecision = schedulePrecision,
            ScheduledOn = scheduledOn,
            ScheduledAt = scheduledAt ?? baseNow.AddHours(2),
            ScheduleTimeZone = scheduleTimeZone,
            CurrentRevisionId = planRevisionId,
            CreatedAt = baseNow,
            UpdatedAt = baseNow,
            ConcurrencyVersion = 1L,
        };

    private static BrewSessionRow CreateSession(
        Guid userId,
        Guid brewPlanId,
        Guid id,
        string status = "Brewing",
        DateTimeOffset? startedAt = null,
        DateTimeOffset? archivedAt = null,
        bool remindersEnabled = true,
        Guid? mashInStepId = null,
        Guid? boilStepId = null,
        Guid? gravityCheckStepId = null,
        Guid? mashOutStepId = null
    ) =>
        new()
        {
            Id = id,
            UserId = userId,
            BrewPlanId = brewPlanId,
            PlanRevisionId = planRevisionId,
            Status = status,
            StartedAt = startedAt ?? baseNow.AddMinutes(-15),
            ArchivedAt = archivedAt,
            RemindersEnabled = remindersEnabled,
            MashInStepId = mashInStepId,
            BoilStepId = boilStepId,
            GravityCheckStepId = gravityCheckStepId,
            MashOutStepId = mashOutStepId,
            CreatedAt = baseNow,
            UpdatedAt = baseNow,
            ConcurrencyVersion = 1L,
        };

    private static BrewSessionStepRow CreateSessionStep(
        Guid userId,
        Guid brewPlanId,
        Guid brewSessionId,
        Guid id,
        Guid? planStepId,
        int position,
        string status,
        DateTimeOffset? estimatedStartAt = null,
        DateTimeOffset? estimatedEndAt = null,
        DateTimeOffset? actualStartAt = null,
        DateTimeOffset? actualEndAt = null
    ) =>
        new()
        {
            Id = id,
            UserId = userId,
            BrewPlanId = brewPlanId,
            BrewSessionId = brewSessionId,
            PlanRevisionId = planRevisionId,
            PlanStepId = planStepId,
            Kind = "Mash",
            NameSnapshot = "Step",
            Position = position,
            Status = status,
            EstimatedStartAt = estimatedStartAt,
            EstimatedEndAt = estimatedEndAt,
            ActualStartAt = actualStartAt,
            ActualEndAt = actualEndAt,
            CreatedAt = baseNow,
            UpdatedAt = baseNow,
            ConcurrencyVersion = 1L,
        };

    private static BrewPlanStepRow CreatePlanStep(
        Guid userId,
        Guid brewPlanId,
        Guid revisionId,
        Guid id,
        int? durationSeconds = null,
        int? relativeOffsetSeconds = null
    ) =>
        new()
        {
            Id = id,
            UserId = userId,
            BrewPlanId = brewPlanId,
            PlanRevisionId = revisionId,
            SourceRecipeVersionId = Guid.NewGuid(),
            Kind = "Mash",
            Position = 1,
            Name = "Plan Step",
            DurationSeconds = durationSeconds,
            RelativeOffsetSeconds = relativeOffsetSeconds,
            CreatedAt = baseNow,
        };

    private static NotificationRow CreateNotification(
        Guid userId,
        Guid? brewPlanId,
        Guid? brewSessionId,
        Guid? stepId,
        string kind,
        string dedupKey,
        DateTimeOffset plannedAt,
        string status,
        int? repeatSeconds,
        DateTimeOffset? basisActualStartAt = null,
        int? delaySeconds = null,
        int scheduleGeneration = 1,
        DateTimeOffset? acknowledgedAt = null,
        long concurrencyVersion = 1L
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            BrewPlanId = brewPlanId,
            BrewSessionId = brewSessionId,
            StepId = stepId,
            Kind = kind,
            DeduplicationKey = dedupKey,
            PlannedAt = plannedAt,
            BasisActualStartAt = basisActualStartAt,
            DelaySeconds = delaySeconds,
            ScheduleGeneration = scheduleGeneration,
            RepeatSeconds = repeatSeconds,
            Status = status,
            AcknowledgedAt = acknowledgedAt,
            CreatedAt = baseNow,
            UpdatedAt = baseNow,
            ConcurrencyVersion = concurrencyVersion,
        };

    private static void AddDelivery(
        InMemoryReminderUnitOfWork uow,
        Guid userId,
        Guid notificationId,
        string status,
        DateTimeOffset? sentAt
    )
    {
        var deliveryId = Guid.NewGuid();
        uow.Deliveries.Add(
            new NotificationDeliveryRow
            {
                Id = deliveryId,
                UserId = userId,
                IdentityId = Guid.NewGuid(),
                DeliveryKey = $"del-{deliveryId:N}",
                Kind = "Single",
                Body = "Reminder",
                Status = status,
                NotBefore = baseNow,
                SentAt = sentAt,
                Attempts = 1,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
                ConcurrencyVersion = 1L,
            }
        );
        uow.DeliveryItems.Add(
            new NotificationDeliveryItemRow
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                DeliveryId = deliveryId,
                NotificationId = notificationId,
                Position = 0,
                CreatedAt = baseNow,
            }
        );
    }

    private sealed class InMemoryReminderUnitOfWork : IUnitOfWork
    {
        public List<UserSettingsRow> Settings { get; } = [];
        public List<BrewPlanRow> Plans { get; } = [];
        public List<BrewPlanStepRow> PlanSteps { get; } = [];
        public List<BrewSessionRow> Sessions { get; } = [];
        public List<BrewSessionStepRow> SessionSteps { get; } = [];
        public List<NotificationRow> Notifications { get; } = [];
        public List<NotificationDeliveryRow> Deliveries { get; } = [];
        public List<NotificationDeliveryItemRow> DeliveryItems { get; } = [];
        public int MutationCount { get; private set; }
        public int NotificationTableAccessCount { get; private set; }

        public void ResetNotificationTableAccessCount() => this.NotificationTableAccessCount = 0;

        public IRepository<T> GetRepository<T>()
            where T : class => throw new NotSupportedException();

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (typeof(T) == typeof(UserSettingsRow))
            {
                return new TestAsyncEnumerable<T>(this.Settings.Cast<T>());
            }

            if (typeof(T) == typeof(BrewPlanRow))
            {
                return new TestAsyncEnumerable<T>(this.Plans.Cast<T>());
            }

            if (typeof(T) == typeof(BrewPlanStepRow))
            {
                return new TestAsyncEnumerable<T>(this.PlanSteps.Cast<T>());
            }

            if (typeof(T) == typeof(BrewSessionRow))
            {
                return new TestAsyncEnumerable<T>(this.Sessions.Cast<T>());
            }

            if (typeof(T) == typeof(BrewSessionStepRow))
            {
                return new TestAsyncEnumerable<T>(this.SessionSteps.Cast<T>());
            }

            if (typeof(T) == typeof(NotificationRow))
            {
                this.NotificationTableAccessCount++;
                return new TestAsyncEnumerable<T>(this.Notifications.Cast<T>());
            }

            if (typeof(T) == typeof(NotificationDeliveryRow))
            {
                return new TestAsyncEnumerable<T>(this.Deliveries.Cast<T>());
            }

            if (typeof(T) == typeof(NotificationDeliveryItemRow))
            {
                return new TestAsyncEnumerable<T>(this.DeliveryItems.Cast<T>());
            }

            throw new NotSupportedException($"Unexpected table type {typeof(T).Name}.");
        }

        public void Add<T>(T entity)
            where T : class => this.MutationCount++;

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class => this.MutationCount++;

        public void Remove<T>(T entity)
            where T : class => this.MutationCount++;

        public void RemoveRange<T>(IEnumerable<T> entities)
            where T : class => this.MutationCount++;

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            this.MutationCount++;
            return Task.CompletedTask;
        }

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class TestAsyncEnumerable<T>
        : EnumerableQuery<T>,
            IAsyncEnumerable<T>,
            IQueryable<T>
    {
        public TestAsyncEnumerable(IEnumerable<T> enumerable)
            : base(enumerable) { }

        public TestAsyncEnumerable(Expression expression)
            : base(expression) { }

        public IAsyncEnumerator<T> GetAsyncEnumerator(
            CancellationToken cancellationToken = default
        ) => new TestAsyncEnumerator<T>(this.AsEnumerable().GetEnumerator());

        IQueryProvider IQueryable.Provider => new TestAsyncQueryProvider<T>(this);
    }

    private sealed class TestAsyncEnumerator<T>(IEnumerator<T> inner) : IAsyncEnumerator<T>
    {
        private readonly IEnumerator<T> inner = inner;

        public T Current => this.inner.Current;

        public ValueTask DisposeAsync()
        {
            this.inner.Dispose();
            return ValueTask.CompletedTask;
        }

        public ValueTask<bool> MoveNextAsync() => ValueTask.FromResult(this.inner.MoveNext());
    }

    private sealed class TestAsyncQueryProvider<TEntity>(IQueryProvider inner) : IAsyncQueryProvider
    {
        private readonly IQueryProvider inner = inner;

        public IQueryable CreateQuery(Expression expression)
        {
            var elementType =
                expression.Type.GetGenericArguments().FirstOrDefault() ?? typeof(TEntity);
            return (IQueryable)
                Activator.CreateInstance(
                    typeof(TestAsyncEnumerable<>).MakeGenericType(elementType),
                    expression
                )!;
        }

        public IQueryable<TElement> CreateQuery<TElement>(Expression expression) =>
            new TestAsyncEnumerable<TElement>(expression);

        public object? Execute(Expression expression) => this.inner.Execute(expression);

        public TResult Execute<TResult>(Expression expression) =>
            this.inner.Execute<TResult>(expression);

        public TResult ExecuteAsync<TResult>(
            Expression expression,
            CancellationToken cancellationToken = default
        )
        {
            var expectedResultType = typeof(TResult).GetGenericArguments()[0];
            var executionResult = typeof(IQueryProvider)
                .GetMethod(
                    name: nameof(IQueryProvider.Execute),
                    genericParameterCount: 1,
                    types: [typeof(Expression)]
                )!
                .MakeGenericMethod(expectedResultType)
                .Invoke(this.inner, [expression]);

            return (TResult)
                typeof(Task)
                    .GetMethod(nameof(Task.FromResult))!
                    .MakeGenericMethod(expectedResultType)
                    .Invoke(null, [executionResult])!;
        }
    }
}
