using BrewBotApp.Application.Notifications;

namespace BrewBotApp.Application.Tests.Notifications;

public sealed class ReminderReadProjectionTests
{
    private static readonly Guid userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid planId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid planRevisionId = Guid.Parse(
        "33333333-3333-3333-3333-333333333333"
    );
    private static readonly Guid sessionId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly DateTimeOffset baseUtc = new(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Project_ExistingCustomOccupyingGenerationOne_ProjectsNextFreeGenerationMatchingWritePath()
    {
        var scope = new ReminderReconciliationScope(userId, planId, sessionId);
        var desired = ReminderSchedule.ForSession(
            new ReminderSchedule.SessionInput(
                userId,
                planId,
                sessionId,
                "Brewing",
                false,
                true,
                true,
                300,
                baseUtc,
                MashInStepId: null,
                Steps: []
            )
        );
        var waterCandidate = Assert.Single(desired);
        var customGen1 = new ExistingReminderNotification(
            Guid.NewGuid(),
            userId,
            BrewPlanId: null,
            BrewSessionId: null,
            StepId: null,
            Kind: ReminderReconciliation.KindCustom,
            DeduplicationKey: waterCandidate.DeduplicationKey,
            PlannedAtUtc: baseUtc.AddMinutes(-5),
            BasisActualStartAtUtc: null,
            DelaySeconds: null,
            ScheduleGeneration: 1,
            RepeatSeconds: null,
            Status: ReminderNotificationStatuses.Pending,
            AcknowledgedAtUtc: null,
            ConcurrencyVersion: 1
        );

        var input = new ReminderReconciliationInput(scope, desired, [customGen1], Now: baseUtc);
        var decision = ReminderReconciliation.Reconcile(input);
        var page = ReminderReadProjection.Project(
            sessionId,
            planId,
            planRevisionId,
            input,
            offset: 0,
            limit: 10
        );

        var projected = Assert.Single(page.Items);
        var inserted = Assert.Single(decision.Inserts);
        Assert.Equal(2, inserted.ScheduleGeneration);
        Assert.Equal(inserted.ScheduleGeneration, projected.ScheduleGeneration);
        Assert.Null(projected.NotificationId);
        Assert.Equal(ReminderNotificationStatuses.Pending, projected.Status);
        Assert.True(projected.IsDue);
    }

    [Fact]
    public void Project_OccupiedGenerationsInput_ProjectsAllocatedGenerationWithReadWriteParity()
    {
        var scope = new ReminderReconciliationScope(userId, planId, sessionId);
        var desired = ReminderSchedule.ForSession(
            new ReminderSchedule.SessionInput(
                userId,
                planId,
                sessionId,
                "Brewing",
                false,
                true,
                true,
                300,
                baseUtc,
                MashInStepId: null,
                Steps: []
            )
        );
        var waterCandidate = Assert.Single(desired);
        var input = new ReminderReconciliationInput(
            scope,
            desired,
            [],
            Now: baseUtc,
            OccupiedGenerations:
            [
                new OccupiedReminderGeneration(userId, waterCandidate.DeduplicationKey, 1),
                new OccupiedReminderGeneration(userId, waterCandidate.DeduplicationKey, 2),
                new OccupiedReminderGeneration(
                    userId,
                    waterCandidate.DeduplicationKey,
                    int.MaxValue
                ),
            ]
        );

        var decision = ReminderReconciliation.Reconcile(input);
        var page = ReminderReadProjection.Project(
            sessionId,
            planId,
            planRevisionId,
            input,
            offset: 0,
            limit: 10
        );

        var inserted = Assert.Single(decision.Inserts);
        var due = Assert.Single(decision.EffectiveDueItems);
        var projected = Assert.Single(page.Items);
        Assert.Equal(3, inserted.ScheduleGeneration);
        Assert.Equal(inserted.ScheduleGeneration, due.ScheduleGeneration);
        Assert.Equal(inserted.ScheduleGeneration, projected.ScheduleGeneration);
        Assert.Equal(waterCandidate.Kind, projected.Kind);
    }
}
