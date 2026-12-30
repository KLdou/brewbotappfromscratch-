using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Communication.BrewDay;
using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Notifications;
using BrewBotApp.Application.Tests.Communication.Tools.Inventory;
using BrewBotApp.Application.Tests.Communication.Turns;
using Xunit;

namespace BrewBotApp.Application.Tests.Communication.BrewDay;

public sealed class BrewDaySlashRouterTests
{
    private static readonly Guid ownerUserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid foreignUserId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid sessionId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid planId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid revisionId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid correlationId = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private static readonly Guid stepId = Guid.Parse("88888888-8888-8888-8888-888888888881");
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
    public async Task RouteAsync_StatusCommand_DelegatesOnceToBrewDayReadHandlerAndDoesNotTouchInventoryOrModel(
        string commandText
    )
    {
        var harness = CreateRealHarness(ownerUserId, canMutateDomain: false);
        harness.ProgressQueries.Handler = (_, _) =>
            Task.FromResult(QueryResult<BrewSessionProgress>.Success(CreateSampleProgress()));

        using var cts = new CancellationTokenSource();
        var result = await harness.Router.RouteAsync(
            CreateEnvelope(text: commandText),
            CreateTarget(),
            inventoryGroupEnabled: false,
            cts.Token
        );

        Assert.Equal(BrewDaySlashRouteOutcome.BrewDayRead, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.NotNull(result.BrewDayReadResult);
        Assert.Null(result.InventoryTurnResult);
        Assert.Equal(BrewDayReadOutcome.Status, result.BrewDayReadResult!.Outcome);
        Assert.Equal(sessionId, result.BrewDayReadResult.Status!.BrewSessionId);

        var progressCall = Assert.Single(harness.ProgressQueries.Calls);
        Assert.Equal(sessionId, progressCall.Query.BrewSessionId);
        Assert.Equal(cts.Token, progressCall.Token);
        AssertZeroNonProgressCalls(harness);
    }

    [Theory]
    [InlineData("/timers")]
    [InlineData("  /timers  ")]
    [InlineData("\t/TIMERS\r\n")]
    [InlineData("/TiMeRs")]
    public async Task RouteAsync_TimersCommand_DelegatesOnceToBrewDayReadHandlerAndDoesNotTouchInventoryOrModel(
        string commandText
    )
    {
        var harness = CreateRealHarness(ownerUserId, canMutateDomain: false);
        harness.ReminderQueries.Handler = (_, _) =>
            Task.FromResult(QueryResult<SessionRemindersPage>.Success(CreateSampleReminders(10)));

        using var cts = new CancellationTokenSource();
        var result = await harness.Router.RouteAsync(
            CreateEnvelope(text: commandText),
            CreateTarget(remindersOffset: 10),
            inventoryGroupEnabled: false,
            cts.Token
        );

        Assert.Equal(BrewDaySlashRouteOutcome.BrewDayRead, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.NotNull(result.BrewDayReadResult);
        Assert.Null(result.InventoryTurnResult);
        Assert.Equal(BrewDayReadOutcome.Timers, result.BrewDayReadResult!.Outcome);
        Assert.Equal(10, result.BrewDayReadResult.Timers!.Offset);

        var reminderCall = Assert.Single(harness.ReminderQueries.Calls);
        Assert.Equal(sessionId, reminderCall.Query.BrewSessionId);
        Assert.Equal(10, reminderCall.Query.Offset);
        Assert.Equal(cts.Token, reminderCall.Token);
        AssertZeroNonReminderCalls(harness);
    }

    [Theory]
    [InlineData("/stock")]
    [InlineData("  /stock  ")]
    [InlineData("\t/stock\r\n")]
    public async Task RouteAsync_StockCommand_DelegatesOnceToInventoryHandlerWithReadOnlyZeroBudgetControls(
        string commandText
    )
    {
        var harness = CreateRealHarness(ownerUserId, canMutateDomain: false);
        var detailedPage = CreateSampleInventoryPage();
        harness.InventoryQueries.DetailedHandler = (_, _) =>
            Task.FromResult(QueryResult<InventoryDetailedPage>.Success(detailedPage));

        using var cts = new CancellationTokenSource();
        var result = await harness.Router.RouteAsync(
            CreateEnvelope(text: commandText),
            target: null,
            inventoryGroupEnabled: true,
            cts.Token
        );

        Assert.Equal(BrewDaySlashRouteOutcome.InventoryTurn, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Null(result.BrewDayReadResult);
        Assert.NotNull(result.InventoryTurnResult);
        Assert.Equal(InventoryTurnOutcome.StockDetailed, result.InventoryTurnResult!.Outcome);
        Assert.Same(detailedPage, result.InventoryTurnResult.DetailedPage);
        Assert.Equal(0, result.InventoryTurnResult.ModelStepsExecuted);
        Assert.Equal(1, result.InventoryTurnResult.ToolCallsDispatched);

        var detailedCall = Assert.Single(harness.InventoryQueries.DetailedCalls);
        Assert.Equal(cts.Token, detailedCall.Token);
        AssertZeroNonInventoryDetailedCalls(harness);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RouteAsync_StockCommand_PassesExactEnvelopeTokenAndLockedDownControls(
        bool inventoryGroupEnabled
    )
    {
        var brewDayStub = new RecordingBrewDayReadHandlerStub();
        var inventoryStub = new RecordingInventoryTextTurnHandlerStub();
        var expected = CreateStubInventoryResult(InventoryTurnOutcome.StockDetailed, correlationId);
        inventoryStub.Handler = (_, _, _) => Task.FromResult(expected);

        var router = new BrewDaySlashRouter(brewDayStub, inventoryStub);
        var envelope = CreateEnvelope(text: " /stock ");
        var ignoredTarget = CreateTarget(ownerId: foreignUserId);

        using var cts = new CancellationTokenSource();
        var result = await router.RouteAsync(
            envelope,
            ignoredTarget,
            inventoryGroupEnabled,
            cts.Token
        );

        Assert.Equal(BrewDaySlashRouteOutcome.InventoryTurn, result.Outcome);
        Assert.Same(expected, result.InventoryTurnResult);
        Assert.Null(result.BrewDayReadResult);
        Assert.Empty(brewDayStub.Calls);

        var call = Assert.Single(inventoryStub.Calls);
        Assert.Same(envelope, call.Envelope);
        Assert.Equal(cts.Token, call.Token);
        Assert.Equal(inventoryGroupEnabled, call.Controls.InventoryGroupEnabled);
        Assert.False(call.Controls.WritesEnabled);
        Assert.False(call.Controls.CanonicalGroupEnabled);
        Assert.Null(call.Controls.MutationIdempotencyKey);
        Assert.Equal(0, call.Controls.MaxModelSteps);
        Assert.Equal(0, call.Controls.MaxToolCalls);
        Assert.Equal(0, call.Controls.TotalTokenBudget);
    }

    [Fact]
    public async Task RouteAsync_StockCommand_DisabledInventoryGroup_ReturnsPermissionDeniedWithoutQueriesOrModel()
    {
        var harness = CreateRealHarness(ownerUserId, canMutateDomain: true);

        var result = await harness.Router.RouteAsync(
            CreateEnvelope(text: "/stock", trustedContext: CreateTrustedContext(ownerUserId)),
            target: null,
            inventoryGroupEnabled: false
        );

        Assert.Equal(BrewDaySlashRouteOutcome.InventoryTurn, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Null(result.BrewDayReadResult);
        Assert.Equal(InventoryTurnOutcome.PermissionDenied, result.InventoryTurnResult!.Outcome);
        AssertZeroAllCalls(harness);
    }

    [Theory]
    [InlineData("/status")]
    [InlineData("/timers")]
    [InlineData("/stock")]
    public async Task RouteAsync_UnauthenticatedActor_PreservesAuthenticationRequiredWithZeroQueries(
        string commandText
    )
    {
        var harness = CreateRealHarness(Guid.Empty, canMutateDomain: false);

        var result = await harness.Router.RouteAsync(
            CreateEnvelope(text: commandText, trustedContext: CreateTrustedContext(ownerUserId)),
            CreateTarget(),
            inventoryGroupEnabled: true
        );

        if (commandText == "/stock")
        {
            Assert.Equal(BrewDaySlashRouteOutcome.InventoryTurn, result.Outcome);
            Assert.Null(result.BrewDayReadResult);
            Assert.Equal(
                InventoryTurnOutcome.AuthenticationRequired,
                result.InventoryTurnResult!.Outcome
            );
        }
        else
        {
            Assert.Equal(BrewDaySlashRouteOutcome.BrewDayRead, result.Outcome);
            Assert.Null(result.InventoryTurnResult);
            Assert.Equal(
                BrewDayReadOutcome.AuthenticationRequired,
                result.BrewDayReadResult!.Outcome
            );
        }

        AssertZeroAllCalls(harness);
    }

    [Theory]
    [InlineData("/status", false, true, true)]
    [InlineData("/status", true, false, true)]
    [InlineData("/status", true, true, false)]
    [InlineData("/timers", false, true, true)]
    [InlineData("/timers", true, false, true)]
    [InlineData("/timers", true, true, false)]
    [InlineData("/stock", false, true, true)]
    [InlineData("/stock", true, false, true)]
    [InlineData("/stock", true, true, false)]
    public async Task RouteAsync_UnauthorizedOrMismatchedIdentity_PreservesPermissionDeniedWithZeroQueries(
        string commandText,
        bool isAllowed,
        bool isActive,
        bool matchesActor
    )
    {
        var harness = CreateRealHarness(ownerUserId, canMutateDomain: false);
        var resolvedUserId = matchesActor ? ownerUserId : foreignUserId;

        var result = await harness.Router.RouteAsync(
            CreateEnvelope(
                text: commandText,
                resolvedUserId: resolvedUserId,
                isIdentityAllowed: isAllowed,
                isIdentityActive: isActive,
                trustedContext: CreateTrustedContext(ownerUserId)
            ),
            CreateTarget(),
            inventoryGroupEnabled: true
        );

        if (commandText == "/stock")
        {
            Assert.Equal(BrewDaySlashRouteOutcome.InventoryTurn, result.Outcome);
            Assert.Null(result.BrewDayReadResult);
            Assert.Equal(
                InventoryTurnOutcome.PermissionDenied,
                result.InventoryTurnResult!.Outcome
            );
        }
        else
        {
            Assert.Equal(BrewDaySlashRouteOutcome.BrewDayRead, result.Outcome);
            Assert.Null(result.InventoryTurnResult);
            Assert.Equal(BrewDayReadOutcome.PermissionDenied, result.BrewDayReadResult!.Outcome);
        }

        AssertZeroAllCalls(harness);
    }

    [Theory]
    [InlineData("/status")]
    [InlineData("/timers")]
    public async Task RouteAsync_MismatchedTargetOwner_PreservesPermissionDeniedWithZeroQueries(
        string commandText
    )
    {
        var harness = CreateRealHarness(ownerUserId, canMutateDomain: false);

        var result = await harness.Router.RouteAsync(
            CreateEnvelope(text: commandText, trustedContext: CreateTrustedContext(ownerUserId)),
            CreateTarget(ownerId: foreignUserId),
            inventoryGroupEnabled: true
        );

        Assert.Equal(BrewDaySlashRouteOutcome.BrewDayRead, result.Outcome);
        Assert.Null(result.InventoryTurnResult);
        Assert.Equal(BrewDayReadOutcome.PermissionDenied, result.BrewDayReadResult!.Outcome);
        AssertZeroAllCalls(harness);
    }

    [Theory]
    [InlineData("/status")]
    [InlineData("/timers")]
    public async Task RouteAsync_WrongThreadScope_PreservesPermissionDeniedWithZeroQueries(
        string commandText
    )
    {
        var harness = CreateRealHarness(ownerUserId, canMutateDomain: false);
        var otherThread = defaultScope with { ChannelOrThreadKey = "thread-999" };

        var result = await harness.Router.RouteAsync(
            CreateEnvelope(text: commandText, scope: defaultScope),
            CreateTarget(scope: otherThread),
            inventoryGroupEnabled: true
        );

        Assert.Equal(BrewDaySlashRouteOutcome.BrewDayRead, result.Outcome);
        Assert.Null(result.InventoryTurnResult);
        Assert.Equal(BrewDayReadOutcome.PermissionDenied, result.BrewDayReadResult!.Outcome);
        AssertZeroAllCalls(harness);
    }

    [Theory]
    [InlineData("/status")]
    [InlineData("/timers")]
    public async Task RouteAsync_MissingTarget_PreservesSessionSelectionRequiredWithZeroQueries(
        string commandText
    )
    {
        var harness = CreateRealHarness(ownerUserId, canMutateDomain: false);

        var result = await harness.Router.RouteAsync(
            CreateEnvelope(text: commandText),
            target: null,
            inventoryGroupEnabled: true
        );

        Assert.Equal(BrewDaySlashRouteOutcome.BrewDayRead, result.Outcome);
        Assert.Null(result.InventoryTurnResult);
        Assert.Equal(
            BrewDayReadOutcome.SessionSelectionRequired,
            result.BrewDayReadResult!.Outcome
        );
        AssertZeroAllCalls(harness);
    }

    [Theory]
    [InlineData(InventoryTurnUpdateKind.Voice, "/status")]
    [InlineData(InventoryTurnUpdateKind.Photo, "/timers")]
    [InlineData(InventoryTurnUpdateKind.CallbackQuery, "/stock")]
    [InlineData(InventoryTurnUpdateKind.Document, "/stock")]
    public async Task RouteAsync_NonTextUpdateWithRecognizedCommand_PreservesHandlerUnsupportedUpdateKind(
        InventoryTurnUpdateKind updateKind,
        string commandText
    )
    {
        var harness = CreateRealHarness(ownerUserId, canMutateDomain: false);

        var result = await harness.Router.RouteAsync(
            CreateEnvelope(text: commandText, updateKind: updateKind),
            CreateTarget(),
            inventoryGroupEnabled: true
        );

        if (commandText == "/stock")
        {
            Assert.Equal(BrewDaySlashRouteOutcome.InventoryTurn, result.Outcome);
            Assert.Null(result.BrewDayReadResult);
            Assert.Equal(
                InventoryTurnOutcome.UnsupportedUpdateKind,
                result.InventoryTurnResult!.Outcome
            );
        }
        else
        {
            Assert.Equal(BrewDaySlashRouteOutcome.BrewDayRead, result.Outcome);
            Assert.Null(result.InventoryTurnResult);
            Assert.Equal(
                BrewDayReadOutcome.UnsupportedUpdateKind,
                result.BrewDayReadResult!.Outcome
            );
        }

        AssertZeroAllCalls(harness);
    }

    [Theory]
    [InlineData(InventoryTurnUpdateKind.Voice, null)]
    [InlineData(InventoryTurnUpdateKind.Photo, "caption text")]
    [InlineData(InventoryTurnUpdateKind.Document, "   ")]
    public async Task RouteAsync_NonTextUpdateWithoutSlashCommand_ReturnsNotACommandWithZeroCalls(
        InventoryTurnUpdateKind updateKind,
        string? text
    )
    {
        var harness = CreateRealHarness(ownerUserId, canMutateDomain: false);

        var result = await harness.Router.RouteAsync(
            CreateEnvelope(text: text, updateKind: updateKind),
            CreateTarget(),
            inventoryGroupEnabled: true
        );

        Assert.Equal(BrewDaySlashRouteOutcome.NotACommand, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Null(result.BrewDayReadResult);
        Assert.Null(result.InventoryTurnResult);
        AssertZeroAllCalls(harness);
    }

    [Theory]
    [InlineData("/STOCK")]
    [InlineData("/Stock")]
    [InlineData("/stock extra")]
    [InlineData("/stock@brewbot")]
    [InlineData("/status extra")]
    [InlineData("/status@brewbot")]
    [InlineData("/timers 2")]
    [InlineData("/timers@brewbot")]
    [InlineData("/help")]
    [InlineData("/start")]
    [InlineData("/")]
    [InlineData("  /unknown  ")]
    public async Task RouteAsync_BadOrUnknownSlashVariants_ReturnsUnsupportedSlashCommandTerminally(
        string commandText
    )
    {
        var harness = CreateRealHarness(ownerUserId, canMutateDomain: true);

        var result = await harness.Router.RouteAsync(
            CreateEnvelope(text: commandText, trustedContext: CreateTrustedContext(ownerUserId)),
            CreateTarget(),
            inventoryGroupEnabled: true
        );

        Assert.Equal(BrewDaySlashRouteOutcome.UnsupportedSlashCommand, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Null(result.BrewDayReadResult);
        Assert.Null(result.InventoryTurnResult);
        Assert.DoesNotContain(commandText.Trim(), result.ToString(), StringComparison.Ordinal);
        AssertZeroAllCalls(harness);
    }

    [Theory]
    [InlineData("hello there")]
    [InlineData("status")]
    [InlineData("timers")]
    [InlineData("stock")]
    [InlineData("please run /stock")]
    [InlineData("add 5kg pilsner malt")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task RouteAsync_OrdinaryOrBlankText_ReturnsNotACommandAndNeverReachesModelOrHandlers(
        string? text
    )
    {
        var harness = CreateRealHarness(ownerUserId, canMutateDomain: true);

        var result = await harness.Router.RouteAsync(
            CreateEnvelope(text: text, trustedContext: CreateTrustedContext(ownerUserId)),
            CreateTarget(),
            inventoryGroupEnabled: true
        );

        Assert.Equal(BrewDaySlashRouteOutcome.NotACommand, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Null(result.BrewDayReadResult);
        Assert.Null(result.InventoryTurnResult);
        if (!string.IsNullOrWhiteSpace(text))
        {
            Assert.DoesNotContain(text.Trim(), result.ToString(), StringComparison.Ordinal);
        }

        AssertZeroAllCalls(harness);
    }

    [Fact]
    public async Task RouteAsync_BrewDayQueryFailure_PreservesTypedFailureAndNeverFallsBackToInventory()
    {
        var harness = CreateRealHarness(ownerUserId, canMutateDomain: false);
        harness.ProgressQueries.Handler = (_, _) =>
            Task.FromResult(
                QueryResult<BrewSessionProgress>.Failure(new QueryError(QueryFailureKind.NotFound))
            );

        var result = await harness.Router.RouteAsync(
            CreateEnvelope(text: "/status"),
            CreateTarget(),
            inventoryGroupEnabled: true
        );

        Assert.Equal(BrewDaySlashRouteOutcome.BrewDayRead, result.Outcome);
        Assert.Null(result.InventoryTurnResult);
        Assert.Equal(BrewDayReadOutcome.QueryFailed, result.BrewDayReadResult!.Outcome);
        Assert.Equal(QueryFailureKind.NotFound, result.BrewDayReadResult.QueryFailureKind);

        Assert.Single(harness.ProgressQueries.Calls);
        AssertZeroNonProgressCalls(harness);
    }

    [Fact]
    public async Task RouteAsync_InventoryQueryFailure_PreservesTypedFailureAndNeverFallsBackToBrewDay()
    {
        var harness = CreateRealHarness(ownerUserId, canMutateDomain: false);
        harness.InventoryQueries.DetailedHandler = (_, _) =>
            Task.FromResult(
                QueryResult<InventoryDetailedPage>.Failure(
                    new QueryError(QueryFailureKind.InvalidData)
                )
            );

        var result = await harness.Router.RouteAsync(
            CreateEnvelope(text: "/stock"),
            CreateTarget(),
            inventoryGroupEnabled: true
        );

        Assert.Equal(BrewDaySlashRouteOutcome.InventoryTurn, result.Outcome);
        Assert.Null(result.BrewDayReadResult);
        Assert.Equal(InventoryTurnOutcome.ApplicationFailed, result.InventoryTurnResult!.Outcome);
        Assert.Equal(QueryFailureKind.InvalidData, result.InventoryTurnResult.QueryError!.Kind);

        Assert.Single(harness.InventoryQueries.DetailedCalls);
        AssertZeroNonInventoryDetailedCalls(harness);
    }

    [Theory]
    [InlineData("/status")]
    [InlineData("/timers")]
    [InlineData("/stock")]
    [InlineData("/unknown")]
    [InlineData("ordinary text")]
    public async Task RouteAsync_PreCancelledToken_ThrowsBeforeDispatchingAnyHandler(string text)
    {
        var brewDayStub = new RecordingBrewDayReadHandlerStub();
        var inventoryStub = new RecordingInventoryTextTurnHandlerStub();
        var router = new BrewDaySlashRouter(brewDayStub, inventoryStub);

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            router.RouteAsync(
                CreateEnvelope(text: text),
                CreateTarget(),
                inventoryGroupEnabled: true,
                cts.Token
            )
        );

        Assert.Empty(brewDayStub.Calls);
        Assert.Empty(inventoryStub.Calls);
    }

    [Theory]
    [InlineData("/status")]
    [InlineData("/timers")]
    [InlineData("/stock")]
    public async Task RouteAsync_CancelledDuringHandlerExecution_ThrowsAfterAwait(string text)
    {
        var brewDayStub = new RecordingBrewDayReadHandlerStub();
        var inventoryStub = new RecordingInventoryTextTurnHandlerStub();
        using var cts = new CancellationTokenSource();

        brewDayStub.Handler = (_, _, _) =>
        {
            cts.Cancel();
            return Task.FromResult(new BrewDayReadResult(BrewDayReadOutcome.Status, correlationId));
        };
        inventoryStub.Handler = (_, _, _) =>
        {
            cts.Cancel();
            return Task.FromResult(
                CreateStubInventoryResult(InventoryTurnOutcome.StockDetailed, correlationId)
            );
        };

        var router = new BrewDaySlashRouter(brewDayStub, inventoryStub);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            router.RouteAsync(
                CreateEnvelope(text: text),
                CreateTarget(),
                inventoryGroupEnabled: true,
                cts.Token
            )
        );

        if (text == "/stock")
        {
            Assert.Single(inventoryStub.Calls);
            Assert.Empty(brewDayStub.Calls);
        }
        else
        {
            Assert.Single(brewDayStub.Calls);
            Assert.Empty(inventoryStub.Calls);
        }
    }

    [Fact]
    public async Task RouteAsync_NullEnvelope_ThrowsArgumentNullException()
    {
        var harness = CreateRealHarness(ownerUserId, canMutateDomain: false);

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            harness.Router.RouteAsync(envelope: null!, CreateTarget(), inventoryGroupEnabled: true)
        );

        AssertZeroAllCalls(harness);
    }

    [Fact]
    public void ResultType_DoesNotExposeFreeFormTextOrAllowTwoPayloads()
    {
        var forbiddenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Text",
            "RawText",
            "CommandText",
            "InputText",
            "ReplyText",
            "Message",
        };

        foreach (var prop in typeof(BrewDaySlashRouteResult).GetProperties())
        {
            Assert.DoesNotContain(prop.Name, forbiddenNames);
        }

        Assert.Empty(typeof(BrewDaySlashRouteResult).GetConstructors());
    }

    private static RealRouterHarness CreateRealHarness(Guid actorUserId, bool canMutateDomain)
    {
        var actorContext = new StubBrewDayActorContext(actorUserId, canMutateDomain);
        var progressQueries = new RecordingBrewSessionProgressQueries();
        var reminderQueries = new RecordingSessionReminderReadQueries();
        var brewDayHandler = new BrewDayReadHandler(actorContext, progressQueries, reminderQueries);

        var inventoryQueries = new RecordingInventoryQueries();
        var packageQueries = new RecordingInventoryPackageQueries();
        var receiptCommands = new RecordingInventoryReceiptCommands();
        var toolAdapter = new InventoryToolAdapter(
            inventoryQueries,
            packageQueries,
            receiptCommands,
            actorContext
        );
        var canonicalQueries = new RecordingCanonicalIngredientQueries();
        var model = new ScriptedInventoryTurnModel();
        var inventoryHandler = new InventoryTextTurnHandler(
            actorContext,
            new InventoryToolBinder(),
            toolAdapter,
            canonicalQueries,
            model
        );

        var router = new BrewDaySlashRouter(brewDayHandler, inventoryHandler);
        return new RealRouterHarness(
            router,
            progressQueries,
            reminderQueries,
            inventoryQueries,
            packageQueries,
            receiptCommands,
            canonicalQueries,
            model
        );
    }

    private static InventoryVerifiedTurnEnvelope CreateEnvelope(
        string? text,
        Guid? resolvedUserId = null,
        bool isIdentityAllowed = true,
        bool isIdentityActive = true,
        InventoryTurnUpdateKind updateKind = InventoryTurnUpdateKind.TextMessage,
        InventoryTurnConversationScope? scope = null,
        InventoryTrustedTurnContext? trustedContext = null
    ) =>
        new(
            CorrelationId: correlationId,
            ResolvedUserId: resolvedUserId ?? ownerUserId,
            IsIdentityAllowed: isIdentityAllowed,
            IsIdentityActive: isIdentityActive,
            UpdateKind: updateKind,
            Text: text,
            ConversationScope: scope ?? defaultScope,
            TrustedContext: trustedContext
        );

    private static BrewDayReadTarget CreateTarget(
        Guid? ownerId = null,
        InventoryTurnConversationScope? scope = null,
        int remindersOffset = 0
    ) =>
        new(
            OwnerUserId: ownerId ?? ownerUserId,
            ConversationScope: scope ?? defaultScope,
            BrewSessionId: sessionId,
            RemindersOffset: remindersOffset
        );

    private static InventoryTrustedTurnContext CreateTrustedContext(Guid ownerId) =>
        new(
            OwnerUserId: ownerId,
            ConversationScope: defaultScope,
            Selection: new KnownIngredientTurnSelection(
                new InventoryKnownIngredient(
                    CanonicalIngredientId: Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
                    IngredientKind: "Fermentable",
                    Name: "Pilsner Malt"
                )
            )
        );

    private static BrewSessionProgress CreateSampleProgress()
    {
        var currentStep = new BrewSessionStepProgressItem(
            StepId: stepId,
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
            Notes: null,
            PlannedDurationSeconds: 3600,
            PlannedRelativeOffsetSeconds: 0,
            PlannedTemperatureMinC: 65m,
            PlannedTemperatureMaxC: 67m,
            PlannedPhMin: 5.2m,
            PlannedPhMax: 5.4m,
            ExpectedMeasurement: null,
            PlannedDescription: null,
            ElapsedSeconds: 1800,
            RemainingSeconds: 1800,
            IsOverdue: false
        );

        return new BrewSessionProgress(
            BrewSessionId: sessionId,
            BrewPlanId: planId,
            PlanRevisionId: revisionId,
            SessionName: "Weekend Pilsner",
            FrozenPlanNameSnapshot: "Czech Pilsner",
            Status: "InProgress",
            SessionConcurrencyVersion: 1,
            StartedAt: baseUtc,
            AsOf: baseUtc.AddMinutes(30),
            TotalStepCount: 3,
            CompletedStepCount: 1,
            ActiveStepCount: 1,
            PendingStepCount: 1,
            SkippedStepCount: 0,
            CancelledStepCount: 0,
            CurrentSteps: [currentStep],
            NextSteps: [],
            Steps: [currentStep]
        );
    }

    private static SessionRemindersPage CreateSampleReminders(int offset) =>
        new(
            BrewSessionId: sessionId,
            BrewPlanId: planId,
            PlanRevisionId: revisionId,
            AsOfUtc: baseUtc,
            TotalCount: offset + 1,
            Offset: offset,
            Limit: BrewDayReadHandler.DefaultRemindersLimit,
            Items:
            [
                new SessionReminderItem(
                    Kind: "StepStart",
                    StepId: stepId,
                    PlannedAtUtc: baseUtc.AddMinutes(15),
                    BasisActualStartAtUtc: null,
                    DelaySeconds: null,
                    NextDueAtUtc: baseUtc.AddMinutes(15),
                    IsDue: false,
                    EffectiveRepeatSeconds: null,
                    ScheduleGeneration: 1,
                    Status: "Scheduled",
                    LastSuccessfulSentAtUtc: null,
                    NotificationId: notificationId,
                    ConcurrencyVersion: null
                ),
            ]
        );

    private static InventoryDetailedPage CreateSampleInventoryPage() =>
        new(Items: [], Query: new InventoryDetailedQuery(), TotalRows: 0, HasMore: false);

    private static InventoryTextTurnResult CreateStubInventoryResult(
        InventoryTurnOutcome outcome,
        Guid id
    ) =>
        new(
            Outcome: outcome,
            CorrelationId: id,
            ReplyText: null,
            DetailedPage: null,
            PackageHistoryPage: null,
            CommittedReceipt: null,
            QueryError: null,
            CommandError: null,
            BindingErrorCode: null,
            TokenUsage: InventoryTurnTokenTotals.Zero,
            ModelStepsExecuted: 0,
            ToolCallsDispatched: 0,
            ProposalTrace: [],
            DispatchTrace: []
        );

    private static void AssertZeroAllCalls(RealRouterHarness harness)
    {
        Assert.Empty(harness.ProgressQueries.Calls);
        Assert.Empty(harness.ReminderQueries.Calls);
        Assert.Empty(harness.InventoryQueries.DetailedCalls);
        Assert.Equal(0, harness.InventoryQueries.CommonCallCount);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Equal(0, harness.PackageQueries.ListPackagesCallCount);
        Assert.Equal(0, harness.PackageQueries.GetPackageCallCount);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
        Assert.Empty(harness.CanonicalQueries.SearchCalls);
        Assert.Empty(harness.Model.RecordedCalls);
    }

    private static void AssertZeroNonProgressCalls(RealRouterHarness harness)
    {
        Assert.Empty(harness.ReminderQueries.Calls);
        Assert.Empty(harness.InventoryQueries.DetailedCalls);
        Assert.Equal(0, harness.InventoryQueries.CommonCallCount);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Equal(0, harness.PackageQueries.ListPackagesCallCount);
        Assert.Equal(0, harness.PackageQueries.GetPackageCallCount);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
        Assert.Empty(harness.CanonicalQueries.SearchCalls);
        Assert.Empty(harness.Model.RecordedCalls);
    }

    private static void AssertZeroNonReminderCalls(RealRouterHarness harness)
    {
        Assert.Empty(harness.ProgressQueries.Calls);
        Assert.Empty(harness.InventoryQueries.DetailedCalls);
        Assert.Equal(0, harness.InventoryQueries.CommonCallCount);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Equal(0, harness.PackageQueries.ListPackagesCallCount);
        Assert.Equal(0, harness.PackageQueries.GetPackageCallCount);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
        Assert.Empty(harness.CanonicalQueries.SearchCalls);
        Assert.Empty(harness.Model.RecordedCalls);
    }

    private static void AssertZeroNonInventoryDetailedCalls(RealRouterHarness harness)
    {
        Assert.Empty(harness.ProgressQueries.Calls);
        Assert.Empty(harness.ReminderQueries.Calls);
        Assert.Equal(0, harness.InventoryQueries.CommonCallCount);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Equal(0, harness.PackageQueries.ListPackagesCallCount);
        Assert.Equal(0, harness.PackageQueries.GetPackageCallCount);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
        Assert.Empty(harness.CanonicalQueries.SearchCalls);
        Assert.Empty(harness.Model.RecordedCalls);
    }

    private sealed record RealRouterHarness(
        BrewDaySlashRouter Router,
        RecordingBrewSessionProgressQueries ProgressQueries,
        RecordingSessionReminderReadQueries ReminderQueries,
        RecordingInventoryQueries InventoryQueries,
        RecordingInventoryPackageQueries PackageQueries,
        RecordingInventoryReceiptCommands ReceiptCommands,
        RecordingCanonicalIngredientQueries CanonicalQueries,
        ScriptedInventoryTurnModel Model
    );

    private sealed class RecordingBrewDayReadHandlerStub : IBrewDayReadHandler
    {
        private readonly List<(
            InventoryVerifiedTurnEnvelope Envelope,
            BrewDayReadTarget? Target,
            CancellationToken Token
        )> calls = [];

        public IReadOnlyList<(
            InventoryVerifiedTurnEnvelope Envelope,
            BrewDayReadTarget? Target,
            CancellationToken Token
        )> Calls => this.calls;

        public Func<
            InventoryVerifiedTurnEnvelope,
            BrewDayReadTarget?,
            CancellationToken,
            Task<BrewDayReadResult>
        >? Handler { get; set; }

        public Task<BrewDayReadResult> HandleAsync(
            InventoryVerifiedTurnEnvelope envelope,
            BrewDayReadTarget? target,
            CancellationToken cancellationToken = default
        )
        {
            this.calls.Add((envelope, target, cancellationToken));
            if (this.Handler is not null)
            {
                return this.Handler(envelope, target, cancellationToken);
            }

            throw new InvalidOperationException("Unexpected IBrewDayReadHandler.HandleAsync call.");
        }
    }

    private sealed class RecordingInventoryTextTurnHandlerStub : IInventoryTextTurnHandler
    {
        private readonly List<(
            InventoryVerifiedTurnEnvelope Envelope,
            InventoryTurnControls Controls,
            CancellationToken Token
        )> calls = [];

        public IReadOnlyList<(
            InventoryVerifiedTurnEnvelope Envelope,
            InventoryTurnControls Controls,
            CancellationToken Token
        )> Calls => this.calls;

        public Func<
            InventoryVerifiedTurnEnvelope,
            InventoryTurnControls,
            CancellationToken,
            Task<InventoryTextTurnResult>
        >? Handler { get; set; }

        public Task<InventoryTextTurnResult> HandleAsync(
            InventoryVerifiedTurnEnvelope envelope,
            InventoryTurnControls controls,
            CancellationToken cancellationToken = default
        )
        {
            this.calls.Add((envelope, controls, cancellationToken));
            if (this.Handler is not null)
            {
                return this.Handler(envelope, controls, cancellationToken);
            }

            throw new InvalidOperationException(
                "Unexpected IInventoryTextTurnHandler.HandleAsync call."
            );
        }
    }
}
