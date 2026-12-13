using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionProgressReadRepositoryTests
{
    private static readonly Guid ownerId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid otherOwnerId = Guid.Parse("10000000-0000-0000-0000-000000000002");
    private static readonly Guid planId = Guid.Parse("20000000-0000-0000-0000-000000000001");
    private static readonly Guid revId = Guid.Parse("20000000-0000-0000-0000-000000000002");
    private static readonly Guid sessionId = Guid.Parse("20000000-0000-0000-0000-000000000003");
    private static readonly Guid archivedSessionId = Guid.Parse(
        "20000000-0000-0000-0000-000000000004"
    );
    private static readonly DateTimeOffset t0 = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Boundary_guards_reject_null_deps_empty_ids_and_cancellation()
    {
        var uow = new RepositoryTestUnitOfWork();
        var time = new FixedTimeProvider(t0);

        Assert.Throws<ArgumentNullException>(() =>
            new BrewSessionProgressReadRepository(null!, time)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewSessionProgressReadRepository(uow, null!)
        );

        var repo = new BrewSessionProgressReadRepository(uow, time);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetSessionProgressAsync(
                ownerId,
                new BrewSessionProgressQuery(sessionId),
                cts.Token
            )
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetSessionProgressAsync(Guid.Empty, new BrewSessionProgressQuery(sessionId))
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.GetSessionProgressAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetSessionProgressAsync(ownerId, new BrewSessionProgressQuery(Guid.Empty))
        );
    }

    [Fact]
    public async Task GetSessionProgressAsync_computes_elapsed_remaining_overdue_next_steps_and_enforces_guards()
    {
        var uow = new RepositoryTestUnitOfWork();
        var planStep1 = Guid.NewGuid();
        var planStep2 = Guid.NewGuid();
        var planStep3 = Guid.NewGuid();
        var planStep4 = Guid.NewGuid();

        var step1Id = Guid.NewGuid();
        var step2Id = Guid.NewGuid();
        var step3Id = Guid.NewGuid();
        var step4Id = Guid.NewGuid();

        uow.RegisterTable([
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Name = "Morning Pilsner",
                Status = "Brewing",
                StartedAt = t0,
                ConcurrencyVersion = 3L,
            },
            new BrewSessionRow
            {
                Id = archivedSessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Name = "Archived",
                Status = "Completed",
                StartedAt = t0.AddDays(-2),
                CompletedAt = t0.AddDays(-2).AddHours(3),
                ArchivedAt = t0.AddDays(-1),
                ConcurrencyVersion = 2L,
            },
        ]);
        uow.RegisterTable([
            new BrewPlanRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                NameSnapshot = "Pilsner Plan v1",
            },
        ]);
        uow.RegisterTable([
            new BrewPlanStepRow
            {
                Id = planStep1,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Kind = "Timed",
                Position = 0,
                Name = "Mash 62C",
                Description = "Hold 62C",
                DurationSeconds = 2400,
                TemperatureMinC = 61m,
                TemperatureMaxC = 63m,
                PhMin = 5.2m,
                PhMax = 5.4m,
                ExpectedMeasurement = "PH",
            },
            new BrewPlanStepRow
            {
                Id = planStep2,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Kind = "Heating",
                Position = 1,
                Name = "Heat to 72C",
                DurationSeconds = 300,
                TemperatureMinC = 72m,
                TemperatureMaxC = 72m,
                ExpectedMeasurement = "Temperature",
            },
            new BrewPlanStepRow
            {
                Id = planStep3,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                ParentStepId = planStep2,
                Kind = "Measurement",
                Position = 0,
                Name = "Verify 72C",
                RelativeOffsetSeconds = 240,
                ExpectedMeasurement = "Temperature",
            },
            new BrewPlanStepRow
            {
                Id = planStep4,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Kind = "Timed",
                Position = 2,
                Name = "Rest 72C",
                DurationSeconds = 1200,
            },
        ]);
        uow.RegisterTable([
            new BrewSessionStepRow
            {
                Id = step1Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                PlanStepId = planStep1,
                Kind = "Timed",
                NameSnapshot = "Mash 62C",
                Position = 0,
                Status = "Completed",
                ConcurrencyVersion = 2L,
                EstimatedStartAt = t0,
                EstimatedEndAt = t0.AddMinutes(40),
                ActualStartAt = t0,
                ActualEndAt = t0.AddMinutes(41),
                ConfirmedAt = t0.AddMinutes(41),
            },
            new BrewSessionStepRow
            {
                Id = step2Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                PlanStepId = planStep2,
                Kind = "Heating",
                NameSnapshot = "Heat to 72C",
                Position = 1,
                Status = "Active",
                ConcurrencyVersion = 2L,
                EstimatedStartAt = t0.AddMinutes(41),
                EstimatedEndAt = t0.AddMinutes(46),
                ActualStartAt = t0.AddMinutes(41),
                ConfirmedAt = t0.AddMinutes(41),
            },
            new BrewSessionStepRow
            {
                Id = step3Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                PlanStepId = planStep3,
                ParentStepId = step2Id,
                Kind = "Measurement",
                NameSnapshot = "Verify 72C",
                Position = 0,
                Status = "Pending",
                ConcurrencyVersion = 1L,
                EstimatedStartAt = t0.AddMinutes(45),
            },
            new BrewSessionStepRow
            {
                Id = step4Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                PlanStepId = planStep4,
                Kind = "Timed",
                NameSnapshot = "Rest 72C",
                Position = 2,
                Status = "Pending",
                ConcurrencyVersion = 1L,
                EstimatedStartAt = t0.AddMinutes(46),
                EstimatedEndAt = t0.AddMinutes(66),
            },
        ]);

        var repo = new BrewSessionProgressReadRepository(
            uow,
            new FixedTimeProvider(t0.AddMinutes(43))
        );

        // Active step before deadline (10:43 -> 120s elapsed, 180s remaining, IsOverdue=false)
        var onTime = await repo.GetSessionProgressAsync(
            ownerId,
            new BrewSessionProgressQuery(sessionId)
        );
        Assert.True(onTime.IsSuccess, $"Unexpected error: {onTime.Error}");
        var p1 = onTime.Value!;
        Assert.Equal("Morning Pilsner", p1.SessionName);
        Assert.Equal("Pilsner Plan v1", p1.FrozenPlanNameSnapshot);
        Assert.Equal(3L, p1.SessionConcurrencyVersion);
        Assert.Equal(4, p1.TotalStepCount);
        Assert.Equal(1, p1.CompletedStepCount);
        Assert.Equal(1, p1.ActiveStepCount);
        Assert.Equal(2, p1.PendingStepCount);

        var cur = Assert.Single(p1.CurrentSteps);
        Assert.Equal(step2Id, cur.StepId);
        Assert.Equal(120L, cur.ElapsedSeconds);
        Assert.Equal(180L, cur.RemainingSeconds);
        Assert.False(cur.IsOverdue);
        Assert.Equal(72m, cur.PlannedTemperatureMinC);
        Assert.Equal("Temperature", cur.ExpectedMeasurement);

        // Completed step has ElapsedSeconds = 41m = 2460s and RemainingSeconds = null
        var completedStep = Assert.Single(p1.Steps, s => s.StepId == step1Id);
        Assert.Equal(2460L, completedStep.ElapsedSeconds);
        Assert.Null(completedStep.RemainingSeconds);
        Assert.Equal(5.2m, completedStep.PlannedPhMin);
        Assert.Equal("Hold 62C", completedStep.PlannedDescription);

        // NextSteps includes pending child of Active step + next pending sibling/root
        Assert.Equal(2, p1.NextSteps.Count);
        Assert.Contains(p1.NextSteps, s => s.StepId == step3Id);
        Assert.Contains(p1.NextSteps, s => s.StepId == step4Id);

        // Overdue AsOf (10:48 -> 420s elapsed, 0s remaining, IsOverdue=true)
        var overdue = await repo.GetSessionProgressAsync(
            ownerId,
            new BrewSessionProgressQuery(sessionId, AsOf: t0.AddMinutes(48))
        );
        Assert.True(overdue.IsSuccess);
        var curOverdue = Assert.Single(overdue.Value!.CurrentSteps);
        Assert.Equal(420L, curOverdue.ElapsedSeconds);
        Assert.Equal(0L, curOverdue.RemainingSeconds);
        Assert.True(curOverdue.IsOverdue);

        // Archived session hidden by default, visible with IncludeArchived = true
        Assert.Equal(
            QueryFailureKind.NotFound,
            (
                await repo.GetSessionProgressAsync(
                    ownerId,
                    new BrewSessionProgressQuery(archivedSessionId, IncludeArchived: false)
                )
            )
                .Error!
                .Kind
        );
        Assert.True(
            (
                await repo.GetSessionProgressAsync(
                    ownerId,
                    new BrewSessionProgressQuery(archivedSessionId, IncludeArchived: true)
                )
            ).IsSuccess
        );

        // Cross-owner NotFound
        Assert.Equal(
            QueryFailureKind.NotFound,
            (
                await repo.GetSessionProgressAsync(
                    otherOwnerId,
                    new BrewSessionProgressQuery(sessionId)
                )
            )
                .Error!
                .Kind
        );

        // Missing frozen revision -> InvalidData("PlanRevisionId")
        var brokenSessionId = Guid.NewGuid();
        uow.RegisterTable([
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Name = "Morning Pilsner",
                Status = "Brewing",
                StartedAt = t0,
                ConcurrencyVersion = 3L,
            },
            new BrewSessionRow
            {
                Id = brokenSessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = Guid.NewGuid(),
                Status = "Brewing",
                StartedAt = t0,
                ConcurrencyVersion = 1L,
            },
        ]);
        var brokenRes = await repo.GetSessionProgressAsync(
            ownerId,
            new BrewSessionProgressQuery(brokenSessionId)
        );
        Assert.False(brokenRes.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidData, brokenRes.Error!.Kind);
        Assert.Equal("PlanRevisionId", brokenRes.Error.Field);
    }

    [Fact]
    public void All_progress_queryables_translate_cleanly_to_Npgsql_SQL()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=synthetic")
            .Options;
        using var db = new BrewBotDbContext(options);

        Assert.Contains(
            "brew_session",
            BrewSessionProgressReadRepository
                .BuildSessionRootQueryable(
                    db.Set<BrewSessionRow>(),
                    db.Set<BrewPlanRevisionRow>(),
                    ownerId,
                    sessionId,
                    includeArchived: false
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "brew_session_step",
            BrewSessionProgressReadRepository
                .BuildSessionStepsQueryable(
                    db.Set<BrewSessionStepRow>(),
                    ownerId,
                    sessionId,
                    planId,
                    revId
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "brew_plan_step",
            BrewSessionProgressReadRepository
                .BuildPlanStepsQueryable(db.Set<BrewPlanStepRow>(), ownerId, planId, revId)
                .ToQueryString(),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task GetSessionProgressAsync_handles_terminal_sessions_out_of_order_roots_hierarchy_priority_ceiling_and_unlinked_steps()
    {
        // 1. Terminal Cancelled & Completed sessions: NextSteps is empty and live active timers do not tick
        var uow = new RepositoryTestUnitOfWork();
        var cancelledId = Guid.NewGuid();
        var completedId = Guid.NewGuid();

        uow.RegisterTable([
            new BrewSessionRow
            {
                Id = cancelledId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Status = "Cancelled",
                StartedAt = t0,
                CancelledAt = t0.AddHours(1),
                ConcurrencyVersion = 3L,
            },
            new BrewSessionRow
            {
                Id = completedId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Status = "Completed",
                StartedAt = t0,
                CompletedAt = t0.AddHours(2),
                ConcurrencyVersion = 3L,
            },
        ]);
        uow.RegisterTable([
            new BrewPlanRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                NameSnapshot = "Plan v1",
            },
        ]);
        uow.RegisterTable([
            new BrewSessionStepRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = cancelledId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                PlanStepId = null,
                Kind = "Timed",
                NameSnapshot = "Mash",
                Position = 0,
                Status = "Active",
                EstimatedStartAt = t0,
                EstimatedEndAt = t0.AddMinutes(30),
                ActualStartAt = t0,
                ConcurrencyVersion = 2L,
            },
            new BrewSessionStepRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = cancelledId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                PlanStepId = null,
                Kind = "Timed",
                NameSnapshot = "Boil",
                Position = 1,
                Status = "Pending",
                ConcurrencyVersion = 1L,
            },
            new BrewSessionStepRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = completedId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                PlanStepId = null,
                Kind = "Timed",
                NameSnapshot = "Package",
                Position = 0,
                Status = "Pending",
                ConcurrencyVersion = 1L,
            },
        ]);

        var repo = new BrewSessionProgressReadRepository(
            uow,
            new FixedTimeProvider(t0.AddHours(5))
        );
        var cancelledProgress = await repo.GetSessionProgressAsync(
            ownerId,
            new BrewSessionProgressQuery(cancelledId)
        );
        Assert.True(cancelledProgress.IsSuccess);
        Assert.Empty(cancelledProgress.Value!.NextSteps);
        var lingeringActive = Assert.Single(cancelledProgress.Value.CurrentSteps);
        Assert.Null(lingeringActive.ElapsedSeconds);
        Assert.Null(lingeringActive.RemainingSeconds);
        Assert.False(lingeringActive.IsOverdue);

        var completedProgress = await repo.GetSessionProgressAsync(
            ownerId,
            new BrewSessionProgressQuery(completedId)
        );
        Assert.True(completedProgress.IsSuccess);
        Assert.Empty(completedProgress.Value!.NextSteps);

        // 2. Active session with out-of-order root activation (Root0 Pending, Root1 Active, Root2 Pending)
        // and hierarchical child at Position=2 ahead of Root2 at Position=1, plus <1s fractional remaining
        var activeId = Guid.NewGuid();
        var root0Id = Guid.NewGuid();
        var root1Id = Guid.NewGuid();
        var child2Id = Guid.NewGuid();
        var root2Id = Guid.NewGuid();

        uow.RegisterTable([
            new BrewSessionRow
            {
                Id = activeId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Status = "Brewing",
                StartedAt = t0,
                ConcurrencyVersion = 2L,
            },
        ]);
        uow.RegisterTable([
            new BrewSessionStepRow
            {
                Id = root0Id,
                UserId = ownerId,
                BrewSessionId = activeId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Kind = "Timed",
                NameSnapshot = "Skipped Root 0",
                Position = 0,
                Status = "Pending",
                EstimatedStartAt = t0,
                ConcurrencyVersion = 1L,
            },
            new BrewSessionStepRow
            {
                Id = root1Id,
                UserId = ownerId,
                BrewSessionId = activeId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Kind = "Timed",
                NameSnapshot = "Active Root 1",
                Position = 1,
                Status = "Active",
                EstimatedStartAt = t0.AddMinutes(5),
                EstimatedEndAt = t0.AddMinutes(10),
                ActualStartAt = t0.AddMinutes(5),
                ConcurrencyVersion = 2L,
            },
            new BrewSessionStepRow
            {
                Id = child2Id,
                UserId = ownerId,
                BrewSessionId = activeId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                ParentStepId = root1Id,
                Kind = "Measurement",
                NameSnapshot = "Active Child at pos 3",
                Position = 3,
                Status = "Pending",
                EstimatedStartAt = t0.AddMinutes(8),
                ConcurrencyVersion = 1L,
            },
            new BrewSessionStepRow
            {
                Id = root2Id,
                UserId = ownerId,
                BrewSessionId = activeId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Kind = "Timed",
                NameSnapshot = "Next Root 2 at pos 2",
                Position = 2,
                Status = "Pending",
                EstimatedStartAt = t0.AddMinutes(10),
                ConcurrencyVersion = 1L,
            },
        ]);

        // AsOf = 0.5s before root1.EstimatedEndAt -> RemainingSeconds == 1 (ceiling), IsOverdue == false
        var activeRes = await repo.GetSessionProgressAsync(
            ownerId,
            new BrewSessionProgressQuery(activeId, AsOf: t0.AddMinutes(10).AddMilliseconds(-500))
        );
        Assert.True(activeRes.IsSuccess);
        var curActive = Assert.Single(activeRes.Value!.CurrentSteps);
        Assert.Equal(1L, curActive.RemainingSeconds);
        Assert.False(curActive.IsOverdue);

        // NextSteps has [child2, root2] (does NOT re-add skipped root0, and child precedes sibling root2!)
        Assert.Equal(
            [child2Id, root2Id],
            activeRes.Value.NextSteps.Select(s => s.StepId).ToArray()
        );
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
