using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Notifications;

namespace BrewBotApp.Application.Tests.Notifications;

public sealed class ReminderCheckpointTests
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

    [Fact]
    public void WaterSalts_is_always_scheduled_at_session_start_even_with_zero_steps_and_empty_selected_ids_throw()
    {
        var startedAtPlus3 = new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.FromHours(3));
        var expectedUtc = new DateTimeOffset(2026, 12, 29, 7, 0, 0, TimeSpan.Zero);

        var input = new ReminderSchedule.SessionInput(
            userId,
            planId,
            sessionId,
            "Brewing",
            IsArchived: false,
            GlobalRemindersEnabled: true,
            SessionRemindersEnabled: true,
            RepeatSeconds: 300,
            StartedAt: startedAtPlus3,
            MashInStepId: null,
            Steps: []
        );

        var res = ReminderSchedule.ForSession(input);
        var salts = Assert.Single(res);
        Assert.Equal(ReminderSchedule.KindWaterSalts, salts.Kind);
        Assert.Equal(sessionId, salts.BrewSessionId);
        Assert.Null(salts.StepId);
        Assert.Equal(expectedUtc, salts.PlannedAtUtc);
        Assert.Equal(TimeSpan.Zero, salts.PlannedAtUtc.Offset);
        Assert.Equal(expectedUtc, salts.BasisActualStartAtUtc);
        Assert.Null(salts.DelaySeconds);
        Assert.Equal(300, salts.RepeatSeconds);

        // Empty selected IDs rejected as caller errors.
        Assert.Throws<ArgumentException>(() =>
            ReminderSchedule.ForSession(input with { BoilStepId = Guid.Empty })
        );
        Assert.Throws<ArgumentException>(() =>
            ReminderSchedule.ForSession(input with { GravityCheckStepId = Guid.Empty })
        );
        Assert.Throws<ArgumentException>(() =>
            ReminderSchedule.ForSession(input with { MashOutStepId = Guid.Empty })
        );
    }

    [Fact]
    public void BoilGravity_and_FinalWortGravity_require_explicit_selection_and_actual_timestamps_only()
    {
        var boilId = Guid.Parse("77777777-7777-7777-7777-777777777701");
        var chillId = Guid.Parse("77777777-7777-7777-7777-777777777702");
        var unknownId = Guid.Parse("77777777-7777-7777-7777-777777777799");
        var startedAt = new DateTimeOffset(2026, 12, 29, 9, 0, 0, TimeSpan.Zero);
        var boilStart = new DateTimeOffset(2026, 12, 29, 10, 30, 0, TimeSpan.Zero);
        var chillEnd = new DateTimeOffset(2026, 12, 29, 11, 50, 0, TimeSpan.Zero);

        var activeBoil = Step(
            boilId,
            0,
            "Active",
            plannedDurationSeconds: 3600,
            actualStartAt: boilStart
        );
        var completedChill = Step(
            chillId,
            1,
            "Completed",
            plannedDurationSeconds: 900,
            actualStartAt: boilStart.AddMinutes(60),
            actualEndAt: chillEnd
        );

        var input = new ReminderSchedule.SessionInput(
            userId,
            planId,
            sessionId,
            "Brewing",
            IsArchived: false,
            GlobalRemindersEnabled: true,
            SessionRemindersEnabled: true,
            RepeatSeconds: 300,
            StartedAt: startedAt,
            MashInStepId: null,
            Steps: [activeBoil, completedChill],
            BoilStepId: boilId,
            GravityCheckStepId: chillId
        );

        var res = ReminderSchedule.ForSession(input);
        var boilGrav = Assert.Single(res, c => c.Kind == ReminderSchedule.KindBoilGravity);
        var finalGrav = Assert.Single(res, c => c.Kind == ReminderSchedule.KindFinalWortGravity);
        var boilDue = Assert.Single(res, c => c.Kind == ReminderSchedule.KindStepDue);
        Assert.Equal(boilId, boilGrav.StepId);
        Assert.Equal(boilStart, boilGrav.PlannedAtUtc);
        Assert.Equal(boilStart, boilGrav.BasisActualStartAtUtc);
        Assert.Null(boilGrav.DelaySeconds);
        Assert.NotEqual(boilGrav.DeduplicationKey, boilDue.DeduplicationKey);

        Assert.Equal(chillId, finalGrav.StepId);
        Assert.Equal(chillEnd, finalGrav.PlannedAtUtc);
        Assert.Null(finalGrav.DelaySeconds);

        // Completed boil keeps BoilGravity; active gravity-check (no ActualEndAt) does NOT emit FinalWortGravity.
        var completedBoil = activeBoil with
        {
            Status = "Completed",
            ActualEndAt = boilStart.AddMinutes(60),
        };
        var activeChill = completedChill with { Status = "Active", ActualEndAt = null };
        var res2 = ReminderSchedule.ForSession(input with { Steps = [completedBoil, activeChill] });
        Assert.Single(res2, c => c.Kind == ReminderSchedule.KindBoilGravity);
        Assert.DoesNotContain(res2, c => c.Kind == ReminderSchedule.KindFinalWortGravity);

        // Unknown selection, pending/skipped/cancelled steps, or missing actual timestamps -> no fabricated checkpoints.
        var resNone = ReminderSchedule.ForSession(
            input with
            {
                Steps =
                [
                    activeBoil with
                    {
                        Status = "Pending",
                        ActualStartAt = null,
                    },
                    completedChill with
                    {
                        Status = "Skipped",
                    },
                ],
            }
        );
        Assert.DoesNotContain(resNone, c => c.Kind == ReminderSchedule.KindBoilGravity);
        Assert.DoesNotContain(resNone, c => c.Kind == ReminderSchedule.KindFinalWortGravity);

        var resUnknown = ReminderSchedule.ForSession(
            input with
            {
                BoilStepId = unknownId,
                GravityCheckStepId = unknownId,
            }
        );
        Assert.DoesNotContain(resUnknown, c => c.Kind == ReminderSchedule.KindBoilGravity);
        Assert.DoesNotContain(resUnknown, c => c.Kind == ReminderSchedule.KindFinalWortGravity);
    }

    [Fact]
    public void IodineTest_fires_600s_before_pending_mashout_estimated_start_across_midnight_and_clears_once_started()
    {
        var mashOutId = Guid.Parse("88888888-8888-8888-8888-888888888801");
        var startedAt = new DateTimeOffset(2026, 12, 29, 23, 0, 0, TimeSpan.Zero);
        var mashOutEst = new DateTimeOffset(2026, 12, 30, 0, 5, 0, TimeSpan.Zero); // 00:05Z -> iodine at 23:55Z prior day!

        var pendingMashOut = Step(
            mashOutId,
            0,
            "Pending",
            plannedDurationSeconds: 600,
            estimatedStartAt: mashOutEst
        );

        var input = new ReminderSchedule.SessionInput(
            userId,
            planId,
            sessionId,
            "Brewing",
            IsArchived: false,
            GlobalRemindersEnabled: true,
            SessionRemindersEnabled: true,
            RepeatSeconds: 300,
            StartedAt: startedAt,
            MashInStepId: null,
            Steps: [pendingMashOut],
            MashOutStepId: mashOutId
        );

        var res = ReminderSchedule.ForSession(input);
        var iodine = Assert.Single(res, c => c.Kind == ReminderSchedule.KindIodineTest);
        Assert.Equal(mashOutId, iodine.StepId);
        Assert.Equal(
            new DateTimeOffset(2026, 12, 29, 23, 55, 0, TimeSpan.Zero),
            iodine.PlannedAtUtc
        );
        Assert.Null(iodine.DelaySeconds); // no negative delay stored!
        Assert.Null(iodine.BasisActualStartAtUtc);

        // Recomputing on estimate correction shifts due by exact delta with SAME logical key.
        var shifted = ReminderSchedule.ForSession(
            input with
            {
                Steps = [pendingMashOut with { EstimatedStartAt = mashOutEst.AddMinutes(4) }],
            }
        );
        var shiftedIodine = Assert.Single(shifted, c => c.Kind == ReminderSchedule.KindIodineTest);
        Assert.Equal(iodine.PlannedAtUtc.AddMinutes(4), shiftedIodine.PlannedAtUtc);
        Assert.Equal(iodine.DeduplicationKey, shiftedIodine.DeduplicationKey);

        // No iodine prompt once mash-out has actually started, or if skipped/cancelled, or underflow/missing estimate.
        var activeMashOut = pendingMashOut with
        {
            Status = "Active",
            ActualStartAt = mashOutEst,
        };
        Assert.DoesNotContain(
            ReminderSchedule.ForSession(input with { Steps = [activeMashOut] }),
            c => c.Kind == ReminderSchedule.KindIodineTest
        );
        Assert.DoesNotContain(
            ReminderSchedule.ForSession(
                input with
                {
                    Steps = [pendingMashOut with { EstimatedStartAt = null }],
                }
            ),
            c => c.Kind == ReminderSchedule.KindIodineTest
        );
        Assert.DoesNotContain(
            ReminderSchedule.ForSession(
                input with
                {
                    Steps =
                    [
                        pendingMashOut with
                        {
                            EstimatedStartAt = DateTimeOffset.MinValue.AddSeconds(60),
                        },
                    ],
                }
            ),
            c => c.Kind == ReminderSchedule.KindIodineTest
        );
    }

    [Fact]
    public void Coinciding_events_emit_distinct_keys_in_deterministic_order()
    {
        var boilStepId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa05");
        var startedAt = new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);
        var activeBoilAtSameInstant = Step(
            boilStepId,
            0,
            "Active",
            plannedDurationSeconds: 0,
            estimatedStartAt: startedAt,
            estimatedEndAt: startedAt,
            actualStartAt: startedAt
        );

        var res = ReminderSchedule.ForSession(
            new ReminderSchedule.SessionInput(
                userId,
                planId,
                sessionId,
                "Brewing",
                IsArchived: false,
                GlobalRemindersEnabled: true,
                SessionRemindersEnabled: true,
                RepeatSeconds: 300,
                StartedAt: startedAt,
                MashInStepId: null,
                Steps: [activeBoilAtSameInstant],
                BoilStepId: boilStepId
            )
        );

        Assert.Equal(3, res.Count);
        // All 3 coincide at 10:00:00Z -> ordered deterministically by DeduplicationKey (Ordinal):
        // BoilGravity:... < StepDue:... < WaterSalts:...
        Assert.Equal(
            [
                ReminderSchedule.KindBoilGravity,
                ReminderSchedule.KindStepDue,
                ReminderSchedule.KindWaterSalts,
            ],
            res.Select(c => c.Kind).ToArray()
        );
        Assert.Equal(
            3,
            res.Select(c => c.DeduplicationKey).Distinct(StringComparer.Ordinal).Count()
        );
    }
}
