using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Notifications;

namespace BrewBotApp.Application.Tests.Notifications;

public sealed class ReminderReconciliationTests
{
    private static readonly Guid userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid planId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid sessionId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid mashInStepId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid mashOutStepId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid boilStepId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid gravityStepAId = Guid.Parse(
        "77777777-7777-7777-7777-777777777777"
    );
    private static readonly Guid gravityStepBId = Guid.Parse(
        "88888888-8888-8888-8888-888888888888"
    );
    private static readonly DateTimeOffset baseUtc = new(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Reconcile_NewSessionSchedule_InsertsGenerationOneAndComputesEffectiveDue()
    {
        var desired = ReminderSchedule.ForSession(
            new ReminderSchedule.SessionInput(
                userId,
                planId,
                sessionId,
                SessionStatus: "Brewing",
                IsArchived: false,
                GlobalRemindersEnabled: true,
                SessionRemindersEnabled: true,
                RepeatSeconds: 300,
                StartedAt: baseUtc,
                MashInStepId: mashInStepId,
                Steps:
                [
                    MakeStep(
                        mashInStepId,
                        1,
                        "Active",
                        plannedDurationSeconds: 3600,
                        estimatedStartAt: baseUtc,
                        estimatedEndAt: baseUtc.AddHours(1),
                        actualStartAt: baseUtc.AddMinutes(5),
                        actualEndAt: null
                    ),
                    MakeStep(
                        mashOutStepId,
                        2,
                        "Pending",
                        plannedDurationSeconds: 600,
                        estimatedStartAt: baseUtc.AddMinutes(65),
                        estimatedEndAt: baseUtc.AddMinutes(75),
                        actualStartAt: null,
                        actualEndAt: null
                    ),
                ],
                MashOutStepId: mashOutStepId
            )
        );

        var decision = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(
                new ReminderReconciliationScope(userId, planId, sessionId),
                desired,
                [],
                Now: baseUtc.AddMinutes(20)
            )
        );

        Assert.Empty(decision.Closures);
        Assert.Empty(decision.RepeatUpdates);
        Assert.Equal(4, decision.Inserts.Count);
        Assert.All(
            decision.Inserts,
            i =>
            {
                Assert.Equal(1, i.ScheduleGeneration);
                Assert.Equal(ReminderNotificationStatuses.Pending, i.Status);
            }
        );

        Assert.Equal(4, decision.EffectiveDueItems.Count);
        var stepDue = Assert.Single(
            decision.EffectiveDueItems,
            item => item.Kind == ReminderSchedule.KindStepDue
        );
        Assert.Equal(baseUtc.AddMinutes(65), stepDue.DueAtUtc);
        // WaterSalts at +0m and MashPh at +20m (5m + 15m) are due (inclusive boundary); IodineTest (+55m) and StepDue (+65m) are future.
        var waterSaltsDue = Assert.Single(
            decision.EffectiveDueItems,
            x => x.Kind == ReminderSchedule.KindWaterSalts
        );
        Assert.True(waterSaltsDue.IsDue);
        Assert.Null(waterSaltsDue.NotificationId);

        var mashPhDue = Assert.Single(
            decision.EffectiveDueItems,
            x => x.Kind == ReminderSchedule.KindMashPh
        );
        Assert.Equal(baseUtc.AddMinutes(20), mashPhDue.DueAtUtc);
        Assert.True(mashPhDue.IsDue);

        var iodineDue = Assert.Single(
            decision.EffectiveDueItems,
            x => x.Kind == ReminderSchedule.KindIodineTest
        );
        Assert.False(iodineDue.IsDue);
    }

    [Fact]
    public void Reconcile_IdenticalActiveAndAcknowledged_IsIdempotentAndLeavesCustomUntouched()
    {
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
        var customId = Guid.NewGuid();
        var activeId = Guid.NewGuid();

        var existing = new List<ExistingReminderNotification>
        {
            FromCandidate(
                activeId,
                waterCandidate,
                generation: 1,
                status: ReminderNotificationStatuses.Pending,
                version: 2
            ),
            new ExistingReminderNotification(
                customId,
                userId,
                planId,
                sessionId,
                StepId: null,
                Kind: ReminderReconciliation.KindCustom,
                DeduplicationKey: "Custom:manual-note",
                PlannedAtUtc: baseUtc.AddMinutes(10),
                BasisActualStartAtUtc: null,
                DelaySeconds: null,
                ScheduleGeneration: 1,
                RepeatSeconds: null,
                Status: ReminderNotificationStatuses.Pending,
                AcknowledgedAtUtc: null,
                ConcurrencyVersion: 1
            ),
        };

        var decision = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(
                new ReminderReconciliationScope(userId, planId, sessionId),
                desired,
                existing,
                Now: baseUtc
            )
        );

        Assert.Empty(decision.Closures);
        Assert.Empty(decision.RepeatUpdates);
        Assert.Empty(decision.Inserts);
        var due = Assert.Single(decision.EffectiveDueItems);
        Assert.Equal(activeId, due.NotificationId);
        Assert.True(due.IsDue);
    }

    [Fact]
    public void Reconcile_AcknowledgedIdenticalOccurrence_StaysSilentThroughDisableAndReEnable()
    {
        var desired = ReminderSchedule.ForSession(
            new ReminderSchedule.SessionInput(
                userId,
                planId,
                sessionId,
                "Brewing",
                false,
                true,
                true,
                600,
                baseUtc,
                MashInStepId: null,
                Steps: []
            )
        );
        var waterCandidate = Assert.Single(desired);
        var acked = FromCandidate(
            Guid.NewGuid(),
            waterCandidate with
            {
                RepeatSeconds = 300,
            },
            generation: 1,
            status: ReminderNotificationStatuses.Acknowledged,
            version: 3,
            acknowledgedAtUtc: baseUtc.AddMinutes(1)
        );

        // Toggle off -> desired empty; acknowledged history stays untouched
        var disabledDecision = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(
                new ReminderReconciliationScope(userId, planId, sessionId),
                [],
                [acked],
                Now: baseUtc.AddMinutes(5)
            )
        );
        Assert.Empty(disabledDecision.Closures);
        Assert.Empty(disabledDecision.RepeatUpdates);
        Assert.Empty(disabledDecision.Inserts);
        Assert.Empty(disabledDecision.EffectiveDueItems);

        // Toggle back on with different repeat -> identical occurrence stays silent, no new gen, no repeat update on acked
        var reEnabledDecision = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(
                new ReminderReconciliationScope(userId, planId, sessionId),
                desired,
                [acked],
                Now: baseUtc.AddMinutes(10)
            )
        );
        Assert.Empty(reEnabledDecision.Closures);
        Assert.Empty(reEnabledDecision.RepeatUpdates);
        Assert.Empty(reEnabledDecision.Inserts);
        Assert.Empty(reEnabledDecision.EffectiveDueItems);
    }

    [Fact]
    public void Reconcile_RepeatChangeAlone_UpdatesActiveInPlaceWithoutNewGeneration()
    {
        var desired = ReminderSchedule.ForSession(
            new ReminderSchedule.SessionInput(
                userId,
                planId,
                sessionId,
                "Brewing",
                false,
                true,
                true,
                600,
                baseUtc,
                MashInStepId: null,
                Steps: []
            )
        );
        var waterCandidate = Assert.Single(desired);
        var notifId = Guid.NewGuid();
        var sentAt = baseUtc.AddMinutes(2);
        var existingSent = FromCandidate(
            notifId,
            waterCandidate with
            {
                RepeatSeconds = 300,
            },
            generation: 1,
            status: ReminderNotificationStatuses.Sent,
            version: 4,
            lastSuccessfulSentAtUtc: sentAt
        );

        var decision = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(
                new ReminderReconciliationScope(userId, planId, sessionId),
                desired,
                [existingSent],
                Now: baseUtc.AddMinutes(10)
            )
        );

        Assert.Empty(decision.Closures);
        Assert.Empty(decision.Inserts);
        var repeatUpdate = Assert.Single(decision.RepeatUpdates);
        Assert.Equal(notifId, repeatUpdate.NotificationId);
        Assert.Equal(4, repeatUpdate.ExpectedConcurrencyVersion);
        Assert.Equal(600, repeatUpdate.RepeatSeconds);

        // Effective due uses updated repeat (600s -> sentAt + 10m = baseUtc + 12m), so future at +10m
        var due = Assert.Single(decision.EffectiveDueItems);
        Assert.Equal(sentAt.AddSeconds(600), due.DueAtUtc);
        Assert.False(due.IsDue);
    }

    [Fact]
    public void Reconcile_TimingChangeAndABAHistory_SupersedesActiveAndIncrementsGeneration()
    {
        var scope = new ReminderReconciliationScope(userId, planId, sessionId);
        var key = $"{ReminderSchedule.KindMashPh}:{sessionId:D}:{mashInStepId:D}";

        // History: gen 1 was at +20m (Superseded), gen 2 is at +25m (Pending)
        // Now schedule reverts back to +20m (A -> B -> A): must supersede gen 2 and insert gen 3, never reopen gen 1!
        var gen1 = new ExistingReminderNotification(
            Guid.NewGuid(),
            userId,
            planId,
            sessionId,
            mashInStepId,
            ReminderSchedule.KindMashPh,
            key,
            baseUtc.AddMinutes(20),
            baseUtc.AddMinutes(5),
            ReminderSchedule.MashPhDelaySeconds,
            ScheduleGeneration: 1,
            RepeatSeconds: 300,
            Status: ReminderNotificationStatuses.Superseded,
            AcknowledgedAtUtc: null,
            ConcurrencyVersion: 2
        );
        var gen2Id = Guid.NewGuid();
        var gen2 = gen1 with
        {
            NotificationId = gen2Id,
            PlannedAtUtc = baseUtc.AddMinutes(25),
            BasisActualStartAtUtc = baseUtc.AddMinutes(10),
            ScheduleGeneration = 2,
            Status = ReminderNotificationStatuses.Pending,
            ConcurrencyVersion = 1,
        };

        var desired = new[]
        {
            new ReminderSchedule.Candidate(
                userId,
                planId,
                sessionId,
                mashInStepId,
                ReminderSchedule.KindMashPh,
                key,
                baseUtc.AddMinutes(20),
                baseUtc.AddMinutes(5),
                ReminderSchedule.MashPhDelaySeconds,
                300
            ),
        };

        var decision = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(
                scope,
                desired,
                [gen2, gen1],
                Now: baseUtc.AddMinutes(15)
            )
        );

        var closure = Assert.Single(decision.Closures);
        Assert.Equal(gen2Id, closure.NotificationId);
        Assert.Equal(ReminderCloseReason.Superseded, closure.Reason);
        Assert.Equal(ReminderNotificationStatuses.Superseded, closure.TargetStatus);

        var insert = Assert.Single(decision.Inserts);
        Assert.Equal(3, insert.ScheduleGeneration);
        Assert.Equal(baseUtc.AddMinutes(20), insert.PlannedAtUtc);
    }

    [Fact]
    public void Reconcile_ExplicitGravityStepReplaced_SupersedesOldStepAndInsertsNewStep()
    {
        var scope = new ReminderReconciliationScope(userId, planId, sessionId);
        var oldDesired = ReminderSchedule.ForSession(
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
                Steps:
                [
                    MakeStep(
                        gravityStepAId,
                        1,
                        "Completed",
                        600,
                        baseUtc,
                        baseUtc.AddMinutes(10),
                        baseUtc,
                        baseUtc.AddMinutes(10)
                    ),
                    MakeStep(
                        gravityStepBId,
                        2,
                        "Completed",
                        600,
                        baseUtc.AddMinutes(10),
                        baseUtc.AddMinutes(20),
                        baseUtc.AddMinutes(10),
                        baseUtc.AddMinutes(20)
                    ),
                ],
                GravityCheckStepId: gravityStepAId
            )
        );

        var existing = oldDesired
            .Select(c =>
                FromCandidate(Guid.NewGuid(), c, 1, ReminderNotificationStatuses.Pending, 1)
            )
            .ToList();

        var newDesired = ReminderSchedule.ForSession(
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
                Steps:
                [
                    MakeStep(
                        gravityStepAId,
                        1,
                        "Completed",
                        600,
                        baseUtc,
                        baseUtc.AddMinutes(10),
                        baseUtc,
                        baseUtc.AddMinutes(10)
                    ),
                    MakeStep(
                        gravityStepBId,
                        2,
                        "Completed",
                        600,
                        baseUtc.AddMinutes(10),
                        baseUtc.AddMinutes(20),
                        baseUtc.AddMinutes(10),
                        baseUtc.AddMinutes(20)
                    ),
                ],
                GravityCheckStepId: gravityStepBId
            )
        );

        var decision = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(
                scope,
                newDesired,
                existing,
                Now: baseUtc.AddMinutes(25)
            )
        );

        var closure = Assert.Single(decision.Closures);
        Assert.Equal(ReminderCloseReason.Superseded, closure.Reason);
        Assert.Equal(ReminderNotificationStatuses.Superseded, closure.TargetStatus);
        Assert.Contains(gravityStepAId.ToString("D"), closure.DeduplicationKey);

        var insert = Assert.Single(decision.Inserts);
        Assert.Equal(ReminderSchedule.KindFinalWortGravity, insert.Kind);
        Assert.Equal(gravityStepBId, insert.StepId);
    }

    [Fact]
    public void Reconcile_PlanToStartedAndTerminalSession_CancelsStaleInOwnScope()
    {
        var planScope = new ReminderReconciliationScope(userId, planId, BrewSessionId: null);
        var planDesired = PlanReminderSchedule.ForPlan(
            new PlanReminderSchedule.PlanInput(
                userId,
                planId,
                "Planned",
                false,
                false,
                HasStartedSession: false,
                GlobalRemindersEnabled: true,
                RepeatSeconds: 600,
                SchedulePrecision: "Instant",
                ScheduledOn: null,
                ScheduledAt: baseUtc,
                ScheduleTimeZone: null
            )
        );
        var planNotifId = Guid.NewGuid();
        var planExisting = FromCandidate(
            planNotifId,
            Assert.Single(planDesired),
            1,
            ReminderNotificationStatuses.Pending,
            1
        );

        // Once session starts, ForPlan returns empty -> cancels PlanOverdue
        var startedPlanDesired = PlanReminderSchedule.ForPlan(
            new PlanReminderSchedule.PlanInput(
                userId,
                planId,
                "Planned",
                false,
                false,
                HasStartedSession: true,
                GlobalRemindersEnabled: true,
                RepeatSeconds: 600,
                SchedulePrecision: "Instant",
                ScheduledOn: null,
                ScheduledAt: baseUtc,
                ScheduleTimeZone: null
            )
        );
        Assert.Empty(startedPlanDesired);

        var planDecision = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(
                planScope,
                startedPlanDesired,
                [planExisting],
                Now: baseUtc.AddMinutes(5)
            )
        );
        var closedPlan = Assert.Single(planDecision.Closures);
        Assert.Equal(planNotifId, closedPlan.NotificationId);
        Assert.Equal(ReminderCloseReason.Cancelled, closedPlan.Reason);
        Assert.Empty(planDecision.EffectiveDueItems);
    }

    [Fact]
    public void Reconcile_SentDueRules_RespectsLastSuccessfulSendNeverBeforePlannedAndNoCatchUp()
    {
        var scope = new ReminderReconciliationScope(userId, planId, sessionId);
        var waterKey = $"{ReminderSchedule.KindWaterSalts}:{sessionId:D}";
        var boilKey = $"{ReminderSchedule.KindBoilGravity}:{sessionId:D}:{boilStepId:D}";
        var mashKey = $"{ReminderSchedule.KindMashPh}:{sessionId:D}:{mashInStepId:D}";

        var desired = new[]
        {
            new ReminderSchedule.Candidate(
                userId,
                planId,
                sessionId,
                null,
                ReminderSchedule.KindWaterSalts,
                waterKey,
                baseUtc.AddMinutes(10),
                baseUtc.AddMinutes(10),
                null,
                300
            ),
            new ReminderSchedule.Candidate(
                userId,
                planId,
                sessionId,
                boilStepId,
                ReminderSchedule.KindBoilGravity,
                boilKey,
                baseUtc,
                baseUtc,
                null,
                300
            ),
            new ReminderSchedule.Candidate(
                userId,
                planId,
                sessionId,
                mashInStepId,
                ReminderSchedule.KindMashPh,
                mashKey,
                baseUtc.AddMinutes(15),
                baseUtc,
                900,
                300
            ),
        };

        var existing = new[]
        {
            // Sent early (before planned): lastSent + 5m = +6m, but planned is +10m -> due at +10m
            FromCandidate(
                Guid.NewGuid(),
                desired[0],
                1,
                ReminderNotificationStatuses.Sent,
                1,
                lastSuccessfulSentAtUtc: baseUtc.AddMinutes(1)
            ),
            // Sent without delivery proof -> no due
            FromCandidate(
                Guid.NewGuid(),
                desired[1],
                1,
                ReminderNotificationStatuses.Sent,
                1,
                lastSuccessfulSentAtUtc: null
            ),
            // Failed -> no due (transport retry separate)
            FromCandidate(Guid.NewGuid(), desired[2], 1, ReminderNotificationStatuses.Failed, 1),
        };

        // Even far overdue (+5 hours), only one due item for waterKey, no catch-up loop
        var decision = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(scope, desired, existing, Now: baseUtc.AddHours(5))
        );

        var due = Assert.Single(decision.EffectiveDueItems);
        Assert.Equal(waterKey, due.DeduplicationKey);
        Assert.Equal(baseUtc.AddMinutes(10), due.DueAtUtc);
        Assert.True(due.IsDue);
    }

    [Fact]
    public void Reconcile_RejectsInvalidInputsMixedScopesAndOverflows()
    {
        var scope = new ReminderReconciliationScope(userId, planId, sessionId);
        var validCandidate = new ReminderSchedule.Candidate(
            userId,
            planId,
            sessionId,
            null,
            ReminderSchedule.KindWaterSalts,
            $"{ReminderSchedule.KindWaterSalts}:{sessionId:D}",
            baseUtc,
            baseUtc,
            null,
            300
        );

        // Duplicate desired key
        Assert.Throws<ArgumentException>(() =>
            ReminderReconciliation.Reconcile(
                new ReminderReconciliationInput(
                    scope,
                    [validCandidate, validCandidate],
                    [],
                    baseUtc
                )
            )
        );

        // Mixed session scope in existing
        var otherSessionExisting = FromCandidate(
            Guid.NewGuid(),
            validCandidate with
            {
                BrewSessionId = Guid.NewGuid(),
            },
            1,
            ReminderNotificationStatuses.Pending,
            1
        );
        Assert.Throws<ArgumentException>(() =>
            ReminderReconciliation.Reconcile(
                new ReminderReconciliationInput(scope, [], [otherSessionExisting], baseUtc)
            )
        );

        // Duplicate generation
        var gen1A = FromCandidate(
            Guid.NewGuid(),
            validCandidate,
            1,
            ReminderNotificationStatuses.Superseded,
            1
        );
        var gen1B = FromCandidate(
            Guid.NewGuid(),
            validCandidate,
            1,
            ReminderNotificationStatuses.Pending,
            1
        );
        Assert.Throws<ArgumentException>(() =>
            ReminderReconciliation.Reconcile(
                new ReminderReconciliationInput(scope, [], [gen1A, gen1B], baseUtc)
            )
        );

        // Generation overflow on supersede
        var maxGen = FromCandidate(
            Guid.NewGuid(),
            validCandidate with
            {
                PlannedAtUtc = baseUtc.AddMinutes(1),
            },
            int.MaxValue,
            ReminderNotificationStatuses.Superseded,
            1
        );
        Assert.Throws<OverflowException>(() =>
            ReminderReconciliation.Reconcile(
                new ReminderReconciliationInput(scope, [validCandidate], [maxGen], baseUtc)
            )
        );

        // ConcurrencyVersion overflow on close
        var maxVer = FromCandidate(
            Guid.NewGuid(),
            validCandidate,
            1,
            ReminderNotificationStatuses.Pending,
            long.MaxValue
        );
        Assert.Throws<OverflowException>(() =>
            ReminderReconciliation.Reconcile(
                new ReminderReconciliationInput(scope, [], [maxVer], baseUtc)
            )
        );

        // Clock arithmetic overflow on Sent repeat
        var sentOverflow = FromCandidate(
            Guid.NewGuid(),
            validCandidate,
            1,
            ReminderNotificationStatuses.Sent,
            1,
            lastSuccessfulSentAtUtc: DateTimeOffset.MaxValue.AddSeconds(-10)
        );
        Assert.Throws<OverflowException>(() =>
            ReminderReconciliation.Reconcile(
                new ReminderReconciliationInput(scope, [validCandidate], [sentOverflow], baseUtc)
            )
        );

        // Impossible active history: older generation active while newer exists
        var activeGen1 = FromCandidate(
            Guid.NewGuid(),
            validCandidate,
            1,
            ReminderNotificationStatuses.Pending,
            1
        );
        var retiredGen2 = FromCandidate(
            Guid.NewGuid(),
            validCandidate,
            2,
            ReminderNotificationStatuses.Superseded,
            1
        );
        Assert.Throws<ArgumentException>(() =>
            ReminderReconciliation.Reconcile(
                new ReminderReconciliationInput(scope, [], [activeGen1, retiredGen2], baseUtc)
            )
        );
    }

    [Fact]
    public void Reconcile_AcknowledgedOccurrenceWithChangedSchedule_InsertsNewGenerationWithoutModifyingAcked()
    {
        var scope = new ReminderReconciliationScope(userId, planId, sessionId);
        var key = $"{ReminderSchedule.KindMashPh}:{sessionId:D}:{mashInStepId:D}";
        var acked = new ExistingReminderNotification(
            Guid.NewGuid(),
            userId,
            planId,
            sessionId,
            mashInStepId,
            ReminderSchedule.KindMashPh,
            key,
            baseUtc.AddMinutes(20),
            baseUtc.AddMinutes(5),
            ReminderSchedule.MashPhDelaySeconds,
            ScheduleGeneration: 1,
            RepeatSeconds: 300,
            Status: ReminderNotificationStatuses.Acknowledged,
            AcknowledgedAtUtc: baseUtc.AddMinutes(21),
            ConcurrencyVersion: 2
        );
        var shiftedDesired = new ReminderSchedule.Candidate(
            userId,
            planId,
            sessionId,
            mashInStepId,
            ReminderSchedule.KindMashPh,
            key,
            baseUtc.AddMinutes(25),
            baseUtc.AddMinutes(10),
            ReminderSchedule.MashPhDelaySeconds,
            300
        );

        var decision = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(
                scope,
                [shiftedDesired],
                [acked],
                Now: baseUtc.AddMinutes(22)
            )
        );

        Assert.Empty(decision.Closures);
        Assert.Empty(decision.RepeatUpdates);
        var insert = Assert.Single(decision.Inserts);
        Assert.Equal(2, insert.ScheduleGeneration);
        Assert.Equal(baseUtc.AddMinutes(25), insert.PlannedAtUtc);
        var due = Assert.Single(decision.EffectiveDueItems);
        Assert.False(due.IsDue);
    }

    [Fact]
    public void Reconcile_IsOrderIndependentAndPreservesMicrosecondPrecision()
    {
        var scope = new ReminderReconciliationScope(userId, planId, sessionId);
        var t1 = baseUtc.AddTicks(12340); // 1234 microseconds
        var t2 = baseUtc.AddTicks(12350); // 1235 microseconds
        var c1 = new ReminderSchedule.Candidate(
            userId,
            planId,
            sessionId,
            null,
            ReminderSchedule.KindWaterSalts,
            $"{ReminderSchedule.KindWaterSalts}:{sessionId:D}",
            t1,
            t1,
            null,
            300
        );
        var c2 = new ReminderSchedule.Candidate(
            userId,
            planId,
            sessionId,
            boilStepId,
            ReminderSchedule.KindBoilGravity,
            $"{ReminderSchedule.KindBoilGravity}:{sessionId:D}:{boilStepId:D}",
            t2,
            t2,
            null,
            300
        );

        var forward = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(scope, [c1, c2], [], Now: t1)
        );
        var reversed = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(scope, [c2, c1], [], Now: t1)
        );

        Assert.Equal(forward.Inserts, reversed.Inserts);
        Assert.Equal(forward.EffectiveDueItems, reversed.EffectiveDueItems);
        Assert.True(forward.EffectiveDueItems[0].IsDue);
        Assert.Equal(t1, forward.EffectiveDueItems[0].DueAtUtc);
        Assert.False(forward.EffectiveDueItems[1].IsDue);
        Assert.Equal(t2, forward.EffectiveDueItems[1].DueAtUtc);
    }

    [Fact]
    public void Reconcile_LongConcurrencyVersions_RoundtripAndOverflowAtLongMax()
    {
        var scope = new ReminderReconciliationScope(userId, planId, sessionId);
        var candidate = new ReminderSchedule.Candidate(
            userId,
            planId,
            sessionId,
            null,
            ReminderSchedule.KindWaterSalts,
            $"{ReminderSchedule.KindWaterSalts}:{sessionId:D}",
            baseUtc,
            baseUtc,
            null,
            600
        );

        const long aboveIntMax = (long)int.MaxValue + 42L;
        var existingAtIntMax = FromCandidate(
            Guid.NewGuid(),
            candidate,
            1,
            ReminderNotificationStatuses.Pending,
            int.MaxValue
        );
        var closeDecision = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(scope, [], [existingAtIntMax], Now: baseUtc)
        );
        var closure = Assert.Single(closeDecision.Closures);
        Assert.Equal((long)int.MaxValue, closure.ExpectedConcurrencyVersion);

        var existingAboveIntMax = FromCandidate(
            Guid.NewGuid(),
            candidate with
            {
                RepeatSeconds = 300,
            },
            1,
            ReminderNotificationStatuses.Pending,
            aboveIntMax
        );
        var repeatDecision = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(scope, [candidate], [existingAboveIntMax], Now: baseUtc)
        );
        var repeatUpdate = Assert.Single(repeatDecision.RepeatUpdates);
        Assert.Equal(aboveIntMax, repeatUpdate.ExpectedConcurrencyVersion);
    }

    [Fact]
    public void Reconcile_SingletonRoleRemovalVsReplacementAndStepDueIndependence()
    {
        var scope = new ReminderReconciliationScope(userId, planId, sessionId);
        var boilKeyA = $"{ReminderSchedule.KindBoilGravity}:{sessionId:D}:{gravityStepAId:D}";
        var boilKeyB = $"{ReminderSchedule.KindBoilGravity}:{sessionId:D}:{gravityStepBId:D}";
        var stepDueKeyA = $"{ReminderSchedule.KindStepDue}:{sessionId:D}:{mashInStepId:D}";
        var stepDueKeyB = $"{ReminderSchedule.KindStepDue}:{sessionId:D}:{mashOutStepId:D}";

        var existingBoil = new ExistingReminderNotification(
            Guid.NewGuid(),
            userId,
            planId,
            sessionId,
            gravityStepAId,
            ReminderSchedule.KindBoilGravity,
            boilKeyA,
            baseUtc,
            baseUtc,
            null,
            1,
            300,
            ReminderNotificationStatuses.Pending,
            null,
            1
        );
        var existingStepDue = new ExistingReminderNotification(
            Guid.NewGuid(),
            userId,
            planId,
            sessionId,
            mashInStepId,
            ReminderSchedule.KindStepDue,
            stepDueKeyA,
            baseUtc,
            null,
            null,
            1,
            300,
            ReminderNotificationStatuses.Pending,
            null,
            1
        );

        // Removing singleton without replacement cancels; removing StepDue while another StepDue is desired still cancels
        var desiredStepDueB = new ReminderSchedule.Candidate(
            userId,
            planId,
            sessionId,
            mashOutStepId,
            ReminderSchedule.KindStepDue,
            stepDueKeyB,
            baseUtc.AddMinutes(5),
            null,
            null,
            300
        );
        var cancelDecision = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(
                scope,
                [desiredStepDueB],
                [existingBoil, existingStepDue],
                baseUtc
            )
        );
        Assert.Equal(2, cancelDecision.Closures.Count);
        Assert.All(
            cancelDecision.Closures,
            c =>
            {
                Assert.Equal(ReminderCloseReason.Cancelled, c.Reason);
                Assert.Equal(ReminderNotificationStatuses.Cancelled, c.TargetStatus);
            }
        );

        // Reject multiple desired targets of one singleton role
        var desiredBoilA = new ReminderSchedule.Candidate(
            userId,
            planId,
            sessionId,
            gravityStepAId,
            ReminderSchedule.KindBoilGravity,
            boilKeyA,
            baseUtc,
            baseUtc,
            null,
            300
        );
        var desiredBoilB = new ReminderSchedule.Candidate(
            userId,
            planId,
            sessionId,
            gravityStepBId,
            ReminderSchedule.KindBoilGravity,
            boilKeyB,
            baseUtc,
            baseUtc,
            null,
            300
        );
        Assert.Throws<ArgumentException>(() =>
            ReminderReconciliation.Reconcile(
                new ReminderReconciliationInput(scope, [desiredBoilA, desiredBoilB], [], baseUtc)
            )
        );
    }

    [Fact]
    public void Reconcile_SentWithNullPersistedRepeat_PreservesNoRepeatWithoutUpdateOrDue()
    {
        var scope = new ReminderReconciliationScope(userId, planId, sessionId);
        var waterKey = $"{ReminderSchedule.KindWaterSalts}:{sessionId:D}";
        var desired = new ReminderSchedule.Candidate(
            userId,
            planId,
            sessionId,
            null,
            ReminderSchedule.KindWaterSalts,
            waterKey,
            baseUtc,
            baseUtc,
            null,
            300
        );
        var existingSentNoRepeat = new ExistingReminderNotification(
            Guid.NewGuid(),
            userId,
            planId,
            sessionId,
            null,
            ReminderSchedule.KindWaterSalts,
            waterKey,
            baseUtc,
            baseUtc,
            null,
            1,
            RepeatSeconds: null,
            ReminderNotificationStatuses.Sent,
            null,
            2,
            LastSuccessfulSentAtUtc: baseUtc.AddMinutes(1)
        );

        var decision = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(
                scope,
                [desired],
                [existingSentNoRepeat],
                Now: baseUtc.AddMinutes(20)
            )
        );

        Assert.Empty(decision.Closures);
        Assert.Empty(decision.RepeatUpdates);
        Assert.Empty(decision.Inserts);
        Assert.Empty(decision.EffectiveDueItems);
    }

    [Fact]
    public void Reconcile_RejectsMismatchedManagedDeduplicationKeysAndPreservesCustom()
    {
        var scope = new ReminderReconciliationScope(userId, planId, sessionId);
        var badDesired = new ReminderSchedule.Candidate(
            userId,
            planId,
            sessionId,
            null,
            ReminderSchedule.KindWaterSalts,
            "arbitrary-nonblank-key",
            baseUtc,
            baseUtc,
            null,
            300
        );
        Assert.Throws<ArgumentException>(() =>
            ReminderReconciliation.Reconcile(
                new ReminderReconciliationInput(scope, [badDesired], [], baseUtc)
            )
        );

        var badExisting = new ExistingReminderNotification(
            Guid.NewGuid(),
            userId,
            planId,
            sessionId,
            mashInStepId,
            ReminderSchedule.KindIodineTest,
            $"{ReminderSchedule.KindIodineTest}:{sessionId:D}:{mashOutStepId:D}",
            baseUtc,
            null,
            null,
            1,
            300,
            ReminderNotificationStatuses.Pending,
            null,
            1
        );
        Assert.Throws<ArgumentException>(() =>
            ReminderReconciliation.Reconcile(
                new ReminderReconciliationInput(scope, [], [badExisting], baseUtc)
            )
        );
    }

    [Fact]
    public void Reconcile_ExistingCustomOccupyingGenerationOneAndConsecutive_SkipsToFirstFreeGeneration()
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
            Status: ReminderNotificationStatuses.Cancelled,
            AcknowledgedAtUtc: null,
            ConcurrencyVersion: 1
        );
        var customGen2 = customGen1 with
        {
            NotificationId = Guid.NewGuid(),
            ScheduleGeneration = 2,
            Status = ReminderNotificationStatuses.Pending,
        };

        var decision = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(scope, desired, [customGen1, customGen2], Now: baseUtc)
        );

        Assert.Empty(decision.Closures);
        Assert.Empty(decision.RepeatUpdates);
        var insert = Assert.Single(decision.Inserts);
        Assert.Equal(3, insert.ScheduleGeneration);
        var due = Assert.Single(decision.EffectiveDueItems);
        Assert.Null(due.NotificationId);
        Assert.Equal(3, due.ScheduleGeneration);
        Assert.Equal(insert.DeduplicationKey, due.DeduplicationKey);
        Assert.True(due.IsDue);
    }

    [Fact]
    public void Reconcile_ChangedScheduleAndAcknowledgedWithCustomOccupancy_SkipsOccupiedAndPreservesAckAndRepeat()
    {
        var scope = new ReminderReconciliationScope(userId, planId, sessionId);
        var waterKey = $"{ReminderSchedule.KindWaterSalts}:{sessionId:D}";
        var initialCandidate = new ReminderSchedule.Candidate(
            userId,
            planId,
            sessionId,
            null,
            ReminderSchedule.KindWaterSalts,
            waterKey,
            baseUtc,
            baseUtc,
            null,
            300
        );
        var changedCandidate = initialCandidate with { PlannedAtUtc = baseUtc.AddMinutes(10) };

        var activeManaged = FromCandidate(
            Guid.NewGuid(),
            initialCandidate,
            generation: 1,
            status: ReminderNotificationStatuses.Pending,
            version: 2
        );
        var customGen2 = new ExistingReminderNotification(
            Guid.NewGuid(),
            userId,
            BrewPlanId: null,
            BrewSessionId: null,
            StepId: null,
            Kind: ReminderReconciliation.KindCustom,
            DeduplicationKey: waterKey,
            PlannedAtUtc: baseUtc,
            BasisActualStartAtUtc: null,
            DelaySeconds: null,
            ScheduleGeneration: 2,
            RepeatSeconds: null,
            Status: ReminderNotificationStatuses.Pending,
            AcknowledgedAtUtc: null,
            ConcurrencyVersion: 1
        );

        // Repeat-only change still updates active in place without allocating a new generation.
        var repeatOnly = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(
                scope,
                [initialCandidate with { RepeatSeconds = 600 }],
                [activeManaged, customGen2],
                Now: baseUtc
            )
        );
        Assert.Empty(repeatOnly.Closures);
        Assert.Empty(repeatOnly.Inserts);
        var repeatUpdate = Assert.Single(repeatOnly.RepeatUpdates);
        Assert.Equal(1, repeatUpdate.ScheduleGeneration);
        Assert.Equal(600, repeatUpdate.RepeatSeconds);

        // Changed schedule supersedes gen 1 and skips occupied Custom gen 2 -> inserts gen 3.
        var changed = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(
                scope,
                [changedCandidate],
                [activeManaged, customGen2],
                Now: baseUtc
            )
        );
        var closure = Assert.Single(changed.Closures);
        Assert.Equal(activeManaged.NotificationId, closure.NotificationId);
        Assert.Equal(ReminderNotificationStatuses.Superseded, closure.TargetStatus);
        var insert = Assert.Single(changed.Inserts);
        Assert.Equal(3, insert.ScheduleGeneration);
        var due = Assert.Single(changed.EffectiveDueItems);
        Assert.Equal(3, due.ScheduleGeneration);

        // Acknowledged unchanged stays silent even when gen 2 is occupied; acked changed skips gen 2 -> gen 3.
        var ackedManaged = FromCandidate(
            Guid.NewGuid(),
            initialCandidate,
            generation: 1,
            status: ReminderNotificationStatuses.Acknowledged,
            version: 3,
            acknowledgedAtUtc: baseUtc.AddMinutes(1)
        );
        var ackedUnchanged = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(
                scope,
                [initialCandidate],
                [ackedManaged, customGen2],
                Now: baseUtc.AddMinutes(2)
            )
        );
        Assert.Empty(ackedUnchanged.Closures);
        Assert.Empty(ackedUnchanged.Inserts);
        Assert.Empty(ackedUnchanged.EffectiveDueItems);

        var ackedChanged = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(
                scope,
                [changedCandidate],
                [ackedManaged, customGen2],
                Now: baseUtc.AddMinutes(2)
            )
        );
        Assert.Empty(ackedChanged.Closures);
        var ackedInsert = Assert.Single(ackedChanged.Inserts);
        Assert.Equal(3, ackedInsert.ScheduleGeneration);
        Assert.Equal(3, Assert.Single(ackedChanged.EffectiveDueItems).ScheduleGeneration);
    }

    [Fact]
    public void Reconcile_SparseHighCustomOccupancyAndOverflow_AllocatesHolesAndThrowsOnExhaustion()
    {
        var scope = new ReminderReconciliationScope(userId, planId, sessionId);
        var waterKey = $"{ReminderSchedule.KindWaterSalts}:{sessionId:D}";
        var desired = new ReminderSchedule.Candidate(
            userId,
            planId,
            sessionId,
            null,
            ReminderSchedule.KindWaterSalts,
            waterKey,
            baseUtc,
            baseUtc,
            null,
            300
        );
        var customMax = new ExistingReminderNotification(
            Guid.NewGuid(),
            userId,
            BrewPlanId: null,
            BrewSessionId: null,
            StepId: null,
            Kind: ReminderReconciliation.KindCustom,
            DeduplicationKey: waterKey,
            PlannedAtUtc: baseUtc,
            BasisActualStartAtUtc: null,
            DelaySeconds: null,
            ScheduleGeneration: int.MaxValue,
            RepeatSeconds: null,
            Status: ReminderNotificationStatuses.Pending,
            AcknowledgedAtUtc: null,
            ConcurrencyVersion: 1
        );
        var customGen1 = customMax with { NotificationId = Guid.NewGuid(), ScheduleGeneration = 1 };
        var customGen3 = customMax with { NotificationId = Guid.NewGuid(), ScheduleGeneration = 3 };

        // Sparse high Custom at int.MaxValue + hole at gen 2 -> allocates gen 2 without overflow.
        var holeDecision = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(
                scope,
                [desired],
                [customGen1, customGen3, customMax],
                Now: baseUtc
            )
        );
        Assert.Equal(2, Assert.Single(holeDecision.Inserts).ScheduleGeneration);

        // Latest managed at int.MaxValue - 1 with Custom occupying int.MaxValue -> exhaustion throws OverflowException.
        var managedNearMax = FromCandidate(
            Guid.NewGuid(),
            desired with
            {
                PlannedAtUtc = baseUtc.AddMinutes(-10),
            },
            generation: int.MaxValue - 1,
            status: ReminderNotificationStatuses.Pending,
            version: 1
        );
        Assert.Throws<OverflowException>(() =>
            ReminderReconciliation.Reconcile(
                new ReminderReconciliationInput(
                    scope,
                    [desired],
                    [managedNearMax, customMax],
                    Now: baseUtc
                )
            )
        );
    }

    [Fact]
    public void Reconcile_OccupiedGenerationsInput_HandlesConsecutiveCollisionsHolesSparseHighCancelledRecreateAndValidation()
    {
        var scope = new ReminderReconciliationScope(userId, planId, sessionId);
        var waterKey = $"{ReminderSchedule.KindWaterSalts}:{sessionId:D}";
        var desired = new ReminderSchedule.Candidate(
            userId,
            planId,
            sessionId,
            null,
            ReminderSchedule.KindWaterSalts,
            waterKey,
            baseUtc,
            baseUtc,
            null,
            300
        );

        // Consecutive collisions {1, 2, 3} plus sparse int.MaxValue -> allocates 4 without overflow.
        var decisionNew = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(
                scope,
                [desired],
                [],
                Now: baseUtc,
                OccupiedGenerations:
                [
                    new OccupiedReminderGeneration(userId, waterKey, 1),
                    new OccupiedReminderGeneration(userId, waterKey, 2),
                    new OccupiedReminderGeneration(userId, waterKey, 3),
                    new OccupiedReminderGeneration(userId, waterKey, int.MaxValue),
                ]
            )
        );
        var insertNew = Assert.Single(decisionNew.Inserts);
        Assert.Equal(4, insertNew.ScheduleGeneration);
        Assert.Equal(4, Assert.Single(decisionNew.EffectiveDueItems).ScheduleGeneration);

        // Cancelled identical managed row at gen 2, with gen 3 occupied and duplicate gen 2 in OccupiedGenerations -> inserts gen 4 (never reuses hole at gen 1).
        var cancelledGen2 = FromCandidate(
            Guid.NewGuid(),
            desired,
            generation: 2,
            status: ReminderNotificationStatuses.Cancelled,
            version: 1
        );
        var recreated = ReminderReconciliation.Reconcile(
            new ReminderReconciliationInput(
                scope,
                [desired],
                [cancelledGen2],
                Now: baseUtc,
                OccupiedGenerations:
                [
                    new OccupiedReminderGeneration(userId, waterKey, 2),
                    new OccupiedReminderGeneration(userId, waterKey, 3),
                ]
            )
        );
        Assert.Empty(recreated.Closures);
        Assert.Equal(4, Assert.Single(recreated.Inserts).ScheduleGeneration);
        Assert.Equal(4, Assert.Single(recreated.EffectiveDueItems).ScheduleGeneration);

        // Multi-step exhaustion: latest = int.MaxValue - 2 with int.MaxValue - 1 and int.MaxValue occupied -> OverflowException.
        var managedNearMax = FromCandidate(
            Guid.NewGuid(),
            desired with
            {
                PlannedAtUtc = baseUtc.AddMinutes(-5),
            },
            generation: int.MaxValue - 2,
            status: ReminderNotificationStatuses.Pending,
            version: 1
        );
        Assert.Throws<OverflowException>(() =>
            ReminderReconciliation.Reconcile(
                new ReminderReconciliationInput(
                    scope,
                    [desired],
                    [managedNearMax],
                    Now: baseUtc,
                    OccupiedGenerations:
                    [
                        new OccupiedReminderGeneration(userId, waterKey, int.MaxValue - 1),
                        new OccupiedReminderGeneration(userId, waterKey, int.MaxValue),
                    ]
                )
            )
        );

        // Validation: null entry, empty owner, foreign owner, blank key, non-positive generation.
        var foreignOwnerId = Guid.Parse("99999999-9999-9999-9999-999999999999");
        Assert.Throws<ArgumentException>(() =>
            ReminderReconciliation.Reconcile(
                new ReminderReconciliationInput(
                    scope,
                    [desired],
                    [],
                    baseUtc,
                    OccupiedGenerations: [null!]
                )
            )
        );
        Assert.Throws<ArgumentException>(() =>
            ReminderReconciliation.Reconcile(
                new ReminderReconciliationInput(
                    scope,
                    [desired],
                    [],
                    baseUtc,
                    OccupiedGenerations: [new OccupiedReminderGeneration(Guid.Empty, waterKey, 1)]
                )
            )
        );
        Assert.Throws<ArgumentException>(() =>
            ReminderReconciliation.Reconcile(
                new ReminderReconciliationInput(
                    scope,
                    [desired],
                    [],
                    baseUtc,
                    OccupiedGenerations:
                    [
                        new OccupiedReminderGeneration(foreignOwnerId, waterKey, 1),
                    ]
                )
            )
        );
        Assert.Throws<ArgumentException>(() =>
            ReminderReconciliation.Reconcile(
                new ReminderReconciliationInput(
                    scope,
                    [desired],
                    [],
                    baseUtc,
                    OccupiedGenerations: [new OccupiedReminderGeneration(userId, " ", 1)]
                )
            )
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ReminderReconciliation.Reconcile(
                new ReminderReconciliationInput(
                    scope,
                    [desired],
                    [],
                    baseUtc,
                    OccupiedGenerations: [new OccupiedReminderGeneration(userId, waterKey, 0)]
                )
            )
        );
    }

    private static BrewSessionStepScheduler.StepScheduleNode MakeStep(
        Guid stepId,
        int sortOrder,
        string status,
        int? plannedDurationSeconds,
        DateTimeOffset? estimatedStartAt,
        DateTimeOffset? estimatedEndAt,
        DateTimeOffset? actualStartAt,
        DateTimeOffset? actualEndAt
    ) =>
        new(
            stepId,
            null,
            sortOrder,
            status,
            plannedDurationSeconds,
            null,
            estimatedStartAt,
            estimatedEndAt,
            actualStartAt,
            actualEndAt
        );

    private static ExistingReminderNotification FromCandidate(
        Guid notificationId,
        ReminderSchedule.Candidate candidate,
        int generation,
        string status,
        long version,
        DateTimeOffset? acknowledgedAtUtc = null,
        DateTimeOffset? lastSuccessfulSentAtUtc = null
    ) =>
        new(
            notificationId,
            candidate.UserId,
            candidate.BrewPlanId,
            candidate.BrewSessionId,
            candidate.StepId,
            candidate.Kind,
            candidate.DeduplicationKey,
            candidate.PlannedAtUtc,
            candidate.BasisActualStartAtUtc,
            candidate.DelaySeconds,
            generation,
            candidate.RepeatSeconds,
            status,
            acknowledgedAtUtc,
            version,
            lastSuccessfulSentAtUtc
        );
}
