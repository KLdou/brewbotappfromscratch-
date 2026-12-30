using BrewBotApp.Application.Notifications;

namespace BrewBotApp.Application.Tests.Notifications;

public sealed class ReminderRecoveryTests
{
    private static readonly Guid ownerA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ownerB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid plan1 = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid plan2 = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    private static readonly Guid session1 = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");
    private static readonly Guid session2 = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb2");

    [Fact]
    public void Empty_or_future_only_inputs_return_empty_and_exact_deadline_is_included_with_zero_lateness()
    {
        var now = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
        Assert.Empty(ReminderRecovery.GroupDue(now, []));

        var future = new ReminderRecovery.DueNotificationInput(
            ownerA,
            plan1,
            session1,
            Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc1"),
            now.AddSeconds(1)
        );
        Assert.Empty(ReminderRecovery.GroupDue(now, [future]));

        var exactAtOffset = new ReminderRecovery.DueNotificationInput(
            ownerA,
            plan1,
            session1,
            Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc2"),
            new DateTimeOffset(2026, 12, 29, 15, 0, 0, TimeSpan.FromHours(3)) // == 12:00Z
        );
        var groups = ReminderRecovery.GroupDue(now, [future, exactAtOffset]);
        var g = Assert.Single(groups);
        var item = Assert.Single(g.Items);
        Assert.Equal(exactAtOffset.NotificationId, item.NotificationId);
        Assert.Equal(now, item.DueAtUtc);
        Assert.Equal(TimeSpan.Zero, item.Lateness);
    }

    [Fact]
    public void Groups_per_owner_and_session_or_standalone_plan_with_deterministic_order_and_exact_lateness()
    {
        var now = new DateTimeOffset(2026, 12, 29, 12, 30, 0, TimeSpan.Zero);

        var nSession1Late10 = new ReminderRecovery.DueNotificationInput(
            ownerA,
            plan1,
            session1,
            Guid.Parse("00000000-0000-0000-0000-000000000002"),
            now.AddMinutes(-10)
        );
        var nSession1Late20 = new ReminderRecovery.DueNotificationInput(
            ownerA,
            plan1,
            session1,
            Guid.Parse("00000000-0000-0000-0000-000000000001"),
            now.AddMinutes(-20)
        );
        // Standalone plan for SAME plan1 must NEVER merge with session1.
        var nPlan1Standalone = new ReminderRecovery.DueNotificationInput(
            ownerA,
            plan1,
            BrewSessionId: null,
            Guid.Parse("00000000-0000-0000-0000-000000000003"),
            now.AddMinutes(-20)
        );
        // Synthetic pure-input case: same owner and plan, different session.
        var nSession2 = new ReminderRecovery.DueNotificationInput(
            ownerA,
            plan1,
            session2,
            Guid.Parse("00000000-0000-0000-0000-000000000004"),
            now.AddMinutes(-5)
        );
        // Different owner stays separate.
        var nOwnerB = new ReminderRecovery.DueNotificationInput(
            ownerB,
            plan1,
            session1,
            Guid.Parse("00000000-0000-0000-0000-000000000005"),
            now.AddMinutes(-15)
        );

        var shuffled1 = new[]
        {
            nSession2,
            nSession1Late10,
            nOwnerB,
            nPlan1Standalone,
            nSession1Late20,
        };
        var shuffled2 = new[]
        {
            nOwnerB,
            nPlan1Standalone,
            nSession1Late20,
            nSession2,
            nSession1Late10,
        };

        var result1 = ReminderRecovery.GroupDue(now, shuffled1);
        var result2 = ReminderRecovery.GroupDue(now, shuffled2);

        Assert.Equal(4, result1.Count);
        Assert.Equal(result1.Count, result2.Count);
        for (var i = 0; i < result1.Count; i++)
        {
            Assert.Equal(result1[i].UserId, result2[i].UserId);
            Assert.Equal(result1[i].BrewPlanId, result2[i].BrewPlanId);
            Assert.Equal(result1[i].BrewSessionId, result2[i].BrewSessionId);
            Assert.Equal(result1[i].EarliestDueAtUtc, result2[i].EarliestDueAtUtc);
            Assert.Equal(result1[i].Items, result2[i].Items);
        }

        // Earliest groups first (12:10Z: standalone plan1 before session1; then ownerB 12:15Z; then session2 12:25Z).
        Assert.Null(result1[0].BrewSessionId);
        Assert.Equal(plan1, result1[0].BrewPlanId);
        Assert.Equal(session1, result1[1].BrewSessionId);
        Assert.Equal(2, result1[1].Items.Count);
        Assert.Equal(nSession1Late20.NotificationId, result1[1].Items[0].NotificationId);
        Assert.Equal(TimeSpan.FromMinutes(20), result1[1].Items[0].Lateness);
        Assert.Equal(nSession1Late10.NotificationId, result1[1].Items[1].NotificationId);
        Assert.Equal(TimeSpan.FromMinutes(10), result1[1].Items[1].Lateness);
        Assert.Equal(ownerB, result1[2].UserId);
        Assert.Equal(session2, result1[3].BrewSessionId);
        Assert.Equal(plan1, result1[3].BrewPlanId);
        Assert.Equal(nSession2.NotificationId, Assert.Single(result1[3].Items).NotificationId);
    }

    [Fact]
    public void Identical_duplicates_collapse_while_conflicting_same_owner_id_or_empty_ids_throw()
    {
        var now = new DateTimeOffset(2026, 12, 29, 12, 30, 0, TimeSpan.Zero);
        var notifId = Guid.Parse("dddddddd-dddd-dddd-dddd-ddddddddddd1");
        var itemUtc = new ReminderRecovery.DueNotificationInput(
            ownerA,
            plan1,
            session1,
            notifId,
            new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero)
        );
        var sameInstantDifferentOffset = itemUtc with
        {
            DueAtUtc = new DateTimeOffset(2026, 12, 29, 15, 0, 0, TimeSpan.FromHours(3)),
        };

        var collapsed = ReminderRecovery.GroupDue(now, [itemUtc, sameInstantDifferentOffset]);
        Assert.Single(Assert.Single(collapsed).Items);

        // Conflicting due instant, plan, or session for same (owner, notificationId) -> rejected.
        Assert.Throws<ArgumentException>(() =>
            ReminderRecovery.GroupDue(
                now,
                [itemUtc, itemUtc with { DueAtUtc = itemUtc.DueAtUtc.AddMinutes(1) }]
            )
        );
        Assert.Throws<ArgumentException>(() =>
            ReminderRecovery.GroupDue(now, [itemUtc, itemUtc with { BrewSessionId = null }])
        );
        Assert.Throws<ArgumentException>(() =>
            ReminderRecovery.GroupDue(now, [itemUtc, itemUtc with { BrewPlanId = plan2 }])
        );

        // Null / empty required IDs rejected.
        Assert.Throws<ArgumentNullException>(() => ReminderRecovery.GroupDue(now, null!));
        Assert.Throws<ArgumentException>(() =>
            ReminderRecovery.GroupDue(now, [itemUtc with { UserId = Guid.Empty }])
        );
        Assert.Throws<ArgumentException>(() =>
            ReminderRecovery.GroupDue(now, [itemUtc with { BrewPlanId = Guid.Empty }])
        );
        Assert.Throws<ArgumentException>(() =>
            ReminderRecovery.GroupDue(now, [itemUtc with { BrewSessionId = Guid.Empty }])
        );
        Assert.Throws<ArgumentException>(() =>
            ReminderRecovery.GroupDue(now, [itemUtc with { NotificationId = Guid.Empty }])
        );
    }
}
