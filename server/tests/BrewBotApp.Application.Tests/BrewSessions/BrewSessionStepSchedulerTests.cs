using BrewBotApp.Application.BrewSessions;

namespace BrewBotApp.Application.Tests.BrewSessions;

public sealed class BrewSessionStepSchedulerTests
{
    private static readonly DateTimeOffset t0 = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ComputeInitialEstimates_chains_root_steps_handles_unknown_durations_and_child_offsets()
    {
        var root1 = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var child1A = Guid.Parse("00000000-0000-0000-0000-000000000011");
        var child1B = Guid.Parse("00000000-0000-0000-0000-000000000012");
        var root2 = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var root3 = Guid.Parse("00000000-0000-0000-0000-000000000003");
        var root4 = Guid.Parse("00000000-0000-0000-0000-000000000004");

        var nodes = new[]
        {
            // Root 1: Mash 60m
            new BrewSessionStepScheduler.StepScheduleNode(
                root1,
                null,
                0,
                "Pending",
                3600,
                null,
                null,
                null,
                null,
                null
            ),
            // Child 1A: offset 15m, dur 5m -> t0+15m .. t0+20m
            new BrewSessionStepScheduler.StepScheduleNode(
                child1A,
                root1,
                0,
                "Pending",
                300,
                900,
                null,
                null,
                null,
                null
            ),
            // Child 1B: no offset, dur 10m -> chains after child1A (t0+20m .. t0+30m)
            new BrewSessionStepScheduler.StepScheduleNode(
                child1B,
                root1,
                1,
                "Pending",
                600,
                null,
                null,
                null,
                null,
                null
            ),
            // Root 2: Heat to 72C, dur 5m -> t0+60m .. t0+65m
            new BrewSessionStepScheduler.StepScheduleNode(
                root2,
                null,
                1,
                "Pending",
                300,
                null,
                null,
                null,
                null,
                null
            ),
            // Root 3: Open-ended wait (null duration) -> EstimatedStart = t0+65m, EstimatedEnd = null
            new BrewSessionStepScheduler.StepScheduleNode(
                root3,
                null,
                2,
                "Pending",
                null,
                null,
                null,
                null,
                null,
                null
            ),
            // Root 4: Follows unknown-duration Root 3 -> both EstimatedStart and EstimatedEnd are null
            new BrewSessionStepScheduler.StepScheduleNode(
                root4,
                null,
                3,
                "Pending",
                1200,
                null,
                null,
                null,
                null,
                null
            ),
        };

        var estimates = BrewSessionStepScheduler
            .ComputeInitialEstimates(t0, nodes)
            .ToDictionary(e => e.StepId);

        Assert.Equal(t0, estimates[root1].EstimatedStartAt);
        Assert.Equal(t0.AddHours(1), estimates[root1].EstimatedEndAt);

        Assert.Equal(t0.AddMinutes(15), estimates[child1A].EstimatedStartAt);
        Assert.Equal(t0.AddMinutes(20), estimates[child1A].EstimatedEndAt);

        Assert.Equal(t0.AddMinutes(20), estimates[child1B].EstimatedStartAt);
        Assert.Equal(t0.AddMinutes(30), estimates[child1B].EstimatedEndAt);

        Assert.Equal(t0.AddMinutes(60), estimates[root2].EstimatedStartAt);
        Assert.Equal(t0.AddMinutes(65), estimates[root2].EstimatedEndAt);

        Assert.Equal(t0.AddMinutes(65), estimates[root3].EstimatedStartAt);
        Assert.Null(estimates[root3].EstimatedEndAt);

        Assert.Null(estimates[root4].EstimatedStartAt);
        Assert.Null(estimates[root4].EstimatedEndAt);
    }

    [Fact]
    public void RecalculateDependentEstimates_rebuilds_pending_steps_from_example_d_actual_time_without_mutating_completed_or_active_steps()
    {
        var rest62 = Guid.Parse("00000000-0000-0000-0000-000000000101");
        var heat72 = Guid.Parse("00000000-0000-0000-0000-000000000102");
        var rest72 = Guid.Parse("00000000-0000-0000-0000-000000000103");
        var rest72Child = Guid.Parse("00000000-0000-0000-0000-000000000104");
        var skippedStep = Guid.Parse("00000000-0000-0000-0000-000000000105");
        var boil = Guid.Parse("00000000-0000-0000-0000-000000000106");

        // Example D:
        // rest62 Completed 10:00..10:40
        // heat72 Completed 10:40..10:44 (user reported "reached 72C one minute ago" at 10:45 -> 10:44)
        // rest72 Active starting at 10:44 with duration 20m -> EstimatedEndAt = 11:04
        // skippedStep Skipped -> must preserve its own timestamps and not break downstream or stay untouched
        // boil Pending (60m) -> should start at 11:04 (after rest72; skippedStep has no actual/est end so cursor stays 11:04 or uses skipped)
        var origSkipEst = t0.AddMinutes(999);
        var nodes = new[]
        {
            new BrewSessionStepScheduler.StepScheduleNode(
                rest62,
                null,
                0,
                "Completed",
                2400,
                null,
                t0,
                t0.AddMinutes(40),
                t0,
                t0.AddMinutes(40)
            ),
            new BrewSessionStepScheduler.StepScheduleNode(
                heat72,
                null,
                1,
                "Completed",
                300,
                null,
                t0.AddMinutes(40),
                t0.AddMinutes(45),
                t0.AddMinutes(40),
                t0.AddMinutes(44)
            ),
            new BrewSessionStepScheduler.StepScheduleNode(
                rest72,
                null,
                2,
                "Active",
                1200,
                null,
                t0.AddMinutes(44),
                t0.AddMinutes(64),
                t0.AddMinutes(44),
                null
            ),
            new BrewSessionStepScheduler.StepScheduleNode(
                rest72Child,
                rest72,
                0,
                "Pending",
                null,
                600,
                null,
                null,
                null,
                null
            ),
            new BrewSessionStepScheduler.StepScheduleNode(
                skippedStep,
                null,
                3,
                "Skipped",
                600,
                null,
                origSkipEst,
                origSkipEst.AddMinutes(10),
                null,
                null
            ),
            new BrewSessionStepScheduler.StepScheduleNode(
                boil,
                null,
                4,
                "Pending",
                3600,
                null,
                t0.AddMinutes(75),
                t0.AddMinutes(135),
                null,
                null
            ),
        };

        var estimates = BrewSessionStepScheduler
            .RecalculateDependentEstimates(nodes)
            .ToDictionary(e => e.StepId);

        // Completed/Active/Skipped keep their existing EstimatedStartAt/EstimatedEndAt untouched
        Assert.Equal(t0.AddMinutes(45), estimates[heat72].EstimatedEndAt);
        Assert.Equal(t0.AddMinutes(64), estimates[rest72].EstimatedEndAt);
        Assert.Equal(origSkipEst, estimates[skippedStep].EstimatedStartAt);

        // Pending child anchored off Active parent's ActualStartAt (10:44) + 10m = 10:54
        Assert.Equal(t0.AddMinutes(54), estimates[rest72Child].EstimatedStartAt);
        Assert.Null(estimates[rest72Child].EstimatedEndAt);

        // Pending boil cascades from rest72's EstimatedEndAt (11:04) -> 11:04..12:04 (ignoring Skipped step!)
        Assert.Equal(t0.AddMinutes(64), estimates[boil].EstimatedStartAt);
        Assert.Equal(t0.AddMinutes(124), estimates[boil].EstimatedEndAt);
    }

    [Fact]
    public void Pending_unknown_duration_clears_downstream_stale_estimates_and_handles_grandchildren_empty_and_duplicate_ids()
    {
        // Empty input returns empty
        Assert.Empty(BrewSessionStepScheduler.ComputeInitialEstimates(t0, []));
        Assert.Empty(BrewSessionStepScheduler.RecalculateDependentEstimates([]));

        // Pending root with null duration clears downstream stale EstimatedStartAt; grandchild inherits parent anchor
        var root1 = Guid.NewGuid();
        var child1 = Guid.NewGuid();
        var grandChild1 = Guid.NewGuid();
        var root2 = Guid.NewGuid();

        var nodes = new[]
        {
            new BrewSessionStepScheduler.StepScheduleNode(
                root1,
                null,
                0,
                "Pending",
                null,
                null,
                t0,
                t0.AddMinutes(10),
                null,
                null
            ),
            new BrewSessionStepScheduler.StepScheduleNode(
                child1,
                root1,
                0,
                "Pending",
                300,
                null,
                t0,
                t0.AddMinutes(5),
                null,
                null
            ),
            new BrewSessionStepScheduler.StepScheduleNode(
                grandChild1,
                child1,
                0,
                "Pending",
                60,
                120,
                t0.AddMinutes(2),
                t0.AddMinutes(3),
                null,
                null
            ),
            new BrewSessionStepScheduler.StepScheduleNode(
                root2,
                null,
                1,
                "Pending",
                600,
                null,
                t0.AddMinutes(30),
                t0.AddMinutes(40),
                null,
                null
            ),
        };

        var recalc = BrewSessionStepScheduler
            .RecalculateDependentEstimates(nodes)
            .ToDictionary(e => e.StepId);

        Assert.Equal(t0, recalc[root1].EstimatedStartAt);
        Assert.Null(recalc[root1].EstimatedEndAt);
        Assert.Equal(t0, recalc[child1].EstimatedStartAt);
        Assert.Equal(t0.AddMinutes(5), recalc[child1].EstimatedEndAt);
        Assert.Equal(t0.AddMinutes(2), recalc[grandChild1].EstimatedStartAt);
        Assert.Equal(t0.AddMinutes(3), recalc[grandChild1].EstimatedEndAt);

        // Stale root2 estimate must be cleared to null because prior root1 has null duration!
        Assert.Null(recalc[root2].EstimatedStartAt);
        Assert.Null(recalc[root2].EstimatedEndAt);

        // Defensive duplicate StepId / self-parent does not cause infinite recursion
        var dupId = Guid.NewGuid();
        var dupInitial = BrewSessionStepScheduler.ComputeInitialEstimates(
            t0,
            [
                new BrewSessionStepScheduler.StepScheduleNode(
                    dupId,
                    null,
                    0,
                    "Pending",
                    60,
                    null,
                    null,
                    null,
                    null,
                    null
                ),
                new BrewSessionStepScheduler.StepScheduleNode(
                    dupId,
                    dupId,
                    1,
                    "Pending",
                    60,
                    null,
                    null,
                    null,
                    null,
                    null
                ),
            ]
        );
        Assert.Equal(2, dupInitial.Count);
        Assert.All(dupInitial, e => Assert.Equal(dupId, e.StepId));

        var dupRecalc = BrewSessionStepScheduler.RecalculateDependentEstimates([
            new BrewSessionStepScheduler.StepScheduleNode(
                dupId,
                null,
                0,
                "Pending",
                60,
                null,
                t0,
                t0.AddMinutes(1),
                null,
                null
            ),
            new BrewSessionStepScheduler.StepScheduleNode(
                dupId,
                dupId,
                1,
                "Pending",
                60,
                null,
                null,
                null,
                null,
                null
            ),
        ]);
        Assert.Equal(2, dupRecalc.Count);
        Assert.All(dupRecalc, e => Assert.Equal(dupId, e.StepId));
    }

    private static BrewSessionStepScheduler.StepScheduleNode Node(
        Guid id,
        Guid? parent,
        int position,
        string status,
        int? duration,
        int? offset,
        DateTimeOffset? estStart = null,
        DateTimeOffset? estEnd = null,
        DateTimeOffset? actStart = null,
        DateTimeOffset? actEnd = null
    ) => new(id, parent, position, status, duration, offset, estStart, estEnd, actStart, actEnd);

    [Fact]
    public void Point_offset_child_does_not_break_sequential_chain_in_initial_and_recalculated_estimates()
    {
        var root = Guid.Parse("00000000-0000-0000-0000-000000000201");
        var point = Guid.Parse("00000000-0000-0000-0000-000000000202");
        var seq = Guid.Parse("00000000-0000-0000-0000-000000000203");

        var pending = new[]
        {
            Node(root, null, 0, "Pending", 3600, null),
            Node(point, root, 0, "Pending", null, 600),
            Node(seq, root, 1, "Pending", 300, null),
        };

        var initial = BrewSessionStepScheduler
            .ComputeInitialEstimates(t0, pending)
            .ToDictionary(e => e.StepId);
        Assert.Equal(t0.AddMinutes(10), initial[point].EstimatedStartAt);
        Assert.Null(initial[point].EstimatedEndAt);
        Assert.Equal(t0, initial[seq].EstimatedStartAt);
        Assert.Equal(t0.AddMinutes(5), initial[seq].EstimatedEndAt);

        foreach (var pointStatus in new[] { "Pending", "Active", "Completed" })
        {
            var nodes = new[]
            {
                Node(root, null, 0, "Active", 3600, null, t0, t0.AddHours(1), t0, null),
                Node(
                    point,
                    root,
                    0,
                    pointStatus,
                    null,
                    600,
                    t0.AddMinutes(10),
                    null,
                    pointStatus == "Pending" ? null : t0.AddMinutes(10),
                    pointStatus == "Completed" ? t0.AddMinutes(10) : null
                ),
                Node(seq, root, 1, "Pending", 300, null),
            };
            var recalculated = BrewSessionStepScheduler
                .RecalculateDependentEstimates(nodes)
                .ToDictionary(e => e.StepId);
            Assert.Equal(t0, recalculated[seq].EstimatedStartAt);
            Assert.Equal(t0.AddMinutes(5), recalculated[seq].EstimatedEndAt);
        }
    }

    [Fact]
    public void Extreme_dates_do_not_throw_and_yield_null_estimates()
    {
        var root = Guid.Parse("00000000-0000-0000-0000-000000000301");
        var child = Guid.Parse("00000000-0000-0000-0000-000000000302");
        var nodes = new[]
        {
            Node(root, null, 0, "Pending", int.MaxValue, null),
            Node(child, root, 0, "Pending", int.MaxValue, int.MaxValue),
        };

        var estimates = BrewSessionStepScheduler
            .ComputeInitialEstimates(DateTimeOffset.MaxValue.AddDays(-1), nodes)
            .ToDictionary(e => e.StepId);
        Assert.Null(estimates[root].EstimatedEndAt);
        Assert.Null(estimates[child].EstimatedStartAt);

        var recalculated = BrewSessionStepScheduler.RecalculateDependentEstimates([
            Node(
                root,
                null,
                0,
                "Active",
                int.MaxValue,
                null,
                DateTimeOffset.MaxValue.AddDays(-1),
                null,
                DateTimeOffset.MaxValue.AddDays(-1),
                null
            ),
        ]);
        Assert.Single(recalculated);
    }
}
