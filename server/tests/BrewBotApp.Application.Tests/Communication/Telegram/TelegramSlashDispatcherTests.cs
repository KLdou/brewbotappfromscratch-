using System.Globalization;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Communication.BrewDay;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Communication.Turns;
using Xunit;

namespace BrewBotApp.Application.Tests.Communication.Telegram;

public sealed class TelegramSlashDispatcherTests
{
    private const string defaultBotKey = "brew-bot";
    private const long senderUserId = 420001L;
    private const long otherChatId = 420002L;
    private const long groupChatId = -100420001L;

    private static readonly Guid ownerUserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid foreignUserId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid identityId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid otherIdentityId = Guid.Parse(
        "44444444-4444-4444-4444-444444444444"
    );
    private static readonly Guid sessionId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid correlationId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid wrongCorrelationId = Guid.Parse(
        "77777777-7777-7777-7777-777777777777"
    );

    private static readonly TelegramIdentityLink validLink = new(ownerUserId, identityId);

    [Theory]
    [InlineData("/status", BrewDayReadOutcome.Status)]
    [InlineData("  /STATUS  ", BrewDayReadOutcome.Status)]
    [InlineData("/timers", BrewDayReadOutcome.Timers)]
    [InlineData("\t/TiMeRs\r\n", BrewDayReadOutcome.Timers)]
    public async Task DispatchAsync_BrewDayCommands_ResolvesRoutesThroughRealRouterAndRechecksInOrder(
        string commandText,
        BrewDayReadOutcome expectedReadOutcome
    )
    {
        var events = new List<string>();
        var resolver = new RecordingIdentityResolver(events, validLink, validLink);
        var actorContext = new MutableActorContext(ownerUserId, canMutateDomain: false);
        var brewDayHandler = new RecordingBrewDayReadHandler(events)
        {
            NextResult = new BrewDayReadResult(expectedReadOutcome, correlationId),
        };
        var inventoryHandler = new RecordingInventoryTextTurnHandler(events);
        var router = new BrewDaySlashRouter(brewDayHandler, inventoryHandler);
        var dispatcher = new TelegramSlashDispatcher(resolver, actorContext, router);

        var target = CreateTarget();
        using var cts = new CancellationTokenSource();
        var message = CreateMessage(text: commandText);

        var result = await dispatcher.DispatchAsync(
            message,
            target,
            inventoryGroupEnabled: true,
            cts.Token
        );

        Assert.NotNull(result);
        Assert.Equal(BrewDaySlashRouteOutcome.BrewDayRead, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Same(brewDayHandler.NextResult, result.BrewDayReadResult);
        Assert.Null(result.InventoryTurnResult);

        Assert.Equal(["resolve", "brew-day", "resolve"], events);
        Assert.Equal(2, resolver.Calls.Count);
        Assert.All(
            resolver.Calls,
            call =>
            {
                Assert.Equal(senderUserId, call.TelegramUserId);
                Assert.Equal(cts.Token, call.Token);
            }
        );

        Assert.Empty(inventoryHandler.Calls);
        var call = Assert.Single(brewDayHandler.Calls);
        Assert.Same(target, call.Target);
        Assert.Equal(cts.Token, call.Token);
        AssertEnvelope(call.Envelope, commandText);
    }

    [Theory]
    [InlineData("/stock", true)]
    [InlineData("  /stock  ", false)]
    public async Task DispatchAsync_StockCommand_RoutesThroughRealRouterWithZeroBudgetsAndWritesDisabled(
        string commandText,
        bool inventoryGroupEnabled
    )
    {
        var events = new List<string>();
        var resolver = new RecordingIdentityResolver(events, validLink, validLink);
        var actorContext = new MutableActorContext(ownerUserId, canMutateDomain: true);
        var brewDayHandler = new RecordingBrewDayReadHandler(events);
        var expectedInventory = CreateInventoryResult(correlationId);
        var inventoryHandler = new RecordingInventoryTextTurnHandler(events)
        {
            NextResult = expectedInventory,
        };
        var router = new BrewDaySlashRouter(brewDayHandler, inventoryHandler);
        var dispatcher = new TelegramSlashDispatcher(resolver, actorContext, router);

        using var cts = new CancellationTokenSource();
        var message = CreateMessage(text: commandText);

        var result = await dispatcher.DispatchAsync(
            message,
            target: null,
            inventoryGroupEnabled,
            cts.Token
        );

        Assert.NotNull(result);
        Assert.Equal(BrewDaySlashRouteOutcome.InventoryTurn, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Null(result.BrewDayReadResult);
        Assert.Same(expectedInventory, result.InventoryTurnResult);

        Assert.Equal(["resolve", "inventory", "resolve"], events);
        Assert.Equal(2, resolver.Calls.Count);
        Assert.Empty(brewDayHandler.Calls);

        var call = Assert.Single(inventoryHandler.Calls);
        Assert.Equal(cts.Token, call.Token);
        AssertEnvelope(call.Envelope, commandText);
        Assert.Equal(inventoryGroupEnabled, call.Controls.InventoryGroupEnabled);
        Assert.False(call.Controls.WritesEnabled);
        Assert.False(call.Controls.CanonicalGroupEnabled);
        Assert.Null(call.Controls.MutationIdempotencyKey);
        Assert.Equal(0, call.Controls.MaxModelSteps);
        Assert.Equal(0, call.Controls.MaxToolCalls);
        Assert.Equal(0, call.Controls.TotalTokenBudget);
    }

    [Theory]
    [InlineData("/unknown", BrewDaySlashRouteOutcome.UnsupportedSlashCommand)]
    [InlineData("/STOCK", BrewDaySlashRouteOutcome.UnsupportedSlashCommand)]
    [InlineData("/status@brewbot", BrewDaySlashRouteOutcome.UnsupportedSlashCommand)]
    [InlineData("/timers 2", BrewDaySlashRouteOutcome.UnsupportedSlashCommand)]
    [InlineData("hello there", BrewDaySlashRouteOutcome.NotACommand)]
    [InlineData("please run /stock", BrewDaySlashRouteOutcome.NotACommand)]
    public async Task DispatchAsync_UnsupportedSlashOrOrdinaryText_NeverReachesHandlersOrDisclosesText(
        string text,
        BrewDaySlashRouteOutcome expectedOutcome
    )
    {
        var events = new List<string>();
        var resolver = new RecordingIdentityResolver(events, validLink, validLink);
        var actorContext = new MutableActorContext(ownerUserId, canMutateDomain: true);
        var brewDayHandler = new RecordingBrewDayReadHandler(events);
        var inventoryHandler = new RecordingInventoryTextTurnHandler(events);
        var router = new BrewDaySlashRouter(brewDayHandler, inventoryHandler);
        var dispatcher = new TelegramSlashDispatcher(resolver, actorContext, router);

        var result = await dispatcher.DispatchAsync(
            CreateMessage(text: text),
            CreateTarget(),
            inventoryGroupEnabled: true
        );

        Assert.NotNull(result);
        Assert.Equal(expectedOutcome, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Null(result.BrewDayReadResult);
        Assert.Null(result.InventoryTurnResult);
        Assert.DoesNotContain(text.Trim(), result.ToString(), StringComparison.Ordinal);

        Assert.Equal(["resolve", "resolve"], events);
        Assert.Empty(brewDayHandler.Calls);
        Assert.Empty(inventoryHandler.Calls);
    }

    public static TheoryData<string, TelegramSlashMessage?, Guid> InvalidInputOrActorCases() =>
        new()
        {
            { "null message", null, ownerUserId },
            { "empty correlation", CreateMessage(correlation: Guid.Empty), ownerUserId },
            { "empty verified owner", CreateMessage(verifiedOwner: Guid.Empty), ownerUserId },
            { "zero sender", CreateMessage(senderId: 0L, chatId: 0L), ownerUserId },
            {
                "negative sender",
                CreateMessage(senderId: -senderUserId, chatId: -senderUserId),
                ownerUserId
            },
            { "group chat id", CreateMessage(chatId: groupChatId), ownerUserId },
            { "mismatched private chat id", CreateMessage(chatId: otherChatId), ownerUserId },
            { "zero chat id", CreateMessage(chatId: 0L), ownerUserId },
            { "null text", CreateMessage(text: null), ownerUserId },
            { "empty text", CreateMessage(text: ""), ownerUserId },
            { "whitespace text", CreateMessage(text: "  \t\r\n  "), ownerUserId },
            { "unauthenticated actor", CreateMessage(), Guid.Empty },
            { "foreign actor", CreateMessage(), foreignUserId },
        };

    [Theory]
    [MemberData(nameof(InvalidInputOrActorCases))]
    public async Task DispatchAsync_InvalidInputOrActor_ReturnsNullWithoutCallingResolverOrRouter(
        string _,
        TelegramSlashMessage? message,
        Guid actorUserId
    )
    {
        var events = new List<string>();
        var resolver = new RecordingIdentityResolver(events, validLink, validLink);
        var actorContext = new MutableActorContext(actorUserId, canMutateDomain: false);
        var router = new RecordingSlashRouter(events);
        var dispatcher = new TelegramSlashDispatcher(resolver, actorContext, router);

        var result = await dispatcher.DispatchAsync(
            message!,
            CreateTarget(),
            inventoryGroupEnabled: true
        );

        Assert.Null(result);
        Assert.Empty(events);
        Assert.Empty(resolver.Calls);
        Assert.Empty(router.Calls);
    }

    public static TheoryData<string, TelegramIdentityLink?> InitialResolveDeniedCases() =>
        new()
        {
            { "unlinked or revoked", null },
            { "empty identity id", new TelegramIdentityLink(ownerUserId, Guid.Empty) },
            { "empty user id", new TelegramIdentityLink(Guid.Empty, identityId) },
            { "relinked to foreign owner", new TelegramIdentityLink(foreignUserId, identityId) },
        };

    [Theory]
    [MemberData(nameof(InitialResolveDeniedCases))]
    public async Task DispatchAsync_InitialResolveDeniedOrMismatched_ReturnsNullWithoutRouting(
        string _,
        TelegramIdentityLink? initialLink
    )
    {
        var events = new List<string>();
        var resolver = new RecordingIdentityResolver(events, initialLink);
        var actorContext = new MutableActorContext(ownerUserId, canMutateDomain: false);
        var router = new RecordingSlashRouter(events);
        var dispatcher = new TelegramSlashDispatcher(resolver, actorContext, router);

        var result = await dispatcher.DispatchAsync(
            CreateMessage(),
            CreateTarget(),
            inventoryGroupEnabled: true
        );

        Assert.Null(result);
        Assert.Equal(["resolve"], events);
        Assert.Single(resolver.Calls);
        Assert.Empty(router.Calls);
    }

    public static TheoryData<
        string,
        TelegramIdentityLink?,
        Guid,
        BrewDaySlashRouteResult?
    > PostRouteDiscardCases() =>
        new()
        {
            {
                "revoked before release",
                null,
                ownerUserId,
                BrewDaySlashRouteResult.FromBrewDayRead(
                    new BrewDayReadResult(BrewDayReadOutcome.Status, correlationId)
                )
            },
            {
                "relinked to foreign owner",
                new TelegramIdentityLink(foreignUserId, identityId),
                ownerUserId,
                BrewDaySlashRouteResult.FromBrewDayRead(
                    new BrewDayReadResult(BrewDayReadOutcome.Status, correlationId)
                )
            },
            {
                "relinked identity id for same owner",
                new TelegramIdentityLink(ownerUserId, otherIdentityId),
                ownerUserId,
                BrewDaySlashRouteResult.FromBrewDayRead(
                    new BrewDayReadResult(BrewDayReadOutcome.Status, correlationId)
                )
            },
            {
                "empty identity id on recheck",
                new TelegramIdentityLink(ownerUserId, Guid.Empty),
                ownerUserId,
                BrewDaySlashRouteResult.FromBrewDayRead(
                    new BrewDayReadResult(BrewDayReadOutcome.Status, correlationId)
                )
            },
            {
                "actor cleared during route",
                validLink,
                Guid.Empty,
                BrewDaySlashRouteResult.FromBrewDayRead(
                    new BrewDayReadResult(BrewDayReadOutcome.Status, correlationId)
                )
            },
            {
                "actor switched during route",
                validLink,
                foreignUserId,
                BrewDaySlashRouteResult.FromBrewDayRead(
                    new BrewDayReadResult(BrewDayReadOutcome.Status, correlationId)
                )
            },
            {
                "wrong correlation returned by router",
                validLink,
                ownerUserId,
                BrewDaySlashRouteResult.FromBrewDayRead(
                    new BrewDayReadResult(BrewDayReadOutcome.Status, wrongCorrelationId)
                )
            },
            { "null result returned by router", validLink, ownerUserId, null },
        };

    [Theory]
    [MemberData(nameof(PostRouteDiscardCases))]
    public async Task DispatchAsync_PostRouteRevocationRebindOrMismatch_DiscardsResultAndReturnsNull(
        string _,
        TelegramIdentityLink? recheckedLink,
        Guid actorUserIdAfterRoute,
        BrewDaySlashRouteResult? routeResult
    )
    {
        var events = new List<string>();
        var resolver = new RecordingIdentityResolver(events, validLink, recheckedLink);
        var actorContext = new MutableActorContext(ownerUserId, canMutateDomain: false);
        var router = new RecordingSlashRouter(events)
        {
            Handler = (_, _, _, _) =>
            {
                actorContext.UserId = actorUserIdAfterRoute;
                return Task.FromResult(routeResult!);
            },
        };
        var dispatcher = new TelegramSlashDispatcher(resolver, actorContext, router);

        var result = await dispatcher.DispatchAsync(
            CreateMessage(),
            CreateTarget(),
            inventoryGroupEnabled: true
        );

        Assert.Null(result);
        Assert.Equal(["resolve", "route", "resolve"], events);
        Assert.Equal(2, resolver.Calls.Count);
        Assert.Single(router.Calls);
    }

    [Theory]
    [InlineData("before-entry", 0, 0)]
    [InlineData("during-initial-resolve", 1, 0)]
    [InlineData("during-route", 1, 1)]
    [InlineData("during-recheck-resolve", 2, 1)]
    public async Task DispatchAsync_Cancellation_ThrowsBetweenAwaitsEvenWhenPortsIgnoreToken(
        string stage,
        int expectedResolveCalls,
        int expectedRouteCalls
    )
    {
        using var cts = new CancellationTokenSource();
        var events = new List<string>();
        var resolver = new RecordingIdentityResolver(events, validLink, validLink);
        var actorContext = new MutableActorContext(ownerUserId, canMutateDomain: false);
        var router = new RecordingSlashRouter(events)
        {
            Handler = (_, _, _, _) =>
            {
                if (stage == "during-route")
                {
                    cts.Cancel();
                }

                return Task.FromResult(
                    BrewDaySlashRouteResult.FromBrewDayRead(
                        new BrewDayReadResult(BrewDayReadOutcome.Status, correlationId)
                    )
                );
            },
        };

        resolver.OnResolve = callIndex =>
        {
            if (
                (stage == "during-initial-resolve" && callIndex == 1)
                || (stage == "during-recheck-resolve" && callIndex == 2)
            )
            {
                cts.Cancel();
            }
        };

        if (stage == "before-entry")
        {
            cts.Cancel();
        }

        var dispatcher = new TelegramSlashDispatcher(resolver, actorContext, router);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            dispatcher.DispatchAsync(
                CreateMessage(),
                CreateTarget(),
                inventoryGroupEnabled: true,
                cts.Token
            )
        );

        Assert.Equal(expectedResolveCalls, resolver.Calls.Count);
        Assert.Equal(expectedRouteCalls, router.Calls.Count);
    }

    [Theory]
    [InlineData("initial-resolve", 1, 0)]
    [InlineData("route", 1, 1)]
    [InlineData("recheck-resolve", 2, 1)]
    public async Task DispatchAsync_InfrastructureExceptions_PropagateUnmodified(
        string stage,
        int expectedResolveCalls,
        int expectedRouteCalls
    )
    {
        var expected = new InvalidOperationException($"Simulated failure at {stage}.");
        var events = new List<string>();
        var resolver = new RecordingIdentityResolver(events, validLink, validLink)
        {
            OnResolve = callIndex =>
            {
                if (
                    (stage == "initial-resolve" && callIndex == 1)
                    || (stage == "recheck-resolve" && callIndex == 2)
                )
                {
                    throw expected;
                }
            },
        };
        var actorContext = new MutableActorContext(ownerUserId, canMutateDomain: false);
        var router = new RecordingSlashRouter(events)
        {
            Handler = (_, _, _, _) =>
            {
                if (stage == "route")
                {
                    throw expected;
                }

                return Task.FromResult(
                    BrewDaySlashRouteResult.FromBrewDayRead(
                        new BrewDayReadResult(BrewDayReadOutcome.Status, correlationId)
                    )
                );
            },
        };

        var dispatcher = new TelegramSlashDispatcher(resolver, actorContext, router);

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            dispatcher.DispatchAsync(CreateMessage(), CreateTarget(), inventoryGroupEnabled: true)
        );

        Assert.Same(expected, actual);
        Assert.Equal(expectedResolveCalls, resolver.Calls.Count);
        Assert.Equal(expectedRouteCalls, router.Calls.Count);
    }

    [Fact]
    public void Contract_DoesNotAcceptCallerProvidedActiveOrAllowedFlagsAndValidatesCtorArgs()
    {
        var forbiddenPropertyNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "IsIdentityAllowed",
            "IsIdentityActive",
            "IsAllowed",
            "IsActive",
            "Allowed",
            "Active",
        };

        foreach (var property in typeof(TelegramSlashMessage).GetProperties())
        {
            Assert.DoesNotContain(property.Name, forbiddenPropertyNames);
        }

        var resolver = new RecordingIdentityResolver([]);
        var actorContext = new MutableActorContext(ownerUserId, canMutateDomain: false);
        var router = new RecordingSlashRouter([]);

        Assert.Throws<ArgumentNullException>(() =>
            new TelegramSlashDispatcher(null!, actorContext, router)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new TelegramSlashDispatcher(resolver, null!, router)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new TelegramSlashDispatcher(resolver, actorContext, null!)
        );
    }

    public static TheoryData<string, string> MalformedVerifiedBotKeyCases() =>
        new()
        {
            { "empty", "" },
            { "spaces", "   " },
            { "control whitespace", "\t\r\n" },
            { "leading space", " brew-bot" },
            { "trailing space", "brew-bot " },
            { "leading tab", "\tbrew-bot" },
            { "trailing newline", "brew-bot\n" },
            { "embedded nul", "brew\0bot" },
            { "only nul", "\0" },
        };

    [Theory]
    [MemberData(nameof(MalformedVerifiedBotKeyCases))]
    public async Task DispatchAsync_MalformedVerifiedBotKey_ReturnsNullWithoutCallingResolverOrRouter(
        string _,
        string badBotKey
    )
    {
        var events = new List<string>();
        var resolver = new RecordingIdentityResolver(events, validLink, validLink);
        var actorContext = new MutableActorContext(ownerUserId, canMutateDomain: false);
        var router = new RecordingSlashRouter(events);
        var dispatcher = new TelegramSlashDispatcher(resolver, actorContext, router);

        var result = await dispatcher.DispatchAsync(
            CreateMessage(verifiedBotKey: badBotKey),
            CreateTarget(),
            inventoryGroupEnabled: true
        );

        Assert.Null(result);
        Assert.Empty(events);
        Assert.Empty(resolver.Calls);
        Assert.Empty(router.Calls);
    }

    public static TheoryData<string, string?, bool, bool> ConversationScopeCases() =>
        new()
        {
            { "/status", defaultBotKey, false, true },
            { "/status", defaultBotKey, true, true },
            { "/timers", defaultBotKey, true, true },
            { "/stock", defaultBotKey, true, true },
            { "/status", null, true, false },
            { "/timers", null, true, false },
            { "/stock", null, true, false },
        };

    [Theory]
    [MemberData(nameof(ConversationScopeCases))]
    public async Task DispatchAsync_VerifiedBotKey_BuildsExactScopeIndependentlyOfTarget(
        string commandText,
        string? botKey,
        bool supplySpoofedTarget,
        bool expectScope
    )
    {
        var events = new List<string>();
        var resolver = new RecordingIdentityResolver(events, validLink, validLink);
        var actorContext = new MutableActorContext(ownerUserId, canMutateDomain: false);
        var brewDayHandler = new RecordingBrewDayReadHandler(events);
        var inventoryHandler = new RecordingInventoryTextTurnHandler(events);
        var router = new BrewDaySlashRouter(brewDayHandler, inventoryHandler);
        var dispatcher = new TelegramSlashDispatcher(resolver, actorContext, router);

        var spoofedScope = new InventoryTurnConversationScope("spoof-bot", "999999", "thread-9");
        var target = supplySpoofedTarget
            ? CreateTarget() with
            {
                ConversationScope = spoofedScope,
            }
            : null;
        var expectedScope = expectScope
            ? new InventoryTurnConversationScope(
                botKey!,
                senderUserId.ToString(CultureInfo.InvariantCulture),
                "main"
            )
            : null;

        var result = await dispatcher.DispatchAsync(
            CreateMessage(text: commandText, verifiedBotKey: botKey),
            target,
            inventoryGroupEnabled: true
        );

        Assert.NotNull(result);
        Assert.Equal(correlationId, result.CorrelationId);
        if (commandText == "/stock")
        {
            var call = Assert.Single(inventoryHandler.Calls);
            AssertEnvelope(call.Envelope, commandText, expectedScope);
            Assert.Empty(brewDayHandler.Calls);
        }
        else
        {
            var call = Assert.Single(brewDayHandler.Calls);
            Assert.Same(target, call.Target);
            AssertEnvelope(call.Envelope, commandText, expectedScope);
            Assert.Empty(inventoryHandler.Calls);
        }
    }

    private static TelegramSlashMessage CreateMessage(
        Guid? correlation = null,
        long senderId = senderUserId,
        long chatId = senderUserId,
        Guid? verifiedOwner = null,
        string? text = "/status",
        string? verifiedBotKey = null
    ) =>
        new(
            CorrelationId: correlation ?? correlationId,
            SenderTelegramUserId: senderId,
            PrivateChatId: chatId,
            VerifiedOwnerUserId: verifiedOwner ?? ownerUserId,
            Text: text
        )
        {
            VerifiedBotKey = verifiedBotKey,
        };

    private static BrewDayReadTarget CreateTarget() =>
        new(
            OwnerUserId: ownerUserId,
            ConversationScope: null,
            BrewSessionId: sessionId,
            RemindersOffset: 0
        );

    private static InventoryTextTurnResult CreateInventoryResult(Guid id) =>
        new(
            Outcome: InventoryTurnOutcome.StockDetailed,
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
            ToolCallsDispatched: 1,
            ProposalTrace: [],
            DispatchTrace: []
        );

    private static void AssertEnvelope(
        InventoryVerifiedTurnEnvelope envelope,
        string expectedText,
        InventoryTurnConversationScope? expectedScope = null
    )
    {
        Assert.Equal(correlationId, envelope.CorrelationId);
        Assert.Equal(ownerUserId, envelope.ResolvedUserId);
        Assert.True(envelope.IsIdentityAllowed);
        Assert.True(envelope.IsIdentityActive);
        Assert.Equal(InventoryTurnUpdateKind.TextMessage, envelope.UpdateKind);
        Assert.Equal(expectedText, envelope.Text);
        Assert.Equal(expectedScope, envelope.ConversationScope);
        Assert.Null(envelope.TrustedContext);
    }

    private sealed class MutableActorContext : IApplicationActorContext
    {
        public MutableActorContext(Guid userId, bool canMutateDomain)
        {
            this.UserId = userId;
            this.CanMutateDomain = canMutateDomain;
        }

        public Guid UserId { get; set; }

        public bool CanMutateDomain { get; }
    }

    private sealed class RecordingIdentityResolver : ITelegramIdentityResolver
    {
        private readonly List<string> events;
        private readonly Queue<TelegramIdentityLink?> responses;

        public RecordingIdentityResolver(
            List<string> events,
            params TelegramIdentityLink?[] responses
        )
        {
            this.events = events;
            this.responses = new Queue<TelegramIdentityLink?>(responses);
        }

        public List<(long TelegramUserId, CancellationToken Token)> Calls { get; } = [];

        public Action<int>? OnResolve { get; set; }

        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        )
        {
            this.events.Add("resolve");
            this.Calls.Add((telegramUserId, cancellationToken));
            this.OnResolve?.Invoke(this.Calls.Count);
            var next = this.responses.Count > 0 ? this.responses.Dequeue() : null;
            return Task.FromResult(next);
        }
    }

    private sealed class RecordingSlashRouter : IBrewDaySlashRouter
    {
        private readonly List<string> events;

        public RecordingSlashRouter(List<string> events)
        {
            this.events = events;
        }

        public List<(
            InventoryVerifiedTurnEnvelope Envelope,
            BrewDayReadTarget? Target,
            bool InventoryGroupEnabled,
            CancellationToken Token
        )> Calls { get; } = [];

        public Func<
            InventoryVerifiedTurnEnvelope,
            BrewDayReadTarget?,
            bool,
            CancellationToken,
            Task<BrewDaySlashRouteResult>
        >? Handler { get; set; }

        public Task<BrewDaySlashRouteResult> RouteAsync(
            InventoryVerifiedTurnEnvelope envelope,
            BrewDayReadTarget? target,
            bool inventoryGroupEnabled,
            CancellationToken cancellationToken = default
        )
        {
            this.events.Add("route");
            this.Calls.Add((envelope, target, inventoryGroupEnabled, cancellationToken));
            if (this.Handler is not null)
            {
                return this.Handler(envelope, target, inventoryGroupEnabled, cancellationToken);
            }

            return Task.FromResult(BrewDaySlashRouteResult.NotACommand(envelope.CorrelationId));
        }
    }

    private sealed class RecordingBrewDayReadHandler : IBrewDayReadHandler
    {
        private readonly List<string> events;

        public RecordingBrewDayReadHandler(List<string> events)
        {
            this.events = events;
        }

        public List<(
            InventoryVerifiedTurnEnvelope Envelope,
            BrewDayReadTarget? Target,
            CancellationToken Token
        )> Calls { get; } = [];

        public BrewDayReadResult NextResult { get; set; } =
            new(BrewDayReadOutcome.Status, correlationId);

        public Task<BrewDayReadResult> HandleAsync(
            InventoryVerifiedTurnEnvelope envelope,
            BrewDayReadTarget? target,
            CancellationToken cancellationToken = default
        )
        {
            this.events.Add("brew-day");
            this.Calls.Add((envelope, target, cancellationToken));
            return Task.FromResult(this.NextResult);
        }
    }

    private sealed class RecordingInventoryTextTurnHandler : IInventoryTextTurnHandler
    {
        private readonly List<string> events;

        public RecordingInventoryTextTurnHandler(List<string> events)
        {
            this.events = events;
        }

        public List<(
            InventoryVerifiedTurnEnvelope Envelope,
            InventoryTurnControls Controls,
            CancellationToken Token
        )> Calls { get; } = [];

        public InventoryTextTurnResult NextResult { get; set; } =
            CreateInventoryResult(correlationId);

        public Task<InventoryTextTurnResult> HandleAsync(
            InventoryVerifiedTurnEnvelope envelope,
            InventoryTurnControls controls,
            CancellationToken cancellationToken = default
        )
        {
            this.events.Add("inventory");
            this.Calls.Add((envelope, controls, cancellationToken));
            return Task.FromResult(this.NextResult);
        }
    }
}
