using BrewBotApp.Application.Notifications;

namespace BrewBotApp.Application.Tests.Notifications;

public sealed class ReminderDispatchMessageBuilderTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid planId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid sessionId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly DateTimeOffset now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Build_single_on_time_session_item_produces_Single_russian_message_with_scope_and_progress_prompt()
    {
        var notificationId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        var scope = new ReminderReconciliationScope(ownerId, planId, sessionId);
        var group = new ReminderRecovery.RecoveryGroup(
            ownerId,
            planId,
            sessionId,
            now,
            [new ReminderRecovery.RecoveryItem(notificationId, now, TimeSpan.Zero)]
        );
        var dueById = new Dictionary<Guid, ResolvedReminderDue>
        {
            [notificationId] = new(
                notificationId,
                "k1",
                1,
                ReminderSchedule.KindMashPh,
                ReminderNotificationStatuses.Pending,
                now,
                true
            ),
        };

        var built = ReminderDispatchMessageBuilder.Build(scope, group, dueById);

        Assert.Equal(ReminderDispatchDeliveryKinds.Single, built.DeliveryKind);
        Assert.Contains(sessionId.ToString("D"), built.Body, StringComparison.Ordinal);
        Assert.Contains("Измерить pH затора", built.Body, StringComparison.Ordinal);
        Assert.Contains("вовремя", built.Body, StringComparison.Ordinal);
        Assert.Contains("фактический прогресс", built.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_single_late_session_item_produces_CatchUp_with_lateness()
    {
        var notificationId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        var scope = new ReminderReconciliationScope(ownerId, planId, sessionId);
        var dueAt = now.AddMinutes(-12);
        var group = new ReminderRecovery.RecoveryGroup(
            ownerId,
            planId,
            sessionId,
            dueAt,
            [new ReminderRecovery.RecoveryItem(notificationId, dueAt, TimeSpan.FromMinutes(12))]
        );
        var dueById = new Dictionary<Guid, ResolvedReminderDue>
        {
            [notificationId] = new(
                notificationId,
                "k1",
                1,
                ReminderSchedule.KindBoilGravity,
                ReminderNotificationStatuses.Pending,
                dueAt,
                true
            ),
        };

        var built = ReminderDispatchMessageBuilder.Build(scope, group, dueById);

        Assert.Equal(ReminderDispatchDeliveryKinds.CatchUp, built.DeliveryKind);
        Assert.Contains(
            "Измерить плотность в начале кипячения",
            built.Body,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            "Измерить плотность перед кипячением",
            built.Body,
            StringComparison.Ordinal
        );
        Assert.Contains("опоздание 12 мин", built.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_multiple_items_produces_ordered_CatchUp_summary()
    {
        var id1 = Guid.Parse("44444444-4444-4444-4444-444444444444");
        var id2 = Guid.Parse("55555555-5555-5555-5555-555555555555");
        var scope = new ReminderReconciliationScope(ownerId, planId, sessionId);
        var group = new ReminderRecovery.RecoveryGroup(
            ownerId,
            planId,
            sessionId,
            now.AddMinutes(-5),
            [
                new ReminderRecovery.RecoveryItem(id1, now.AddMinutes(-5), TimeSpan.FromMinutes(5)),
                new ReminderRecovery.RecoveryItem(id2, now, TimeSpan.Zero),
            ]
        );
        var dueById = new Dictionary<Guid, ResolvedReminderDue>
        {
            [id1] = new(
                id1,
                "k1",
                1,
                ReminderSchedule.KindWaterSalts,
                ReminderNotificationStatuses.Pending,
                now.AddMinutes(-5),
                true
            ),
            [id2] = new(
                id2,
                "k2",
                1,
                ReminderSchedule.KindIodineTest,
                ReminderNotificationStatuses.Pending,
                now,
                true
            ),
        };

        var built = ReminderDispatchMessageBuilder.Build(scope, group, dueById);

        Assert.Equal(ReminderDispatchDeliveryKinds.CatchUp, built.DeliveryKind);
        var idx1 = built.Body.IndexOf("солей", StringComparison.Ordinal);
        var idx2 = built.Body.IndexOf("йодную пробу", StringComparison.Ordinal);
        Assert.True(idx1 >= 0 && idx2 > idx1);
    }

    [Fact]
    public void Build_overdue_plan_asks_to_reschedule_or_cancel_only()
    {
        var id = Guid.Parse("66666666-6666-6666-6666-666666666666");
        var scope = new ReminderReconciliationScope(ownerId, planId, null);
        var dueAt = now.AddMinutes(-30);
        var group = new ReminderRecovery.RecoveryGroup(
            ownerId,
            planId,
            null,
            dueAt,
            [new ReminderRecovery.RecoveryItem(id, dueAt, TimeSpan.FromMinutes(30))]
        );
        var dueById = new Dictionary<Guid, ResolvedReminderDue>
        {
            [id] = new(
                id,
                "plan:overdue",
                1,
                ReminderSchedule.KindPlanOverdue,
                ReminderNotificationStatuses.Pending,
                dueAt,
                true
            ),
        };

        var built = ReminderDispatchMessageBuilder.Build(scope, group, dueById);

        Assert.Equal(ReminderDispatchDeliveryKinds.CatchUp, built.DeliveryKind);
        Assert.Contains(planId.ToString("D"), built.Body, StringComparison.Ordinal);
        Assert.Contains("перенос или отмену плана", built.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("фактический прогресс", built.Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ReminderSchedule.KindStepDue, "Проверить шаг варки")]
    [InlineData(ReminderSchedule.KindMashPh, "Измерить pH затора")]
    [InlineData(ReminderSchedule.KindWaterSalts, "Проверить внесение солей для воды")]
    [InlineData(ReminderSchedule.KindBoilGravity, "Измерить плотность в начале кипячения")]
    [InlineData(ReminderSchedule.KindFinalWortGravity, "Измерить конечную плотность сусла")]
    [InlineData(ReminderSchedule.KindIodineTest, "Провести йодную пробу")]
    [InlineData(
        ReminderSchedule.KindPlanOverdue,
        "Просрочен запланированный старт варки: перенесите или отмените план"
    )]
    public void Build_pins_exact_russian_action_label_for_every_reminder_kind(
        string kind,
        string expectedLabel
    )
    {
        var notificationId = Guid.Parse("77777777-7777-7777-7777-777777777777");
        var scope = new ReminderReconciliationScope(
            ownerId,
            planId,
            kind == ReminderSchedule.KindPlanOverdue ? null : sessionId
        );
        var group = new ReminderRecovery.RecoveryGroup(
            ownerId,
            planId,
            scope.BrewSessionId,
            now,
            [new ReminderRecovery.RecoveryItem(notificationId, now, TimeSpan.Zero)]
        );
        var dueById = new Dictionary<Guid, ResolvedReminderDue>
        {
            [notificationId] = new(
                notificationId,
                "k1",
                1,
                kind,
                ReminderNotificationStatuses.Pending,
                now,
                true
            ),
        };

        var built = ReminderDispatchMessageBuilder.Build(scope, group, dueById);

        Assert.Contains($"1. {expectedLabel} (вовремя)", built.Body, StringComparison.Ordinal);
    }
}
