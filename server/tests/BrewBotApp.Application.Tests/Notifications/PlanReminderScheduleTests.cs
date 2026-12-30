using BrewBotApp.Application.Notifications;

namespace BrewBotApp.Application.Tests.Notifications;

public sealed class PlanReminderScheduleTests
{
    private static readonly Guid userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid planId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static PlanReminderSchedule.PlanInput Plan(
        string status = "Planned",
        bool isArchived = false,
        bool isFrozen = false,
        bool hasStartedSession = false,
        bool globalEnabled = true,
        int repeatSeconds = 300,
        string precision = "Date",
        DateOnly? scheduledOn = null,
        DateTimeOffset? scheduledAt = null,
        string? timeZone = "Europe/Minsk"
    ) =>
        new(
            userId,
            planId,
            status,
            isArchived,
            isFrozen,
            hasStartedSession,
            globalEnabled,
            repeatSeconds,
            precision,
            scheduledOn,
            scheduledAt,
            timeZone
        );

    [Fact]
    public void Date_precision_computes_next_local_day_start_for_minsk_and_dst_transitions_and_reschedule_keeps_key()
    {
        // Minsk (UTC+3): 2026-12-29 -> next local midnight 2026-12-30 00:00+03 == 2026-12-29T21:00:00Z.
        var minskRes = PlanReminderSchedule.ForPlan(
            Plan(
                precision: "Date",
                scheduledOn: new DateOnly(2026, 12, 29),
                timeZone: "Europe/Minsk"
            )
        );
        var minsk = Assert.Single(minskRes);
        Assert.Equal(ReminderSchedule.KindPlanOverdue, minsk.Kind);
        Assert.Null(minsk.BrewSessionId);
        Assert.Null(minsk.StepId);
        Assert.Equal(new DateTimeOffset(2026, 12, 29, 21, 0, 0, TimeSpan.Zero), minsk.PlannedAtUtc);
        Assert.Equal(TimeSpan.Zero, minsk.PlannedAtUtc.Offset);
        Assert.Equal(300, minsk.RepeatSeconds);

        // Reschedule changes due instant and preserves exact logical key.
        var rescheduled = Assert.Single(
            PlanReminderSchedule.ForPlan(
                Plan(
                    precision: "Date",
                    scheduledOn: new DateOnly(2026, 12, 31),
                    timeZone: "Europe/Minsk"
                )
            )
        );
        Assert.Equal(
            new DateTimeOffset(2026, 12, 31, 21, 0, 0, TimeSpan.Zero),
            rescheduled.PlannedAtUtc
        );
        Assert.Equal(minsk.DeduplicationKey, rescheduled.DeduplicationKey);

        // DST spring-forward in America/New_York:
        // 2026-03-07 -> next day 2026-03-08 00:00 EST (-05:00) == 2026-03-08T05:00:00Z.
        // 2026-03-08 -> next day 2026-03-09 00:00 EDT (-04:00) == 2026-03-09T04:00:00Z (23h apart, not +24h!).
        var beforeDst = Assert.Single(
            PlanReminderSchedule.ForPlan(
                Plan(
                    precision: "Date",
                    scheduledOn: new DateOnly(2026, 3, 7),
                    timeZone: "America/New_York"
                )
            )
        );
        var afterDst = Assert.Single(
            PlanReminderSchedule.ForPlan(
                Plan(
                    precision: "Date",
                    scheduledOn: new DateOnly(2026, 3, 8),
                    timeZone: "America/New_York"
                )
            )
        );
        Assert.Equal(
            new DateTimeOffset(2026, 3, 8, 5, 0, 0, TimeSpan.Zero),
            beforeDst.PlannedAtUtc
        );
        Assert.Equal(new DateTimeOffset(2026, 3, 9, 4, 0, 0, TimeSpan.Zero), afterDst.PlannedAtUtc);
        Assert.Equal(TimeSpan.FromHours(23), afterDst.PlannedAtUtc - beforeDst.PlannedAtUtc);

        // Exact deadline integrates with ReminderRecovery.GroupDue as standalone plan (BrewSessionId == null).
        var notifId = Guid.Parse("99999999-9999-9999-9999-999999999901");
        Assert.Equal(userId, minsk.UserId);
        Assert.Equal(planId, minsk.BrewPlanId);
        var secondPlanId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        var secondNotifId = Guid.Parse("99999999-9999-9999-9999-999999999902");
        var second = Assert.Single(
            PlanReminderSchedule.ForPlan(
                Plan(
                    precision: "Date",
                    scheduledOn: new DateOnly(2026, 12, 29),
                    timeZone: "Europe/Minsk"
                ) with
                {
                    BrewPlanId = secondPlanId,
                }
            )
        );
        Assert.Equal(userId, second.UserId);
        Assert.Equal(secondPlanId, second.BrewPlanId);
        Assert.NotEqual(minsk.DeduplicationKey, second.DeduplicationKey);
        Assert.Equal(minsk.PlannedAtUtc, second.PlannedAtUtc);

        var dueAt = minsk.PlannedAtUtc;
        var groupedBefore = ReminderRecovery.GroupDue(
            dueAt.AddSeconds(-1),
            [
                new ReminderRecovery.DueNotificationInput(
                    minsk.UserId,
                    minsk.BrewPlanId,
                    minsk.BrewSessionId,
                    notifId,
                    dueAt
                ),
            ]
        );
        Assert.Empty(groupedBefore);

        var groupedExact = ReminderRecovery.GroupDue(
            dueAt,
            [
                new ReminderRecovery.DueNotificationInput(
                    minsk.UserId,
                    minsk.BrewPlanId,
                    minsk.BrewSessionId,
                    notifId,
                    dueAt
                ),
            ]
        );
        var g = Assert.Single(groupedExact);
        Assert.Null(g.BrewSessionId);
        Assert.Equal(planId, g.BrewPlanId);
        Assert.Equal(TimeSpan.Zero, Assert.Single(g.Items).Lateness);

        var both = ReminderRecovery.GroupDue(
            dueAt,
            [
                new ReminderRecovery.DueNotificationInput(
                    minsk.UserId,
                    minsk.BrewPlanId,
                    minsk.BrewSessionId,
                    notifId,
                    dueAt
                ),
                new ReminderRecovery.DueNotificationInput(
                    second.UserId,
                    second.BrewPlanId,
                    second.BrewSessionId,
                    secondNotifId,
                    second.PlannedAtUtc
                ),
            ]
        );
        Assert.Equal(2, both.Count);
        var firstGroup = Assert.Single(
            both,
            group => group.BrewPlanId == planId && group.BrewSessionId is null
        );
        Assert.Equal(notifId, Assert.Single(firstGroup.Items).NotificationId);
        var secondGroup = Assert.Single(
            both,
            group => group.BrewPlanId == secondPlanId && group.BrewSessionId is null
        );
        Assert.Equal(secondNotifId, Assert.Single(secondGroup.Items).NotificationId);
    }

    [Fact]
    public void Instant_precision_eligibility_guards_and_invalid_inputs_behave_deterministically()
    {
        var instantPlus3 = new DateTimeOffset(2026, 12, 29, 18, 30, 0, TimeSpan.FromHours(3));
        var instant = Assert.Single(
            PlanReminderSchedule.ForPlan(
                Plan(precision: "Instant", scheduledAt: instantPlus3, timeZone: "Europe/Minsk")
            )
        );
        Assert.Equal(
            new DateTimeOffset(2026, 12, 29, 15, 30, 0, TimeSpan.Zero),
            instant.PlannedAtUtc
        );
        Assert.Null(instant.BrewSessionId);
        Assert.Null(instant.StepId);

        // Non-eligible statuses / flags / missing zone or date / unknown precision -> empty (no guessing).
        Assert.Empty(
            PlanReminderSchedule.ForPlan(
                Plan(status: "Draft", scheduledOn: new DateOnly(2026, 12, 29))
            )
        );
        Assert.Empty(
            PlanReminderSchedule.ForPlan(
                Plan(status: "Started", scheduledOn: new DateOnly(2026, 12, 29))
            )
        );
        Assert.Empty(
            PlanReminderSchedule.ForPlan(
                Plan(status: "Cancelled", scheduledOn: new DateOnly(2026, 12, 29))
            )
        );
        Assert.Empty(
            PlanReminderSchedule.ForPlan(
                Plan(isArchived: true, scheduledOn: new DateOnly(2026, 12, 29))
            )
        );
        Assert.Empty(
            PlanReminderSchedule.ForPlan(
                Plan(isFrozen: true, scheduledOn: new DateOnly(2026, 12, 29))
            )
        );
        Assert.Empty(
            PlanReminderSchedule.ForPlan(
                Plan(hasStartedSession: true, scheduledOn: new DateOnly(2026, 12, 29))
            )
        );
        Assert.Empty(
            PlanReminderSchedule.ForPlan(
                Plan(globalEnabled: false, scheduledOn: new DateOnly(2026, 12, 29))
            )
        );
        Assert.Empty(PlanReminderSchedule.ForPlan(Plan(precision: "Unscheduled")));
        Assert.Empty(
            PlanReminderSchedule.ForPlan(
                Plan(precision: "Unknown", scheduledOn: new DateOnly(2026, 12, 29))
            )
        );
        Assert.Empty(
            PlanReminderSchedule.ForPlan(
                Plan(precision: "Date", scheduledOn: null, timeZone: "Europe/Minsk")
            )
        );
        Assert.Empty(
            PlanReminderSchedule.ForPlan(
                Plan(precision: "Date", scheduledOn: new DateOnly(2026, 12, 29), timeZone: null)
            )
        );
        Assert.Empty(
            PlanReminderSchedule.ForPlan(
                Plan(
                    precision: "Date",
                    scheduledOn: new DateOnly(2026, 12, 29),
                    timeZone: "Invalid/Zone_XYZ"
                )
            )
        );
        Assert.Empty(
            PlanReminderSchedule.ForPlan(
                Plan(precision: "Date", scheduledOn: DateOnly.MaxValue, timeZone: "Europe/Minsk")
            )
        );
        Assert.Empty(PlanReminderSchedule.ForPlan(Plan(precision: "Instant", scheduledAt: null)));

        // Caller errors.
        Assert.Throws<ArgumentNullException>(() => PlanReminderSchedule.ForPlan(null!));
        Assert.Throws<ArgumentException>(() =>
            PlanReminderSchedule.ForPlan(Plan() with { UserId = Guid.Empty })
        );
        Assert.Throws<ArgumentException>(() =>
            PlanReminderSchedule.ForPlan(Plan() with { BrewPlanId = Guid.Empty })
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PlanReminderSchedule.ForPlan(Plan(repeatSeconds: 0))
        );

        // Disabled global reminders with non-positive repeat returns empty without throwing.
        Assert.Empty(PlanReminderSchedule.ForPlan(Plan(globalEnabled: false, repeatSeconds: 0)));

        // Fall-back day in America/New_York (2026-11-01 -> 2026-11-02 00:00 EST = 05:00Z, 25h after 2026-11-01 00:00 EDT = 04:00Z).
        var beforeFallBack = Assert.Single(
            PlanReminderSchedule.ForPlan(
                Plan(
                    precision: "Date",
                    scheduledOn: new DateOnly(2026, 10, 31),
                    timeZone: "America/New_York"
                )
            )
        );
        var fallBackDay = Assert.Single(
            PlanReminderSchedule.ForPlan(
                Plan(
                    precision: "Date",
                    scheduledOn: new DateOnly(2026, 11, 1),
                    timeZone: "America/New_York"
                )
            )
        );
        Assert.Equal(
            new DateTimeOffset(2026, 11, 1, 4, 0, 0, TimeSpan.Zero),
            beforeFallBack.PlannedAtUtc
        );
        Assert.Equal(
            new DateTimeOffset(2026, 11, 2, 5, 0, 0, TimeSpan.Zero),
            fallBackDay.PlannedAtUtc
        );
        Assert.Equal(
            TimeSpan.FromHours(25),
            fallBackDay.PlannedAtUtc - beforeFallBack.PlannedAtUtc
        );
    }

    [Fact]
    public void RepeatSeconds_validates_inclusive_1_to_86400_when_enabled_and_preserves_disabled_precedence()
    {
        var scheduledOn = new DateOnly(2026, 12, 29);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PlanReminderSchedule.ForPlan(Plan(repeatSeconds: 0, scheduledOn: scheduledOn))
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PlanReminderSchedule.ForPlan(Plan(repeatSeconds: 86401, scheduledOn: scheduledOn))
        );

        var minRepeat = Assert.Single(
            PlanReminderSchedule.ForPlan(Plan(repeatSeconds: 1, scheduledOn: scheduledOn))
        );
        Assert.Equal(1, minRepeat.RepeatSeconds);

        var maxRepeat = Assert.Single(
            PlanReminderSchedule.ForPlan(Plan(repeatSeconds: 86400, scheduledOn: scheduledOn))
        );
        Assert.Equal(86400, maxRepeat.RepeatSeconds);

        Assert.Empty(
            PlanReminderSchedule.ForPlan(
                Plan(globalEnabled: false, repeatSeconds: 0, scheduledOn: scheduledOn)
            )
        );
        Assert.Empty(
            PlanReminderSchedule.ForPlan(
                Plan(globalEnabled: false, repeatSeconds: 86401, scheduledOn: scheduledOn)
            )
        );
    }
}
