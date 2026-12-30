using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Notifications;

namespace BrewBotApp.Application.Tests.Notifications;

public sealed class ReminderScheduleTests
{
    private static readonly Guid userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid planId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid sessionId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private static BrewSessionStepScheduler.StepScheduleNode Step(
        Guid stepId,
        int position,
        string status,
        int? plannedDurationSeconds = null,
        DateTimeOffset? estimatedStartAt = null,
        DateTimeOffset? estimatedEndAt = null,
        DateTimeOffset? actualStartAt = null,
        DateTimeOffset? actualEndAt = null
    ) =>
        new(
            stepId,
            ParentStepId: null,
            position,
            status,
            plannedDurationSeconds,
            PlannedRelativeOffsetSeconds: null,
            estimatedStartAt,
            estimatedEndAt,
            actualStartAt,
            actualEndAt
        );

    private static readonly DateTimeOffset defaultStartedAt = new(
        2026,
        12,
        29,
        9,
        30,
        0,
        TimeSpan.Zero
    );

    private static ReminderSchedule.SessionInput Input(
        IReadOnlyList<BrewSessionStepScheduler.StepScheduleNode> steps,
        string sessionStatus = "Brewing",
        bool isArchived = false,
        bool globalEnabled = true,
        bool sessionEnabled = true,
        int repeatSeconds = 300,
        Guid? mashInStepId = null,
        DateTimeOffset? startedAt = null,
        Guid? boilStepId = null,
        Guid? gravityCheckStepId = null,
        Guid? mashOutStepId = null
    ) =>
        new(
            userId,
            planId,
            sessionId,
            sessionStatus,
            isArchived,
            globalEnabled,
            sessionEnabled,
            repeatSeconds,
            startedAt ?? defaultStartedAt,
            mashInStepId,
            steps,
            boilStepId,
            gravityCheckStepId,
            mashOutStepId
        );

    [Fact]
    public void Disabled_archived_terminal_or_unknown_session_returns_empty_and_active_statuses_succeed()
    {
        var stepId = Guid.Parse("44444444-4444-4444-4444-444444444401");
        var actualStart = new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);
        var activeStep = Step(stepId, 0, "Active", 1200, actualStartAt: actualStart);

        Assert.Empty(ReminderSchedule.ForSession(Input([activeStep], globalEnabled: false)));
        Assert.Empty(ReminderSchedule.ForSession(Input([activeStep], sessionEnabled: false)));
        Assert.Empty(ReminderSchedule.ForSession(Input([activeStep], isArchived: true)));
        Assert.Empty(ReminderSchedule.ForSession(Input([activeStep], sessionStatus: "Completed")));
        Assert.Empty(ReminderSchedule.ForSession(Input([activeStep], sessionStatus: "Cancelled")));
        Assert.Empty(ReminderSchedule.ForSession(Input([activeStep], sessionStatus: "Unknown")));

        foreach (var activeStatus in new[] { "Brewing", "Fermenting", "Packaging" })
        {
            var res = ReminderSchedule.ForSession(Input([activeStep], sessionStatus: activeStatus));
            Assert.Equal(2, res.Count);
            Assert.Single(res, c => c.Kind == ReminderSchedule.KindWaterSalts);
            Assert.Single(res, c => c.Kind == ReminderSchedule.KindStepDue);
        }
    }

    [Fact]
    public void Caller_errors_reject_empty_identities_duplicate_steps_and_invalid_repeat_when_enabled()
    {
        var stepId = Guid.Parse("44444444-4444-4444-4444-444444444402");
        var validStep = Step(stepId, 0, "Pending", 600);

        Assert.Throws<ArgumentNullException>(() => ReminderSchedule.ForSession(null!));
        Assert.Throws<ArgumentNullException>(() => ReminderSchedule.ForSession(Input(null!)));
        Assert.Throws<ArgumentException>(() =>
            ReminderSchedule.ForSession(Input([validStep]) with { UserId = Guid.Empty })
        );
        Assert.Throws<ArgumentException>(() =>
            ReminderSchedule.ForSession(Input([validStep]) with { BrewPlanId = Guid.Empty })
        );
        Assert.Throws<ArgumentException>(() =>
            ReminderSchedule.ForSession(Input([validStep]) with { BrewSessionId = Guid.Empty })
        );
        Assert.Throws<ArgumentException>(() =>
            ReminderSchedule.ForSession(Input([validStep], mashInStepId: Guid.Empty))
        );
        Assert.Throws<ArgumentException>(() =>
            ReminderSchedule.ForSession(Input([Step(Guid.Empty, 0, "Pending", 600)]))
        );
        Assert.Throws<ArgumentException>(() =>
            ReminderSchedule.ForSession(Input([validStep, validStep]))
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ReminderSchedule.ForSession(Input([validStep], repeatSeconds: 0))
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ReminderSchedule.ForSession(Input([validStep], repeatSeconds: -60))
        );

        // Disabled session with non-positive repeat does not throw and returns empty.
        Assert.Empty(
            ReminderSchedule.ForSession(Input([validStep], globalEnabled: false, repeatSeconds: 0))
        );
    }

    [Fact]
    public void MashPh_fires_at_actual_start_plus_900s_for_explicit_active_or_completed_step_and_shifts_on_correction_with_same_key()
    {
        var mashStepId = Guid.Parse("55555555-5555-5555-5555-555555555501");
        var otherStepId = Guid.Parse("55555555-5555-5555-5555-555555555502");
        var actualPlus3 = new DateTimeOffset(2026, 12, 29, 9, 59, 0, TimeSpan.FromHours(3));
        var expectedPhUtc = new DateTimeOffset(2026, 12, 29, 7, 14, 0, TimeSpan.Zero);

        // 1. Explicit MashIn step (Active) with duration 2400 s -> emits WaterSalts, MashPh (07:14Z), and StepDue (07:39Z).
        var activeMash = Step(
            mashStepId,
            0,
            "Active",
            plannedDurationSeconds: 2400,
            actualStartAt: actualPlus3
        );
        var activeRes = ReminderSchedule.ForSession(Input([activeMash], mashInStepId: mashStepId));
        Assert.Equal(3, activeRes.Count);
        Assert.Single(activeRes, c => c.Kind == ReminderSchedule.KindWaterSalts);
        var phCandidate = Assert.Single(activeRes, c => c.Kind == ReminderSchedule.KindMashPh);
        var dueCandidate = Assert.Single(activeRes, c => c.Kind == ReminderSchedule.KindStepDue);
        Assert.Equal(expectedPhUtc, phCandidate.PlannedAtUtc);
        Assert.Equal(TimeSpan.Zero, phCandidate.PlannedAtUtc.Offset);
        Assert.Equal(actualPlus3.ToUniversalTime(), phCandidate.BasisActualStartAtUtc);
        Assert.Equal(900, phCandidate.DelaySeconds);
        Assert.Equal(300, phCandidate.RepeatSeconds);
        Assert.Equal(
            new DateTimeOffset(2026, 12, 29, 7, 39, 0, TimeSpan.Zero),
            dueCandidate.PlannedAtUtc
        );
        Assert.NotEqual(phCandidate.DeduplicationKey, dueCandidate.DeduplicationKey);

        // 2. Completing grain addition keeps WaterSalts + MashPh (no StepDue because step is Completed).
        var completedMash = activeMash with
        {
            Status = "Completed",
            ActualEndAt = actualPlus3.AddMinutes(3),
        };
        var completedRes = ReminderSchedule.ForSession(
            Input([completedMash], mashInStepId: mashStepId)
        );
        Assert.Equal(2, completedRes.Count);
        Assert.Single(completedRes, c => c.Kind == ReminderSchedule.KindWaterSalts);
        var completedPh = Assert.Single(completedRes, c => c.Kind == ReminderSchedule.KindMashPh);
        Assert.Equal(expectedPhUtc, completedPh.PlannedAtUtc);
        Assert.Equal(phCandidate.DeduplicationKey, completedPh.DeduplicationKey);

        // 3. Correcting actual start by +2 min shifts due by exactly +2 min with the SAME logical key.
        var correctedMash = completedMash with
        {
            ActualStartAt = actualPlus3.AddMinutes(2),
        };
        var correctedRes = ReminderSchedule.ForSession(
            Input([correctedMash], mashInStepId: mashStepId)
        );
        Assert.Equal(2, correctedRes.Count);
        var correctedPh = Assert.Single(correctedRes, c => c.Kind == ReminderSchedule.KindMashPh);
        Assert.Equal(expectedPhUtc.AddMinutes(2), correctedPh.PlannedAtUtc);
        Assert.Equal(phCandidate.DeduplicationKey, correctedPh.DeduplicationKey);

        // 4. Absent selection, missing actual start, or skipped/cancelled mash step -> NO phantom MashPh (only WaterSalts).
        Assert.DoesNotContain(
            ReminderSchedule.ForSession(Input([completedMash], mashInStepId: null)),
            c => c.Kind == ReminderSchedule.KindMashPh
        );
        Assert.DoesNotContain(
            ReminderSchedule.ForSession(Input([completedMash], mashInStepId: otherStepId)),
            c => c.Kind == ReminderSchedule.KindMashPh
        );
        var pendingWithEstimate = Step(
            mashStepId,
            0,
            "Pending",
            plannedDurationSeconds: 2400,
            estimatedStartAt: actualPlus3
        );
        Assert.DoesNotContain(
            ReminderSchedule.ForSession(Input([pendingWithEstimate], mashInStepId: mashStepId)),
            c => c.Kind == ReminderSchedule.KindMashPh
        );
        Assert.DoesNotContain(
            ReminderSchedule.ForSession(
                Input([completedMash with { Status = "Cancelled" }], mashInStepId: mashStepId)
            ),
            c => c.Kind == ReminderSchedule.KindMashPh
        );
        Assert.DoesNotContain(
            ReminderSchedule.ForSession(
                Input([completedMash with { Status = "Skipped" }], mashInStepId: mashStepId)
            ),
            c => c.Kind == ReminderSchedule.KindMashPh
        );
    }

    [Fact]
    public void ExampleD_active_step_uses_actual_start_plus_duration_over_stale_estimate_and_handles_zero_and_overflow()
    {
        var heatStepId = Guid.Parse("66666666-6666-6666-6666-666666666601");
        var restStepId = Guid.Parse("66666666-6666-6666-6666-666666666602");

        // Example D: heating estimated 5 min; user reports at 10:05Z that 72 C was reached 1 min earlier (10:04Z).
        // Subsequent active 20 min (1200 s) rest starts at 10:04Z -> ends at 10:24Z (19 min after 10:05Z report),
        // even if its EstimatedEndAt is stale (10:25Z).
        var reportTime = new DateTimeOffset(2026, 12, 29, 10, 5, 0, TimeSpan.Zero);
        var targetReached = reportTime.AddMinutes(-1); // 10:04Z
        var heatCompleted = Step(
            heatStepId,
            0,
            "Completed",
            plannedDurationSeconds: 300,
            estimatedStartAt: new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero),
            estimatedEndAt: reportTime,
            actualStartAt: new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero),
            actualEndAt: targetReached
        );
        var restActive = Step(
            restStepId,
            1,
            "Active",
            plannedDurationSeconds: 1200,
            estimatedStartAt: reportTime,
            estimatedEndAt: reportTime.AddMinutes(20), // stale estimate 10:25Z
            actualStartAt: targetReached // actual 10:04Z
        );

        var res = ReminderSchedule.ForSession(Input([heatCompleted, restActive]));
        Assert.Equal(2, res.Count);
        Assert.Single(res, c => c.Kind == ReminderSchedule.KindWaterSalts);
        var restDue = Assert.Single(res, c => c.Kind == ReminderSchedule.KindStepDue);
        Assert.Equal(restStepId, restDue.StepId);
        Assert.Equal(reportTime.AddMinutes(19), restDue.PlannedAtUtc); // 10:24Z
        Assert.Equal(1200, restDue.DelaySeconds);

        // Fallback to EstimatedEndAt ONLY when PlannedDurationSeconds is unavailable.
        var fallbackStep = Step(
            restStepId,
            1,
            "Active",
            plannedDurationSeconds: null,
            estimatedEndAt: reportTime.AddMinutes(25),
            actualStartAt: targetReached
        );
        var fallbackDue = Assert.Single(
            ReminderSchedule.ForSession(Input([fallbackStep])),
            c => c.Kind == ReminderSchedule.KindStepDue
        );
        Assert.Equal(reportTime.AddMinutes(25), fallbackDue.PlannedAtUtc);
        Assert.Null(fallbackDue.DelaySeconds);

        // Active step without actual start OR with actual end -> no StepDue (only WaterSalts).
        Assert.DoesNotContain(
            ReminderSchedule.ForSession(Input([restActive with { ActualStartAt = null }])),
            c => c.Kind == ReminderSchedule.KindStepDue
        );
        Assert.DoesNotContain(
            ReminderSchedule.ForSession(
                Input([restActive with { ActualEndAt = targetReached.AddMinutes(5) }])
            ),
            c => c.Kind == ReminderSchedule.KindStepDue
        );

        // Zero duration (0 s) is valid and distinct from timestamp overflow (no invented event).
        var zeroDurationStep = Step(
            restStepId,
            1,
            "Active",
            plannedDurationSeconds: 0,
            actualStartAt: targetReached
        );
        var zeroDue = Assert.Single(
            ReminderSchedule.ForSession(Input([zeroDurationStep])),
            c => c.Kind == ReminderSchedule.KindStepDue
        );
        Assert.Equal(targetReached, zeroDue.PlannedAtUtc);
        Assert.Equal(0, zeroDue.DelaySeconds);

        var overflowStep = Step(
            restStepId,
            1,
            "Active",
            plannedDurationSeconds: 3600,
            actualStartAt: DateTimeOffset.MaxValue.AddSeconds(-10)
        );
        Assert.DoesNotContain(
            ReminderSchedule.ForSession(Input([overflowStep])),
            c => c.Kind == ReminderSchedule.KindStepDue
        );
        Assert.DoesNotContain(
            ReminderSchedule.ForSession(Input([overflowStep], mashInStepId: restStepId)),
            c => c.Kind is ReminderSchedule.KindStepDue or ReminderSchedule.KindMashPh
        );
    }

    [Fact]
    public void RepeatSeconds_validates_inclusive_1_to_86400_when_enabled_and_preserves_disabled_precedence()
    {
        var stepId = Guid.Parse("77777777-7777-7777-7777-777777777701");
        var activeStep = Step(
            stepId,
            0,
            "Active",
            plannedDurationSeconds: 600,
            actualStartAt: new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero)
        );

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ReminderSchedule.ForSession(Input([activeStep], repeatSeconds: 0))
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ReminderSchedule.ForSession(Input([activeStep], repeatSeconds: 86401))
        );

        var minRes = ReminderSchedule.ForSession(Input([activeStep], repeatSeconds: 1));
        Assert.Equal(2, minRes.Count);
        Assert.All(minRes, c => Assert.Equal(1, c.RepeatSeconds));

        var maxRes = ReminderSchedule.ForSession(Input([activeStep], repeatSeconds: 86400));
        Assert.Equal(2, maxRes.Count);
        Assert.All(maxRes, c => Assert.Equal(86400, c.RepeatSeconds));

        Assert.Empty(
            ReminderSchedule.ForSession(
                Input([activeStep], globalEnabled: false, sessionEnabled: true, repeatSeconds: 0)
            )
        );
        Assert.Empty(
            ReminderSchedule.ForSession(
                Input(
                    [activeStep],
                    globalEnabled: false,
                    sessionEnabled: true,
                    repeatSeconds: 86401
                )
            )
        );
        Assert.Empty(
            ReminderSchedule.ForSession(
                Input([activeStep], globalEnabled: true, sessionEnabled: false, repeatSeconds: 0)
            )
        );
        Assert.Empty(
            ReminderSchedule.ForSession(
                Input(
                    [activeStep],
                    globalEnabled: true,
                    sessionEnabled: false,
                    repeatSeconds: 86401
                )
            )
        );
    }

    [Fact]
    public void EstimatedEndAt_fallback_requires_normalized_end_at_or_after_actual_start_and_preserves_other_kinds_and_duration()
    {
        var stepId = Guid.Parse("77777777-7777-7777-7777-777777777702");
        var actualStart = new DateTimeOffset(2026, 12, 29, 10, 4, 0, TimeSpan.Zero).AddTicks(
            1_234_567
        );
        var normalizedStart = new DateTimeOffset(2026, 12, 29, 10, 4, 0, TimeSpan.Zero).AddTicks(
            1_234_560
        );

        // Before actual start -> no StepDue.
        var beforeStep = Step(
            stepId,
            0,
            "Active",
            plannedDurationSeconds: null,
            estimatedEndAt: actualStart.AddMinutes(-5),
            actualStartAt: actualStart
        );
        Assert.DoesNotContain(
            ReminderSchedule.ForSession(Input([beforeStep])),
            c => c.Kind == ReminderSchedule.KindStepDue
        );

        // Previous microsecond (100 ns below normalizedStart) -> no StepDue.
        var prevMicroStep = beforeStep with
        {
            EstimatedEndAt = normalizedStart.AddTicks(-1),
        };
        Assert.DoesNotContain(
            ReminderSchedule.ForSession(Input([prevMicroStep])),
            c => c.Kind == ReminderSchedule.KindStepDue
        );

        // Same-microsecond boundary: raw end < raw start by 500 ns, but normalized end == normalized start -> emits StepDue.
        var sameMicroStep = beforeStep with
        {
            EstimatedEndAt = actualStart.AddTicks(-5),
        };
        var sameMicroDue = Assert.Single(
            ReminderSchedule.ForSession(Input([sameMicroStep])),
            c => c.Kind == ReminderSchedule.KindStepDue
        );
        Assert.Equal(normalizedStart, sameMicroDue.PlannedAtUtc);
        Assert.Equal(normalizedStart, sameMicroDue.BasisActualStartAtUtc);
        Assert.Null(sameMicroDue.DelaySeconds);

        // Equal -> emits StepDue.
        var equalDue = Assert.Single(
            ReminderSchedule.ForSession(Input([beforeStep with { EstimatedEndAt = actualStart }])),
            c => c.Kind == ReminderSchedule.KindStepDue
        );
        Assert.Equal(normalizedStart, equalDue.PlannedAtUtc);
        Assert.Null(equalDue.DelaySeconds);

        // After -> emits StepDue.
        var afterEnd = actualStart.AddMinutes(10);
        var afterDue = Assert.Single(
            ReminderSchedule.ForSession(Input([beforeStep with { EstimatedEndAt = afterEnd }])),
            c => c.Kind == ReminderSchedule.KindStepDue
        );
        Assert.Equal(normalizedStart.AddMinutes(10), afterDue.PlannedAtUtc);
        Assert.Null(afterDue.DelaySeconds);

        // Independent candidate kinds on the selected active step still emit when StepDue is suppressed.
        var independentRes = ReminderSchedule.ForSession(
            Input([beforeStep], mashInStepId: stepId, boilStepId: stepId)
        );
        Assert.DoesNotContain(independentRes, c => c.Kind == ReminderSchedule.KindStepDue);
        Assert.Single(independentRes, c => c.Kind == ReminderSchedule.KindWaterSalts);
        var mashPh = Assert.Single(independentRes, c => c.Kind == ReminderSchedule.KindMashPh);
        Assert.Equal(normalizedStart.AddSeconds(900), mashPh.PlannedAtUtc);
        var boilGravity = Assert.Single(
            independentRes,
            c => c.Kind == ReminderSchedule.KindBoilGravity
        );
        Assert.Equal(normalizedStart, boilGravity.PlannedAtUtc);
        Assert.Equal(normalizedStart, boilGravity.BasisActualStartAtUtc);
        Assert.Null(boilGravity.DelaySeconds);

        // Explicit planned duration is preserved even when stale EstimatedEndAt precedes actualStart.
        var explicitDurationStep = beforeStep with
        {
            PlannedDurationSeconds = 1200,
        };
        var explicitDue = Assert.Single(
            ReminderSchedule.ForSession(Input([explicitDurationStep])),
            c => c.Kind == ReminderSchedule.KindStepDue
        );
        Assert.Equal(normalizedStart.AddSeconds(1200), explicitDue.PlannedAtUtc);
        Assert.Equal(1200, explicitDue.DelaySeconds);
    }
}
