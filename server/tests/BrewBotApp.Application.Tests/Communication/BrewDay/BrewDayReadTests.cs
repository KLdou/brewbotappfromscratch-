using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Communication.BrewDay;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Application.Notifications;
using Xunit;

namespace BrewBotApp.Application.Tests.Communication.BrewDay;

public sealed class BrewDayReadTests
{
    private static readonly Guid ownerUserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid foreignUserId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid sessionId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid otherSessionId = Guid.Parse(
        "44444444-4444-4444-4444-444444444444"
    );
    private static readonly Guid planId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid revisionId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid correlationId = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private static readonly Guid currentStepId = Guid.Parse("88888888-8888-8888-8888-888888888881");
    private static readonly Guid nextStepId = Guid.Parse("88888888-8888-8888-8888-888888888882");
    private static readonly Guid notificationId = Guid.Parse(
        "99999999-9999-9999-9999-999999999991"
    );

    private static readonly InventoryTurnConversationScope defaultScope = new(
        BotKey: "bot-main",
        ChatKey: "chat-42",
        ChannelOrThreadKey: "thread-7"
    );

    private static readonly DateTimeOffset baseUtc = new(2026, 12, 30, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("/status")]
    [InlineData("  /status  ")]
    [InlineData("\t/STATUS\r\n")]
    [InlineData("/StAtUs")]
    public async Task Status_ValidReadOnlyActor_RoutesToProgressQueryWithoutArchivesAndProjectsTypedFields(
        string commandText
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        harness.ProgressQueries.Handler = (_, _) =>
            Task.FromResult(QueryResult<BrewSessionProgress>.Success(CreateSampleProgress()));

        using var cts = new CancellationTokenSource();
        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: commandText),
            CreateTarget(),
            cts.Token
        );

        Assert.Equal(BrewDayReadOutcome.Status, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Null(result.Timers);
        Assert.Null(result.QueryFailureKind);

        var progressCall = Assert.Single(harness.ProgressQueries.Calls);
        Assert.Equal(sessionId, progressCall.Query.BrewSessionId);
        Assert.False(progressCall.Query.IncludeArchived);
        Assert.Null(progressCall.Query.AsOf);
        Assert.Equal(cts.Token, progressCall.Token);
        Assert.Empty(harness.ReminderQueries.Calls);

        Assert.NotNull(result.Status);
        Assert.Equal(sessionId, result.Status!.BrewSessionId);
        Assert.Equal("InProgress", result.Status.Status);
        Assert.Equal(2, result.Status.CompletedStepCount);
        Assert.Equal(5, result.Status.TotalStepCount);

        var currentStep = Assert.Single(result.Status.CurrentSteps);
        Assert.Equal(currentStepId, currentStep.StepId);
        Assert.Equal("Mash Rest", currentStep.Name);
        Assert.Equal("Active", currentStep.Status);
        Assert.Equal(900L, currentStep.RemainingSeconds);
        Assert.False(currentStep.IsOverdue);

        var nextStep = Assert.Single(result.Status.NextSteps);
        Assert.Equal(nextStepId, nextStep.StepId);
        Assert.Equal("Boil 60m", nextStep.Name);
        Assert.Equal("Pending", nextStep.Status);
        Assert.Equal(-120L, nextStep.RemainingSeconds);
        Assert.True(nextStep.IsOverdue);
    }

    [Fact]
    public void OutputTypes_DoNotExposeNotesFreeFormDescriptionsRawDtosOrActorData()
    {
        var forbiddenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Notes",
            "PlannedDescription",
            "ExpectedMeasurement",
            "OwnerUserId",
            "UserId",
            "ResolvedUserId",
            "BotKey",
            "ChatKey",
            "ChannelOrThreadKey",
            "Raw",
            "ErrorMessage",
            "Field",
        };

        var typesToInspect = new[]
        {
            typeof(BrewDayReadResult),
            typeof(BrewDayStatusView),
            typeof(BrewDayStepStatus),
            typeof(BrewDayTimersView),
            typeof(BrewDayTimerItem),
        };

        foreach (var type in typesToInspect)
        {
            foreach (var prop in type.GetProperties())
            {
                Assert.DoesNotContain(prop.Name, forbiddenNames);
                Assert.NotEqual(typeof(BrewSessionProgress), prop.PropertyType);
                Assert.NotEqual(typeof(BrewSessionStepProgressItem), prop.PropertyType);
                Assert.NotEqual(typeof(SessionRemindersPage), prop.PropertyType);
                Assert.NotEqual(typeof(SessionReminderItem), prop.PropertyType);
                Assert.NotEqual(typeof(QueryError), prop.PropertyType);
            }
        }
    }

    [Theory]
    [InlineData("/timers")]
    [InlineData("  /timers  ")]
    [InlineData("\n/TIMERS\t")]
    [InlineData("/TiMeRs")]
    public async Task Timers_ValidReadOnlyActor_RoutesToReminderQueryWithDefaultLimitAndMapsVirtualAndPersistedRows(
        string commandText
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var virtualRow = new SessionReminderItem(
            Kind: "StepStart",
            StepId: currentStepId,
            PlannedAtUtc: baseUtc.AddMinutes(10),
            BasisActualStartAtUtc: baseUtc,
            DelaySeconds: 0,
            NextDueAtUtc: baseUtc.AddMinutes(10),
            IsDue: true,
            EffectiveRepeatSeconds: 300,
            ScheduleGeneration: 1,
            Status: "Scheduled",
            LastSuccessfulSentAtUtc: null,
            NotificationId: null,
            ConcurrencyVersion: null
        );
        var persistedRow = new SessionReminderItem(
            Kind: "HopAddition",
            StepId: nextStepId,
            PlannedAtUtc: baseUtc.AddMinutes(30),
            BasisActualStartAtUtc: baseUtc,
            DelaySeconds: 60,
            NextDueAtUtc: baseUtc.AddMinutes(31),
            IsDue: false,
            EffectiveRepeatSeconds: null,
            ScheduleGeneration: 2,
            Status: "Pending",
            LastSuccessfulSentAtUtc: baseUtc.AddMinutes(5),
            NotificationId: notificationId,
            ConcurrencyVersion: 3
        );
        var page = new SessionRemindersPage(
            BrewSessionId: sessionId,
            BrewPlanId: planId,
            PlanRevisionId: revisionId,
            AsOfUtc: baseUtc,
            TotalCount: 2,
            Offset: 0,
            Limit: BrewDayReadHandler.DefaultRemindersLimit,
            Items: [virtualRow, persistedRow]
        );
        harness.ReminderQueries.Handler = (_, _) =>
            Task.FromResult(QueryResult<SessionRemindersPage>.Success(page));

        using var cts = new CancellationTokenSource();
        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: commandText),
            CreateTarget(),
            cts.Token
        );

        Assert.Equal(BrewDayReadOutcome.Timers, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Null(result.Status);
        Assert.Null(result.QueryFailureKind);

        var reminderCall = Assert.Single(harness.ReminderQueries.Calls);
        Assert.Equal(sessionId, reminderCall.Query.BrewSessionId);
        Assert.Equal(0, reminderCall.Query.Offset);
        Assert.Equal(BrewDayReadHandler.DefaultRemindersLimit, reminderCall.Query.Limit);
        Assert.Equal(cts.Token, reminderCall.Token);
        Assert.Empty(harness.ProgressQueries.Calls);

        Assert.NotNull(result.Timers);
        var timers = result.Timers!;
        Assert.Equal(sessionId, timers.BrewSessionId);
        Assert.Equal(baseUtc, timers.AsOfUtc);
        Assert.Equal(2, timers.TotalCount);
        Assert.Equal(0, timers.Offset);
        Assert.Equal(BrewDayReadHandler.DefaultRemindersLimit, timers.Limit);
        Assert.False(timers.IsEmpty);
        Assert.False(timers.IsPartial);
        Assert.False(timers.HasMore);
        Assert.Equal(2, timers.Items.Count);

        Assert.Equal("StepStart", timers.Items[0].Kind);
        Assert.Equal(currentStepId, timers.Items[0].StepId);
        Assert.Equal("Scheduled", timers.Items[0].Status);
        Assert.Equal(baseUtc.AddMinutes(10), timers.Items[0].PlannedAtUtc);
        Assert.Equal(baseUtc.AddMinutes(10), timers.Items[0].NextDueAtUtc);
        Assert.True(timers.Items[0].IsDue);
        Assert.Null(timers.Items[0].NotificationId);
        Assert.True(timers.Items[0].IsVirtual);

        Assert.Equal("HopAddition", timers.Items[1].Kind);
        Assert.Equal(nextStepId, timers.Items[1].StepId);
        Assert.Equal("Pending", timers.Items[1].Status);
        Assert.Equal(baseUtc.AddMinutes(30), timers.Items[1].PlannedAtUtc);
        Assert.Equal(baseUtc.AddMinutes(31), timers.Items[1].NextDueAtUtc);
        Assert.False(timers.Items[1].IsDue);
        Assert.Equal(notificationId, timers.Items[1].NotificationId);
        Assert.False(timers.Items[1].IsVirtual);
    }

    [Fact]
    public async Task Timers_EmptySession_SetsIsEmptyTrueAndIsPartialFalse()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var page = new SessionRemindersPage(
            BrewSessionId: sessionId,
            BrewPlanId: planId,
            PlanRevisionId: revisionId,
            AsOfUtc: baseUtc,
            TotalCount: 0,
            Offset: 0,
            Limit: BrewDayReadHandler.DefaultRemindersLimit,
            Items: []
        );
        harness.ReminderQueries.Handler = (_, _) =>
            Task.FromResult(QueryResult<SessionRemindersPage>.Success(page));

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/timers"),
            CreateTarget()
        );

        Assert.Equal(BrewDayReadOutcome.Timers, result.Outcome);
        Assert.NotNull(result.Timers);
        Assert.True(result.Timers!.IsEmpty);
        Assert.False(result.Timers.IsPartial);
        Assert.False(result.Timers.HasMore);
        Assert.Equal(0, result.Timers.TotalCount);
        Assert.Empty(result.Timers.Items);
    }

    [Fact]
    public async Task Timers_PagedFirstSlice_DistinguishesPartialAndHasMoreFromEmpty()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var items = Enumerable
            .Range(0, BrewDayReadHandler.DefaultRemindersLimit)
            .Select(index => new SessionReminderItem(
                Kind: "StepStart",
                StepId: null,
                PlannedAtUtc: baseUtc.AddMinutes(index),
                BasisActualStartAtUtc: null,
                DelaySeconds: null,
                NextDueAtUtc: baseUtc.AddMinutes(index),
                IsDue: false,
                EffectiveRepeatSeconds: null,
                ScheduleGeneration: 1,
                Status: "Scheduled",
                LastSuccessfulSentAtUtc: null,
                NotificationId: null,
                ConcurrencyVersion: null
            ))
            .ToArray();
        var page = new SessionRemindersPage(
            BrewSessionId: sessionId,
            BrewPlanId: planId,
            PlanRevisionId: revisionId,
            AsOfUtc: baseUtc,
            TotalCount: 75,
            Offset: 0,
            Limit: BrewDayReadHandler.DefaultRemindersLimit,
            Items: items
        );
        harness.ReminderQueries.Handler = (_, _) =>
            Task.FromResult(QueryResult<SessionRemindersPage>.Success(page));

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/timers"),
            CreateTarget()
        );

        Assert.Equal(BrewDayReadOutcome.Timers, result.Outcome);
        Assert.NotNull(result.Timers);
        Assert.False(result.Timers!.IsEmpty);
        Assert.True(result.Timers.IsPartial);
        Assert.True(result.Timers.HasMore);
        Assert.Equal(75, result.Timers.TotalCount);
        Assert.Equal(BrewDayReadHandler.DefaultRemindersLimit, result.Timers.Items.Count);
    }

    [Fact]
    public async Task Timers_TrustedPositiveOffsetTailSlice_ForwardsOffsetAndMarksPartialWithoutHasMore()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var page = new SessionRemindersPage(
            BrewSessionId: sessionId,
            BrewPlanId: planId,
            PlanRevisionId: revisionId,
            AsOfUtc: baseUtc,
            TotalCount: 51,
            Offset: 50,
            Limit: BrewDayReadHandler.DefaultRemindersLimit,
            Items:
            [
                new SessionReminderItem(
                    Kind: "BoilEnd",
                    StepId: nextStepId,
                    PlannedAtUtc: baseUtc.AddHours(1),
                    BasisActualStartAtUtc: baseUtc,
                    DelaySeconds: 0,
                    NextDueAtUtc: baseUtc.AddHours(1),
                    IsDue: false,
                    EffectiveRepeatSeconds: null,
                    ScheduleGeneration: 1,
                    Status: "Scheduled",
                    LastSuccessfulSentAtUtc: null,
                    NotificationId: null,
                    ConcurrencyVersion: null
                ),
            ]
        );
        harness.ReminderQueries.Handler = (_, _) =>
            Task.FromResult(QueryResult<SessionRemindersPage>.Success(page));

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/timers"),
            CreateTarget(remindersOffset: 50)
        );

        Assert.Equal(BrewDayReadOutcome.Timers, result.Outcome);
        var reminderCall = Assert.Single(harness.ReminderQueries.Calls);
        Assert.Equal(50, reminderCall.Query.Offset);
        Assert.Equal(BrewDayReadHandler.DefaultRemindersLimit, reminderCall.Query.Limit);

        Assert.NotNull(result.Timers);
        Assert.False(result.Timers!.IsEmpty);
        Assert.True(result.Timers.IsPartial);
        Assert.False(result.Timers.HasMore);
        Assert.Equal(50, result.Timers.Offset);
        Assert.Single(result.Timers.Items);
    }

    [Fact]
    public async Task Timers_OffsetBeyondTotalCount_IsPartialNotEmpty()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var page = new SessionRemindersPage(
            BrewSessionId: sessionId,
            BrewPlanId: planId,
            PlanRevisionId: revisionId,
            AsOfUtc: baseUtc,
            TotalCount: 10,
            Offset: 50,
            Limit: BrewDayReadHandler.DefaultRemindersLimit,
            Items: []
        );
        harness.ReminderQueries.Handler = (_, _) =>
            Task.FromResult(QueryResult<SessionRemindersPage>.Success(page));

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/timers"),
            CreateTarget(remindersOffset: 50)
        );

        Assert.Equal(BrewDayReadOutcome.Timers, result.Outcome);
        Assert.NotNull(result.Timers);
        Assert.False(result.Timers!.IsEmpty);
        Assert.True(result.Timers.IsPartial);
        Assert.False(result.Timers.HasMore);
        Assert.Empty(result.Timers.Items);
    }

    [Theory]
    [InlineData("hello")]
    [InlineData("status")]
    [InlineData("timers")]
    [InlineData("/stock")]
    [InlineData("/help")]
    [InlineData("/status now")]
    [InlineData("/status@brewbot")]
    [InlineData("/timers 2")]
    [InlineData("/timers\nextra")]
    public async Task NonMatchingOrMalformedCommands_ReturnUnhandledWithoutQuerying(string text)
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);

        var result = await harness.Handler.HandleAsync(CreateEnvelope(text: text), CreateTarget());

        Assert.Equal(BrewDayReadOutcome.Unhandled, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Null(result.Status);
        Assert.Null(result.Timers);
        Assert.Null(result.QueryFailureKind);
        Assert.Empty(harness.ProgressQueries.Calls);
        Assert.Empty(harness.ReminderQueries.Calls);
    }

    [Theory]
    [InlineData("/status")]
    [InlineData("/timers")]
    public async Task MissingTarget_ReturnsSessionSelectionRequiredWithoutQuerying(string command)
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);

        var result = await harness.Handler.HandleAsync(CreateEnvelope(text: command), target: null);

        Assert.Equal(BrewDayReadOutcome.SessionSelectionRequired, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Empty(harness.ProgressQueries.Calls);
        Assert.Empty(harness.ReminderQueries.Calls);
    }

    [Fact]
    public async Task EmptyCorrelationId_ReturnsInvalidRequestWithoutQuerying()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(correlationIdOverride: Guid.Empty),
            CreateTarget()
        );

        Assert.Equal(BrewDayReadOutcome.InvalidRequest, result.Outcome);
        Assert.Equal(Guid.Empty, result.CorrelationId);
        Assert.Empty(harness.ProgressQueries.Calls);
        Assert.Empty(harness.ReminderQueries.Calls);
    }

    [Fact]
    public async Task EmptyActorUserId_ReturnsAuthenticationRequiredWithoutQuerying()
    {
        var harness = CreateHarness(Guid.Empty, canMutateDomain: false);

        var result = await harness.Handler.HandleAsync(CreateEnvelope(), CreateTarget());

        Assert.Equal(BrewDayReadOutcome.AuthenticationRequired, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Empty(harness.ProgressQueries.Calls);
        Assert.Empty(harness.ReminderQueries.Calls);
    }

    [Theory]
    [InlineData(false, true, false, false)]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, true, false)]
    [InlineData(true, true, false, true)]
    public async Task IdentityDenials_ReturnPermissionDeniedWithoutQuerying(
        bool isAllowed,
        bool isActive,
        bool emptyResolvedUser,
        bool foreignResolvedUser
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        var resolvedUserId = emptyResolvedUser
            ? Guid.Empty
            : (foreignResolvedUser ? foreignUserId : ownerUserId);

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(
                resolvedUserIdOverride: resolvedUserId,
                isIdentityAllowed: isAllowed,
                isIdentityActive: isActive
            ),
            CreateTarget()
        );

        Assert.Equal(BrewDayReadOutcome.PermissionDenied, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Empty(harness.ProgressQueries.Calls);
        Assert.Empty(harness.ReminderQueries.Calls);
    }

    [Theory]
    [InlineData(InventoryTurnUpdateKind.Voice)]
    [InlineData(InventoryTurnUpdateKind.Photo)]
    [InlineData(InventoryTurnUpdateKind.CallbackQuery)]
    [InlineData(InventoryTurnUpdateKind.Unknown)]
    public async Task NonTextUpdateKind_ReturnsUnsupportedUpdateKindWithoutQuerying(
        InventoryTurnUpdateKind updateKind
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(updateKind: updateKind),
            CreateTarget()
        );

        Assert.Equal(BrewDayReadOutcome.UnsupportedUpdateKind, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Empty(harness.ProgressQueries.Calls);
        Assert.Empty(harness.ReminderQueries.Calls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \t\r\n  ")]
    public async Task BlankText_ReturnsInvalidRequestWithoutQuerying(string? text)
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);

        var result = await harness.Handler.HandleAsync(CreateEnvelope(text: text), CreateTarget());

        Assert.Equal(BrewDayReadOutcome.InvalidRequest, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Empty(harness.ProgressQueries.Calls);
        Assert.Empty(harness.ReminderQueries.Calls);
    }

    [Fact]
    public async Task EmptyTargetIdsOrNegativeOffset_ReturnInvalidRequestWithoutQuerying()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);

        var emptyOwnerResult = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/status"),
            CreateTarget(ownerUserIdOverride: Guid.Empty)
        );
        var emptySessionResult = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/status"),
            CreateTarget(brewSessionIdOverride: Guid.Empty)
        );
        var negativeOffsetResult = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/timers"),
            CreateTarget(remindersOffset: -1)
        );

        Assert.Equal(BrewDayReadOutcome.InvalidRequest, emptyOwnerResult.Outcome);
        Assert.Equal(BrewDayReadOutcome.InvalidRequest, emptySessionResult.Outcome);
        Assert.Equal(BrewDayReadOutcome.InvalidRequest, negativeOffsetResult.Outcome);
        Assert.Empty(harness.ProgressQueries.Calls);
        Assert.Empty(harness.ReminderQueries.Calls);
    }

    [Fact]
    public async Task MissingOrBlankScopeKeys_ReturnInvalidRequestWithoutQuerying()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        var badScopes = new InventoryTurnConversationScope?[]
        {
            null,
            new("", "chat-42", "thread-7"),
            new("   ", "chat-42", "thread-7"),
            new("bot-main", "", "thread-7"),
            new("bot-main", "chat-42", " "),
        };

        foreach (var badScope in badScopes)
        {
            var envResult = await harness.Handler.HandleAsync(
                CreateEnvelope(scopeOverride: badScope, useScopeOverride: true),
                CreateTarget()
            );
            var targetResult = await harness.Handler.HandleAsync(
                CreateEnvelope(),
                CreateTarget(scopeOverride: badScope, useScopeOverride: true)
            );

            Assert.Equal(BrewDayReadOutcome.InvalidRequest, envResult.Outcome);
            Assert.Equal(correlationId, envResult.CorrelationId);
            Assert.Equal(BrewDayReadOutcome.InvalidRequest, targetResult.Outcome);
            Assert.Equal(correlationId, targetResult.CorrelationId);
        }

        Assert.Empty(harness.ProgressQueries.Calls);
        Assert.Empty(harness.ReminderQueries.Calls);
    }

    [Fact]
    public async Task WrongTargetOwner_ReturnsPermissionDeniedWithoutQuerying()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/status"),
            CreateTarget(ownerUserIdOverride: foreignUserId)
        );

        Assert.Equal(BrewDayReadOutcome.PermissionDenied, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Empty(harness.ProgressQueries.Calls);
        Assert.Empty(harness.ReminderQueries.Calls);
    }

    [Theory]
    [InlineData("bot-other", "chat-42", "thread-7")]
    [InlineData("BOT-MAIN", "chat-42", "thread-7")]
    [InlineData("bot-main", "chat-99", "thread-7")]
    [InlineData("bot-main", "CHAT-42", "thread-7")]
    [InlineData("bot-main", "chat-42", "thread-8")]
    [InlineData("bot-main", "chat-42", "THREAD-7")]
    public async Task MismatchedScopeIncludingCaseDifference_ReturnsPermissionDeniedWithoutQuerying(
        string botKey,
        string chatKey,
        string threadKey
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        var mismatchedScope = new InventoryTurnConversationScope(botKey, chatKey, threadKey);

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/timers"),
            CreateTarget(scopeOverride: mismatchedScope, useScopeOverride: true)
        );

        Assert.Equal(BrewDayReadOutcome.PermissionDenied, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Empty(harness.ProgressQueries.Calls);
        Assert.Empty(harness.ReminderQueries.Calls);
    }

    [Theory]
    [InlineData(QueryFailureKind.NotFound)]
    [InlineData(QueryFailureKind.PermissionDenied)]
    [InlineData(QueryFailureKind.InvalidRequest)]
    [InlineData(QueryFailureKind.InvalidData)]
    [InlineData(QueryFailureKind.AuthenticationRequired)]
    public async Task Status_QueryFailure_PreservesFailureKindWithNoStatusPayload(
        QueryFailureKind failureKind
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        harness.ProgressQueries.Handler = (_, _) =>
            Task.FromResult(
                QueryResult<BrewSessionProgress>.Failure(
                    new QueryError(failureKind, "internal_field_secret")
                )
            );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/status"),
            CreateTarget()
        );

        Assert.Equal(BrewDayReadOutcome.QueryFailed, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Equal(failureKind, result.QueryFailureKind);
        Assert.Null(result.Status);
        Assert.Null(result.Timers);
    }

    [Theory]
    [InlineData(QueryFailureKind.NotFound)]
    [InlineData(QueryFailureKind.PermissionDenied)]
    [InlineData(QueryFailureKind.InvalidRequest)]
    public async Task Timers_QueryFailure_PreservesFailureKindWithNoTimersPayload(
        QueryFailureKind failureKind
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        harness.ReminderQueries.Handler = (_, _) =>
            Task.FromResult(
                QueryResult<SessionRemindersPage>.Failure(
                    new QueryError(failureKind, "internal_field_secret")
                )
            );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/timers"),
            CreateTarget()
        );

        Assert.Equal(BrewDayReadOutcome.QueryFailed, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Equal(failureKind, result.QueryFailureKind);
        Assert.Null(result.Timers);
        Assert.Null(result.Status);
    }

    [Fact]
    public async Task Status_UnexpectedResponseSessionId_ReturnsInvalidQueryResponseWithoutData()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        harness.ProgressQueries.Handler = (_, _) =>
            Task.FromResult(
                QueryResult<BrewSessionProgress>.Success(
                    CreateSampleProgress(brewSessionIdOverride: otherSessionId)
                )
            );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/status"),
            CreateTarget()
        );

        Assert.Equal(BrewDayReadOutcome.InvalidQueryResponse, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Null(result.Status);
        Assert.Null(result.QueryFailureKind);
    }

    [Fact]
    public async Task Timers_UnexpectedResponseSessionId_ReturnsInvalidQueryResponseWithoutData()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var wrongSessionPage = new SessionRemindersPage(
            BrewSessionId: otherSessionId,
            BrewPlanId: planId,
            PlanRevisionId: revisionId,
            AsOfUtc: baseUtc,
            TotalCount: 0,
            Offset: 0,
            Limit: BrewDayReadHandler.DefaultRemindersLimit,
            Items: []
        );
        harness.ReminderQueries.Handler = (_, _) =>
            Task.FromResult(QueryResult<SessionRemindersPage>.Success(wrongSessionPage));

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/timers"),
            CreateTarget()
        );

        Assert.Equal(BrewDayReadOutcome.InvalidQueryResponse, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Null(result.Timers);
        Assert.Null(result.QueryFailureKind);
    }

    [Fact]
    public async Task Timers_InconsistentPageMetadata_ReturnsInvalidQueryResponse()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var badOffsetPage = new SessionRemindersPage(
            BrewSessionId: sessionId,
            BrewPlanId: planId,
            PlanRevisionId: revisionId,
            AsOfUtc: baseUtc,
            TotalCount: 1,
            Offset: 10,
            Limit: BrewDayReadHandler.DefaultRemindersLimit,
            Items: []
        );
        harness.ReminderQueries.Handler = (_, _) =>
            Task.FromResult(QueryResult<SessionRemindersPage>.Success(badOffsetPage));

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/timers"),
            CreateTarget(remindersOffset: 0)
        );

        Assert.Equal(BrewDayReadOutcome.InvalidQueryResponse, result.Outcome);
        Assert.Null(result.Timers);
    }

    [Fact]
    public async Task Status_CompletedExceedsTotal_ReturnsInvalidQueryResponseWithoutPayload()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var impossibleProgress = CreateSampleProgress() with
        {
            CompletedStepCount = 6,
            TotalStepCount = 5,
        };
        harness.ProgressQueries.Handler = (_, _) =>
            Task.FromResult(QueryResult<BrewSessionProgress>.Success(impossibleProgress));

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/status"),
            CreateTarget()
        );

        Assert.Equal(BrewDayReadOutcome.InvalidQueryResponse, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Null(result.Status);
        Assert.Null(result.Timers);
        Assert.Null(result.QueryFailureKind);
    }

    [Fact]
    public async Task Timers_PageLargerThanLimit_ReturnsInvalidQueryResponseWithoutPayload()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var oversizedItems = CreateReminderItems(BrewDayReadHandler.DefaultRemindersLimit + 1);
        var oversizedPage = new SessionRemindersPage(
            BrewSessionId: sessionId,
            BrewPlanId: planId,
            PlanRevisionId: revisionId,
            AsOfUtc: baseUtc,
            TotalCount: 60,
            Offset: 0,
            Limit: BrewDayReadHandler.DefaultRemindersLimit,
            Items: oversizedItems
        );
        harness.ReminderQueries.Handler = (_, _) =>
            Task.FromResult(QueryResult<SessionRemindersPage>.Success(oversizedPage));

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/timers"),
            CreateTarget(remindersOffset: 0)
        );

        Assert.Equal(BrewDayReadOutcome.InvalidQueryResponse, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Null(result.Timers);
        Assert.Null(result.Status);
        Assert.Null(result.QueryFailureKind);
    }

    [Theory]
    [InlineData(51, 50, 2)]
    [InlineData(10, 50, 1)]
    [InlineData(int.MaxValue, int.MaxValue, 1)]
    [InlineData(int.MaxValue, int.MaxValue - 1, 2)]
    public async Task Timers_NonEmptyRowsPastTotalIncludingIntOverflow_ReturnsInvalidQueryResponseWithoutPayload(
        int totalCount,
        int offset,
        int itemCount
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var invalidPage = new SessionRemindersPage(
            BrewSessionId: sessionId,
            BrewPlanId: planId,
            PlanRevisionId: revisionId,
            AsOfUtc: baseUtc,
            TotalCount: totalCount,
            Offset: offset,
            Limit: BrewDayReadHandler.DefaultRemindersLimit,
            Items: CreateReminderItems(itemCount)
        );
        harness.ReminderQueries.Handler = (_, _) =>
            Task.FromResult(QueryResult<SessionRemindersPage>.Success(invalidPage));

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/timers"),
            CreateTarget(remindersOffset: offset)
        );

        Assert.Equal(BrewDayReadOutcome.InvalidQueryResponse, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Null(result.Timers);
        Assert.Null(result.Status);
        Assert.Null(result.QueryFailureKind);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(60, 50)]
    public async Task Timers_NoRowsWhenOffsetLessThanTotal_ReturnsInvalidQueryResponseWithoutPayload(
        int totalCount,
        int offset
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var stalledPage = new SessionRemindersPage(
            BrewSessionId: sessionId,
            BrewPlanId: planId,
            PlanRevisionId: revisionId,
            AsOfUtc: baseUtc,
            TotalCount: totalCount,
            Offset: offset,
            Limit: BrewDayReadHandler.DefaultRemindersLimit,
            Items: []
        );
        harness.ReminderQueries.Handler = (_, _) =>
            Task.FromResult(QueryResult<SessionRemindersPage>.Success(stalledPage));

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/timers"),
            CreateTarget(remindersOffset: offset)
        );

        Assert.Equal(BrewDayReadOutcome.InvalidQueryResponse, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Null(result.Timers);
        Assert.Null(result.Status);
        Assert.Null(result.QueryFailureKind);
    }

    [Fact]
    public async Task Timers_OffsetEqualsTotalCount_IsValidEmptyPartialWithoutHasMore()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var page = new SessionRemindersPage(
            BrewSessionId: sessionId,
            BrewPlanId: planId,
            PlanRevisionId: revisionId,
            AsOfUtc: baseUtc,
            TotalCount: 10,
            Offset: 10,
            Limit: BrewDayReadHandler.DefaultRemindersLimit,
            Items: []
        );
        harness.ReminderQueries.Handler = (_, _) =>
            Task.FromResult(QueryResult<SessionRemindersPage>.Success(page));

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/timers"),
            CreateTarget(remindersOffset: 10)
        );

        Assert.Equal(BrewDayReadOutcome.Timers, result.Outcome);
        Assert.NotNull(result.Timers);
        Assert.False(result.Timers!.IsEmpty);
        Assert.True(result.Timers.IsPartial);
        Assert.False(result.Timers.HasMore);
        Assert.Equal(10, result.Timers.TotalCount);
        Assert.Equal(10, result.Timers.Offset);
        Assert.Empty(result.Timers.Items);
    }

    [Fact]
    public async Task Timers_ActualReminderReadProjection_PreservesOrderVirtualItemsPartialPagesAndEmptyTail()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var scope = new ReminderReconciliationScope(ownerUserId, planId, sessionId);
        var waterSaltsKey = $"{ReminderSchedule.KindWaterSalts}:{sessionId:D}";
        var desired = new List<ReminderSchedule.Candidate>(52)
        {
            new(
                UserId: ownerUserId,
                BrewPlanId: planId,
                BrewSessionId: sessionId,
                StepId: null,
                Kind: ReminderSchedule.KindWaterSalts,
                DeduplicationKey: waterSaltsKey,
                PlannedAtUtc: baseUtc.AddMinutes(-10),
                BasisActualStartAtUtc: null,
                DelaySeconds: null,
                RepeatSeconds: 300
            ),
        };
        for (var i = 1; i <= 51; i++)
        {
            var stepId = Guid.Parse($"88888888-8888-8888-8888-{i:000000000000}");
            desired.Add(
                new ReminderSchedule.Candidate(
                    UserId: ownerUserId,
                    BrewPlanId: planId,
                    BrewSessionId: sessionId,
                    StepId: stepId,
                    Kind: ReminderSchedule.KindStepDue,
                    DeduplicationKey: $"{ReminderSchedule.KindStepDue}:{sessionId:D}:{stepId:D}",
                    PlannedAtUtc: baseUtc.AddMinutes(i),
                    BasisActualStartAtUtc: null,
                    DelaySeconds: null,
                    RepeatSeconds: 300
                )
            );
        }

        var existing = new List<ExistingReminderNotification>
        {
            new(
                NotificationId: notificationId,
                UserId: ownerUserId,
                BrewPlanId: planId,
                BrewSessionId: sessionId,
                StepId: null,
                Kind: ReminderSchedule.KindWaterSalts,
                DeduplicationKey: waterSaltsKey,
                PlannedAtUtc: baseUtc.AddMinutes(-10),
                BasisActualStartAtUtc: null,
                DelaySeconds: null,
                ScheduleGeneration: 1,
                RepeatSeconds: 300,
                Status: ReminderNotificationStatuses.Sent,
                AcknowledgedAtUtc: null,
                ConcurrencyVersion: 2,
                LastSuccessfulSentAtUtc: baseUtc.AddMinutes(-6)
            ),
        };
        var input = new ReminderReconciliationInput(scope, desired, existing, baseUtc);

        harness.ReminderQueries.Handler = (query, _) =>
            Task.FromResult(
                QueryResult<SessionRemindersPage>.Success(
                    ReminderReadProjection.Project(
                        query.BrewSessionId,
                        planId,
                        revisionId,
                        input,
                        query.Offset,
                        query.Limit
                    )
                )
            );

        var firstPageResult = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/timers"),
            CreateTarget(remindersOffset: 0)
        );
        Assert.Equal(BrewDayReadOutcome.Timers, firstPageResult.Outcome);
        Assert.NotNull(firstPageResult.Timers);
        Assert.Equal(baseUtc, firstPageResult.Timers!.AsOfUtc);
        Assert.Equal(52, firstPageResult.Timers.TotalCount);
        Assert.Equal(0, firstPageResult.Timers.Offset);
        Assert.Equal(BrewDayReadHandler.DefaultRemindersLimit, firstPageResult.Timers.Limit);
        Assert.False(firstPageResult.Timers.IsEmpty);
        Assert.True(firstPageResult.Timers.IsPartial);
        Assert.True(firstPageResult.Timers.HasMore);
        Assert.Equal(BrewDayReadHandler.DefaultRemindersLimit, firstPageResult.Timers.Items.Count);
        Assert.Equal(ReminderSchedule.KindWaterSalts, firstPageResult.Timers.Items[0].Kind);
        Assert.Equal(notificationId, firstPageResult.Timers.Items[0].NotificationId);
        Assert.False(firstPageResult.Timers.Items[0].IsVirtual);
        Assert.True(firstPageResult.Timers.Items[0].IsDue);
        Assert.Equal(ReminderSchedule.KindStepDue, firstPageResult.Timers.Items[1].Kind);
        Assert.Null(firstPageResult.Timers.Items[1].NotificationId);
        Assert.True(firstPageResult.Timers.Items[1].IsVirtual);
        Assert.False(firstPageResult.Timers.Items[1].IsDue);
        Assert.Equal(baseUtc.AddMinutes(1), firstPageResult.Timers.Items[1].PlannedAtUtc);
        Assert.Equal(baseUtc.AddMinutes(1), firstPageResult.Timers.Items[1].NextDueAtUtc);

        var secondPageResult = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/timers"),
            CreateTarget(remindersOffset: 50)
        );
        Assert.Equal(BrewDayReadOutcome.Timers, secondPageResult.Outcome);
        Assert.NotNull(secondPageResult.Timers);
        Assert.Equal(52, secondPageResult.Timers!.TotalCount);
        Assert.Equal(50, secondPageResult.Timers.Offset);
        Assert.False(secondPageResult.Timers.IsEmpty);
        Assert.True(secondPageResult.Timers.IsPartial);
        Assert.False(secondPageResult.Timers.HasMore);
        Assert.Equal(2, secondPageResult.Timers.Items.Count);
        Assert.All(secondPageResult.Timers.Items, static item => Assert.True(item.IsVirtual));
        Assert.Equal(baseUtc.AddMinutes(50), secondPageResult.Timers.Items[0].NextDueAtUtc);
        Assert.Equal(baseUtc.AddMinutes(51), secondPageResult.Timers.Items[1].NextDueAtUtc);

        var equalTailResult = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/timers"),
            CreateTarget(remindersOffset: 52)
        );
        Assert.Equal(BrewDayReadOutcome.Timers, equalTailResult.Outcome);
        Assert.NotNull(equalTailResult.Timers);
        Assert.False(equalTailResult.Timers!.IsEmpty);
        Assert.True(equalTailResult.Timers.IsPartial);
        Assert.False(equalTailResult.Timers.HasMore);
        Assert.Empty(equalTailResult.Timers.Items);

        var beyondTailResult = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/timers"),
            CreateTarget(remindersOffset: 100)
        );
        Assert.Equal(BrewDayReadOutcome.Timers, beyondTailResult.Outcome);
        Assert.NotNull(beyondTailResult.Timers);
        Assert.False(beyondTailResult.Timers!.IsEmpty);
        Assert.True(beyondTailResult.Timers.IsPartial);
        Assert.False(beyondTailResult.Timers.HasMore);
        Assert.Empty(beyondTailResult.Timers.Items);
    }

    private static SessionReminderItem[] CreateReminderItems(int count) =>
        Enumerable
            .Range(0, count)
            .Select(index => new SessionReminderItem(
                Kind: "StepStart",
                StepId: null,
                PlannedAtUtc: baseUtc.AddMinutes(index),
                BasisActualStartAtUtc: null,
                DelaySeconds: null,
                NextDueAtUtc: baseUtc.AddMinutes(index),
                IsDue: false,
                EffectiveRepeatSeconds: null,
                ScheduleGeneration: 1,
                Status: "Scheduled",
                LastSuccessfulSentAtUtc: null,
                NotificationId: null,
                ConcurrencyVersion: null
            ))
            .ToArray();

    [Fact]
    public async Task PreCanceledToken_ThrowsOperationCanceledExceptionWithoutQuerying()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            harness.Handler.HandleAsync(CreateEnvelope(), CreateTarget(), cts.Token)
        );

        Assert.Empty(harness.ProgressQueries.Calls);
        Assert.Empty(harness.ReminderQueries.Calls);
    }

    [Fact]
    public async Task CancellationDuringQuery_PropagatesOperationCanceledException()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        using var cts = new CancellationTokenSource();
        harness.ProgressQueries.Handler = (_, token) =>
        {
            cts.Cancel();
            token.ThrowIfCancellationRequested();
            return Task.FromResult(
                QueryResult<BrewSessionProgress>.Success(CreateSampleProgress())
            );
        };

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            harness.Handler.HandleAsync(CreateEnvelope(), CreateTarget(), cts.Token)
        );
    }

    private static (
        BrewDayReadHandler Handler,
        RecordingBrewSessionProgressQueries ProgressQueries,
        RecordingSessionReminderReadQueries ReminderQueries
    ) CreateHarness(Guid actorUserId, bool canMutateDomain)
    {
        var actorContext = new StubBrewDayActorContext(actorUserId, canMutateDomain);
        var progressQueries = new RecordingBrewSessionProgressQueries();
        var reminderQueries = new RecordingSessionReminderReadQueries();
        var handler = new BrewDayReadHandler(actorContext, progressQueries, reminderQueries);
        return (handler, progressQueries, reminderQueries);
    }

    private static InventoryVerifiedTurnEnvelope CreateEnvelope(
        Guid? correlationIdOverride = null,
        Guid? resolvedUserIdOverride = null,
        bool isIdentityAllowed = true,
        bool isIdentityActive = true,
        InventoryTurnUpdateKind updateKind = InventoryTurnUpdateKind.TextMessage,
        string? text = "/status",
        InventoryTurnConversationScope? scopeOverride = null,
        bool useScopeOverride = false
    ) =>
        new(
            CorrelationId: correlationIdOverride ?? correlationId,
            ResolvedUserId: resolvedUserIdOverride ?? ownerUserId,
            IsIdentityAllowed: isIdentityAllowed,
            IsIdentityActive: isIdentityActive,
            UpdateKind: updateKind,
            Text: text,
            ConversationScope: useScopeOverride ? scopeOverride : defaultScope
        );

    private static BrewDayReadTarget CreateTarget(
        Guid? ownerUserIdOverride = null,
        InventoryTurnConversationScope? scopeOverride = null,
        bool useScopeOverride = false,
        Guid? brewSessionIdOverride = null,
        int remindersOffset = 0
    ) =>
        new(
            OwnerUserId: ownerUserIdOverride ?? ownerUserId,
            ConversationScope: useScopeOverride ? scopeOverride : defaultScope,
            BrewSessionId: brewSessionIdOverride ?? sessionId,
            RemindersOffset: remindersOffset
        );

    private static BrewSessionProgress CreateSampleProgress(Guid? brewSessionIdOverride = null)
    {
        var currentStep = new BrewSessionStepProgressItem(
            StepId: currentStepId,
            PlanStepId: null,
            ParentStepId: null,
            Kind: "Mash",
            NameSnapshot: "Mash Rest",
            Position: 1,
            Status: "Active",
            ConcurrencyVersion: 2,
            EstimatedStartAt: baseUtc,
            EstimatedEndAt: baseUtc.AddMinutes(60),
            ActualStartAt: baseUtc,
            ActualEndAt: null,
            ConfirmedAt: null,
            Notes: "Sensitive brewer note",
            PlannedDurationSeconds: 3600,
            PlannedRelativeOffsetSeconds: 0,
            PlannedTemperatureMinC: 65m,
            PlannedTemperatureMaxC: 67m,
            PlannedPhMin: 5.2m,
            PlannedPhMax: 5.4m,
            ExpectedMeasurement: "Temperature",
            PlannedDescription: "Free-form description that must not leak",
            ElapsedSeconds: 2700,
            RemainingSeconds: 900,
            IsOverdue: false
        );

        var nextStep = new BrewSessionStepProgressItem(
            StepId: nextStepId,
            PlanStepId: null,
            ParentStepId: null,
            Kind: "Boil",
            NameSnapshot: "Boil 60m",
            Position: 2,
            Status: "Pending",
            ConcurrencyVersion: 1,
            EstimatedStartAt: baseUtc.AddMinutes(60),
            EstimatedEndAt: baseUtc.AddMinutes(120),
            ActualStartAt: null,
            ActualEndAt: null,
            ConfirmedAt: null,
            Notes: "Another private note",
            PlannedDurationSeconds: 3600,
            PlannedRelativeOffsetSeconds: 3600,
            PlannedTemperatureMinC: 100m,
            PlannedTemperatureMaxC: 100m,
            PlannedPhMin: null,
            PlannedPhMax: null,
            ExpectedMeasurement: null,
            PlannedDescription: "Boil vigorously",
            ElapsedSeconds: null,
            RemainingSeconds: -120,
            IsOverdue: true
        );

        return new BrewSessionProgress(
            BrewSessionId: brewSessionIdOverride ?? sessionId,
            BrewPlanId: planId,
            PlanRevisionId: revisionId,
            SessionName: "Weekend Pilsner",
            FrozenPlanNameSnapshot: "Czech Pilsner",
            Status: "InProgress",
            SessionConcurrencyVersion: 4,
            StartedAt: baseUtc,
            AsOf: baseUtc.AddMinutes(45),
            TotalStepCount: 5,
            CompletedStepCount: 2,
            ActiveStepCount: 1,
            PendingStepCount: 2,
            SkippedStepCount: 0,
            CancelledStepCount: 0,
            CurrentSteps: [currentStep],
            NextSteps: [nextStep],
            Steps: [currentStep, nextStep]
        );
    }
}
