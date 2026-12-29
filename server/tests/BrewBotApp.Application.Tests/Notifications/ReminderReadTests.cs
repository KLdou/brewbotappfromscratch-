using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;
using BrewBotApp.Application.Notifications;

namespace BrewBotApp.Application.Tests.Notifications;

public sealed class ReminderReadTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid planId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid revisionId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid sessionId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid stepA = Guid.Parse("55555555-5555-5555-5555-555555555551");
    private static readonly Guid stepB = Guid.Parse("55555555-5555-5555-5555-555555555552");
    private static readonly Guid notifId1 = Guid.Parse("66666666-6666-6666-6666-666666666661");
    private static readonly Guid notifId2 = Guid.Parse("66666666-6666-6666-6666-666666666662");
    private static readonly Guid notifId3 = Guid.Parse("66666666-6666-6666-6666-666666666663");
    private static readonly DateTimeOffset baseNow = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    private static string SessionKey(string kind, Guid sId) => $"{kind}:{sId:D}";

    private static string StepKey(string kind, Guid sId, Guid stId) => $"{kind}:{sId:D}:{stId:D}";

    [Fact]
    public async Task GetSessionRemindersAsync_checks_access_before_validation_and_never_calls_repository()
    {
        var repo = new RecordingReminderReadRepository();
        var sut = new SessionReminderReadQueries(
            new QueryAccessService(new StubActor(Guid.Empty)),
            new QueryRequestValidator(),
            repo
        );

        var result = await sut.GetSessionRemindersAsync(
            new SessionRemindersQuery(Guid.Empty, Offset: -1, Limit: 0)
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, result.Error!.Kind);
        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task GetSessionRemindersAsync_validates_query_and_paging_and_forwards_trusted_actor()
    {
        var repo = new RecordingReminderReadRepository();
        var sut = new SessionReminderReadQueries(
            new QueryAccessService(new StubActor(ownerId)),
            new QueryRequestValidator(),
            repo
        );

        var nullResult = await sut.GetSessionRemindersAsync(null!);
        Assert.Equal(QueryFailureKind.InvalidRequest, nullResult.Error!.Kind);
        Assert.Equal("query", nullResult.Error.Field);

        var emptySession = await sut.GetSessionRemindersAsync(
            new SessionRemindersQuery(Guid.Empty)
        );
        Assert.Equal(QueryFailureKind.InvalidRequest, emptySession.Error!.Kind);
        Assert.Equal("BrewSessionId", emptySession.Error.Field);

        var negOffset = await sut.GetSessionRemindersAsync(
            new SessionRemindersQuery(sessionId, Offset: -1, Limit: 10)
        );
        Assert.Equal(QueryFailureKind.InvalidRequest, negOffset.Error!.Kind);
        Assert.Equal("Offset", negOffset.Error.Field);

        var zeroLimit = await sut.GetSessionRemindersAsync(
            new SessionRemindersQuery(sessionId, Offset: 0, Limit: 0)
        );
        Assert.Equal(QueryFailureKind.InvalidRequest, zeroLimit.Error!.Kind);
        Assert.Equal("Limit", zeroLimit.Error.Field);

        var tooLargeLimit = await sut.GetSessionRemindersAsync(
            new SessionRemindersQuery(sessionId, Offset: 0, Limit: 201)
        );
        Assert.Equal(QueryFailureKind.InvalidRequest, tooLargeLimit.Error!.Kind);
        Assert.Equal("Limit", tooLargeLimit.Error.Field);

        Assert.Equal(0, repo.CallCount);

        var ok = await sut.GetSessionRemindersAsync(
            new SessionRemindersQuery(sessionId, Offset: 2, Limit: 25)
        );
        Assert.True(ok.IsSuccess);
        Assert.Equal(1, repo.CallCount);
        Assert.Equal(ownerId, repo.LastOwnerId);
        Assert.Equal(sessionId, repo.LastQuery!.BrewSessionId);
        Assert.Equal(2, repo.LastQuery.Offset);
        Assert.Equal(25, repo.LastQuery.Limit);
    }

    [Fact]
    public void Project_handles_unsaved_forecast_late_repeat_ack_stale_replacement_custom_and_obsolete()
    {
        var scope = new ReminderReconciliationScope(ownerId, planId, sessionId);
        var startedAt = baseNow.AddMinutes(-30);
        var mashInStart = baseNow.AddMinutes(-20);
        var stepBDue = baseNow.AddMinutes(10);

        var desired = new List<ReminderSchedule.Candidate>
        {
            // 1. WaterSalts: persisted Sent, last sent 6 min ago, repeat updated from 600 -> 300 => due 1 min ago
            new(
                ownerId,
                planId,
                sessionId,
                StepId: null,
                ReminderSchedule.KindWaterSalts,
                SessionKey(ReminderSchedule.KindWaterSalts, sessionId),
                startedAt,
                startedAt,
                DelaySeconds: null,
                RepeatSeconds: 300
            ),
            // 2. MashPh: persisted Acknowledged identical => suppressed
            new(
                ownerId,
                planId,
                sessionId,
                stepA,
                ReminderSchedule.KindMashPh,
                StepKey(ReminderSchedule.KindMashPh, sessionId, stepA),
                mashInStart.AddSeconds(900),
                mashInStart,
                DelaySeconds: 900,
                RepeatSeconds: 300
            ),
            // 3. StepDue for stepB: stale existing row with different planned time => replaced by projected insert gen 2
            new(
                ownerId,
                planId,
                sessionId,
                stepB,
                ReminderSchedule.KindStepDue,
                StepKey(ReminderSchedule.KindStepDue, sessionId, stepB),
                stepBDue,
                BasisActualStartAtUtc: null,
                DelaySeconds: null,
                RepeatSeconds: 300
            ),
            // 4. BoilGravity: unsaved forecast => projected insert gen 1, NotificationId == null, ConcurrencyVersion == null
            new(
                ownerId,
                planId,
                sessionId,
                stepB,
                ReminderSchedule.KindBoilGravity,
                StepKey(ReminderSchedule.KindBoilGravity, sessionId, stepB),
                baseNow.AddMinutes(5),
                baseNow.AddMinutes(5),
                DelaySeconds: null,
                RepeatSeconds: 300
            ),
        };

        var existing = new List<ExistingReminderNotification>
        {
            new(
                notifId1,
                ownerId,
                planId,
                sessionId,
                StepId: null,
                ReminderSchedule.KindWaterSalts,
                SessionKey(ReminderSchedule.KindWaterSalts, sessionId),
                startedAt,
                startedAt,
                DelaySeconds: null,
                ScheduleGeneration: 1,
                RepeatSeconds: 600,
                ReminderNotificationStatuses.Sent,
                AcknowledgedAtUtc: null,
                ConcurrencyVersion: 7,
                LastSuccessfulSentAtUtc: baseNow.AddMinutes(-6)
            ),
            new(
                notifId2,
                ownerId,
                planId,
                sessionId,
                stepA,
                ReminderSchedule.KindMashPh,
                StepKey(ReminderSchedule.KindMashPh, sessionId, stepA),
                mashInStart.AddSeconds(900),
                mashInStart,
                DelaySeconds: 900,
                ScheduleGeneration: 1,
                RepeatSeconds: 300,
                ReminderNotificationStatuses.Acknowledged,
                AcknowledgedAtUtc: baseNow.AddMinutes(-2),
                ConcurrencyVersion: 3,
                LastSuccessfulSentAtUtc: baseNow.AddMinutes(-4)
            ),
            new(
                notifId3,
                ownerId,
                planId,
                sessionId,
                stepB,
                ReminderSchedule.KindStepDue,
                StepKey(ReminderSchedule.KindStepDue, sessionId, stepB),
                stepBDue.AddMinutes(-5),
                BasisActualStartAtUtc: null,
                DelaySeconds: null,
                ScheduleGeneration: 1,
                RepeatSeconds: 300,
                ReminderNotificationStatuses.Pending,
                AcknowledgedAtUtc: null,
                ConcurrencyVersion: 2,
                LastSuccessfulSentAtUtc: null
            ),
            // Obsolete active reminder not in desired => suppressed
            new(
                Guid.Parse("66666666-6666-6666-6666-666666666664"),
                ownerId,
                planId,
                sessionId,
                stepA,
                ReminderSchedule.KindIodineTest,
                StepKey(ReminderSchedule.KindIodineTest, sessionId, stepA),
                baseNow.AddMinutes(-1),
                BasisActualStartAtUtc: null,
                DelaySeconds: null,
                ScheduleGeneration: 1,
                RepeatSeconds: 300,
                ReminderNotificationStatuses.Pending,
                AcknowledgedAtUtc: null,
                ConcurrencyVersion: 1,
                LastSuccessfulSentAtUtc: null
            ),
            // Custom reminder => suppressed
            new(
                Guid.Parse("66666666-6666-6666-6666-666666666665"),
                ownerId,
                planId,
                sessionId,
                StepId: null,
                ReminderReconciliation.KindCustom,
                "custom:1",
                baseNow.AddMinutes(-1),
                BasisActualStartAtUtc: null,
                DelaySeconds: null,
                ScheduleGeneration: 1,
                RepeatSeconds: 300,
                ReminderNotificationStatuses.Pending,
                AcknowledgedAtUtc: null,
                ConcurrencyVersion: 1,
                LastSuccessfulSentAtUtc: null
            ),
        };

        var input = new ReminderReconciliationInput(scope, desired, existing, baseNow);
        var page = ReminderReadProjection.Project(
            sessionId,
            planId,
            revisionId,
            input,
            offset: 0,
            limit: 50
        );

        Assert.Equal(sessionId, page.BrewSessionId);
        Assert.Equal(planId, page.BrewPlanId);
        Assert.Equal(revisionId, page.PlanRevisionId);
        Assert.Equal(baseNow, page.AsOfUtc);
        Assert.Equal(3, page.TotalCount);
        Assert.Equal(3, page.Items.Count);

        // Item 0: WaterSalts (due 1 min ago, persisted)
        var water = page.Items[0];
        Assert.Equal(ReminderSchedule.KindWaterSalts, water.Kind);
        Assert.Null(water.StepId);
        Assert.Equal(baseNow.AddMinutes(-1), water.NextDueAtUtc);
        Assert.True(water.IsDue);
        Assert.Equal(300, water.EffectiveRepeatSeconds);
        Assert.Equal(1, water.ScheduleGeneration);
        Assert.Equal(ReminderNotificationStatuses.Sent, water.Status);
        Assert.Equal(baseNow.AddMinutes(-6), water.LastSuccessfulSentAtUtc);
        Assert.Equal(notifId1, water.NotificationId);
        Assert.Equal(7L, water.ConcurrencyVersion);

        // Item 1: BoilGravity (unsaved forecast, due in 5 min)
        var boil = page.Items[1];
        Assert.Equal(ReminderSchedule.KindBoilGravity, boil.Kind);
        Assert.Equal(stepB, boil.StepId);
        Assert.Equal(baseNow.AddMinutes(5), boil.NextDueAtUtc);
        Assert.False(boil.IsDue);
        Assert.Equal(300, boil.EffectiveRepeatSeconds);
        Assert.Equal(1, boil.ScheduleGeneration);
        Assert.Equal(ReminderNotificationStatuses.Pending, boil.Status);
        Assert.Null(boil.LastSuccessfulSentAtUtc);
        Assert.Null(boil.NotificationId);
        Assert.Null(boil.ConcurrencyVersion);

        // Item 2: StepDue (stale replacement -> projected insert gen 2, no fake id)
        var stepDue = page.Items[2];
        Assert.Equal(ReminderSchedule.KindStepDue, stepDue.Kind);
        Assert.Equal(stepB, stepDue.StepId);
        Assert.Equal(stepBDue, stepDue.NextDueAtUtc);
        Assert.False(stepDue.IsDue);
        Assert.Equal(2, stepDue.ScheduleGeneration);
        Assert.Equal(ReminderNotificationStatuses.Pending, stepDue.Status);
        Assert.Null(stepDue.NotificationId);
        Assert.Null(stepDue.ConcurrencyVersion);
    }

    [Fact]
    public void Project_orders_ties_deterministically_and_slices_pages()
    {
        var scope = new ReminderReconciliationScope(ownerId, planId, sessionId);
        var tiedDue = baseNow.AddMinutes(5);
        var desired = new List<ReminderSchedule.Candidate>
        {
            new(
                ownerId,
                planId,
                sessionId,
                stepB,
                ReminderSchedule.KindStepDue,
                StepKey(ReminderSchedule.KindStepDue, sessionId, stepB),
                tiedDue,
                null,
                null,
                300
            ),
            new(
                ownerId,
                planId,
                sessionId,
                stepA,
                ReminderSchedule.KindStepDue,
                StepKey(ReminderSchedule.KindStepDue, sessionId, stepA),
                tiedDue,
                null,
                null,
                300
            ),
            new(
                ownerId,
                planId,
                sessionId,
                stepB,
                ReminderSchedule.KindBoilGravity,
                StepKey(ReminderSchedule.KindBoilGravity, sessionId, stepB),
                tiedDue,
                tiedDue,
                null,
                300
            ),
        };

        var input = new ReminderReconciliationInput(scope, desired, [], baseNow);
        var page1 = ReminderReadProjection.Project(
            sessionId,
            planId,
            revisionId,
            input,
            offset: 0,
            limit: 2
        );
        var page2 = ReminderReadProjection.Project(
            sessionId,
            planId,
            revisionId,
            input,
            offset: 2,
            limit: 2
        );

        Assert.Equal(3, page1.TotalCount);
        Assert.Equal(2, page1.Items.Count);
        Assert.Equal(ReminderSchedule.KindBoilGravity, page1.Items[0].Kind);
        Assert.Equal(ReminderSchedule.KindStepDue, page1.Items[1].Kind);
        Assert.Equal(stepA, page1.Items[1].StepId);

        Assert.Equal(3, page2.TotalCount);
        Assert.Single(page2.Items);
        Assert.Equal(ReminderSchedule.KindStepDue, page2.Items[0].Kind);
        Assert.Equal(stepB, page2.Items[0].StepId);
    }

    [Fact]
    public void Project_RejectsMismatchedInputScopeBeforeReturningData()
    {
        var scope = new ReminderReconciliationScope(ownerId, planId, sessionId);
        var input = new ReminderReconciliationInput(scope, [], [], baseNow);

        var mismatchedSessionId = Guid.Parse("ffffffff-ffff-4fff-8fff-fffffffffff1");
        Assert.Throws<ArgumentException>(() =>
            ReminderReadProjection.Project(
                mismatchedSessionId,
                planId,
                revisionId,
                input,
                offset: 0,
                limit: 10
            )
        );

        var mismatchedPlanId = Guid.Parse("ffffffff-ffff-4fff-8fff-fffffffffff2");
        Assert.Throws<ArgumentException>(() =>
            ReminderReadProjection.Project(
                sessionId,
                mismatchedPlanId,
                revisionId,
                input,
                offset: 0,
                limit: 10
            )
        );
    }

    private sealed class StubActor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;
        public bool CanMutateDomain => false;
    }

    private sealed class RecordingReminderReadRepository : ISessionReminderReadRepository
    {
        public int CallCount { get; private set; }
        public Guid LastOwnerId { get; private set; }
        public SessionRemindersQuery? LastQuery { get; private set; }

        public Task<QueryResult<SessionRemindersPage>> GetSessionRemindersAsync(
            Guid ownerId,
            SessionRemindersQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastOwnerId = ownerId;
            this.LastQuery = query;
            return Task.FromResult(
                QueryResult<SessionRemindersPage>.Success(
                    new SessionRemindersPage(
                        query.BrewSessionId,
                        planId,
                        revisionId,
                        baseNow,
                        0,
                        query.Offset,
                        query.Limit,
                        []
                    )
                )
            );
        }
    }
}
