using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Canonical.Queries;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Communication.Recovery;
using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Application.Inventory.Models.Results;
using Xunit;

namespace BrewBotApp.Application.Tests.Communication.Recovery;

public sealed class InventoryReceiptFlowTests
{
    private const string originalText = "Купил 1 кг солода pILSNER";
    private const string secret = "SECRET model or command detail";

    private static readonly Guid ownerId = Guid.Parse("fd723f15-1212-4c0b-becb-d3ab68f2674d");
    private static readonly Guid inboxId = Guid.Parse("bfa10f0a-170f-4884-bbce-69a56266c078");
    private static readonly Guid entryId = Guid.Parse("01da8c3d-3c76-40a4-8105-8375aca71323");
    private static readonly Guid pilsnerId = Guid.Parse("05df9845-6c03-4be8-ba7c-000000000002");

    private static readonly InventoryReceiptIdentity identity = new(
        new InventoryReceiptRoute("bot-main", "123"),
        UpdateId: 12,
        TelegramMessageId: 34,
        CorrelationId: InventoryReceiptFlowTests.inboxId
    );

    private static readonly InventoryTurnControls controls = new(
        InventoryGroupEnabled: true,
        WritesEnabled: true,
        MutationIdempotencyKey: null,
        MaxModelSteps: 3,
        MaxToolCalls: 4,
        TotalTokenBudget: 650,
        CanonicalGroupEnabled: true
    );

    private static readonly InventoryVerifiedTurnEnvelope envelope = new(
        InventoryReceiptFlowTests.inboxId,
        InventoryReceiptFlowTests.ownerId,
        IsIdentityAllowed: true,
        IsIdentityActive: true,
        InventoryTurnUpdateKind.TextMessage,
        originalText,
        new InventoryTurnConversationScope("bot-main", "123", "main")
    );

    private static readonly InventoryReceiptArguments proposal = new(
        "pilsner",
        1m,
        "kg",
        InventoryReceiptFlowTests.pilsnerId
    );

    [Theory]
    [InlineData(null)]
    [InlineData("Malt")]
    public async Task ProcessAsync_RecoversThenResolvesThenProposesOnceAndPersistsTrustedParameters(
        string? proposedKind
    )
    {
        var fixture = new Fixture
        {
            Proposed = ModelResult(
                InventoryReceiptFlowTests.proposal with
                {
                    IngredientKind = proposedKind,
                }
            ),
        };
        using var cancellation = new CancellationTokenSource();

        var decision = await fixture.RunAsync(cancellationToken: cancellation.Token);

        Assert.Equal(InventoryReceiptFlowDecisionKind.Confirmed, decision.Kind);
        Assert.Equal("Записано на склад: Pilsner — 1 кг.", decision.ReplyText);
        Assert.Equal(InventoryReceiptFlowTests.entryId, decision.EntryId);
        Assert.Equal(["recover", "catalog", "propose", "execute"], fixture.Calls);
        Assert.All(fixture.Tokens, token => Assert.Equal(cancellation.Token, token));

        var actor = new InventoryReceiptActor(InventoryReceiptFlowTests.ownerId, true, true);
        var route = InventoryReceiptFlowTests.identity.Route;
        Assert.Equal(
            new InventoryReceiptRecoveryRequest(
                actor,
                new InventoryReceiptRecoveryLookup(route, 12, 34)
            ),
            fixture.RecoveryRequest
        );
        Assert.Equal(new CanonicalIngredientSearchQuery("pILSNER", Limit: 2), fixture.SearchQuery);
        var trusted = new InventoryKnownIngredient(
            InventoryReceiptFlowTests.pilsnerId,
            "Malt",
            "Pilsner"
        );
        var context = new InventoryTrustedTurnContext(
            InventoryReceiptFlowTests.ownerId,
            InventoryReceiptFlowTests.envelope.ConversationScope,
            new KnownIngredientTurnSelection(trusted)
        );
        var key = $"telegram-receipt:{InventoryReceiptFlowTests.inboxId:N}";
        Assert.Equal(
            InventoryReceiptFlowTests.envelope with
            {
                TrustedContext = context,
            },
            fixture.ProposedEnvelope
        );
        Assert.Equal(
            InventoryReceiptFlowTests.controls with
            {
                MutationIdempotencyKey = key,
            },
            fixture.ProposedControls
        );
        Assert.Equal(
            new InventoryReceiptPrepareRequest(
                actor,
                InventoryReceiptFlowTests.identity,
                StoredArguments(),
                key
            ),
            fixture.ExecutionRequest
        );
    }

    [Fact]
    public async Task ProcessAsync_RecoveryReturnsConfirmationWithoutCatalogOrModel()
    {
        var fixture = new Fixture { Recovered = Ready(wasReplayed: true) };

        var decision = await fixture.RunAsync();

        Assert.Equal(InventoryReceiptFlowDecisionKind.Confirmed, decision.Kind);
        Assert.Equal("Записано на склад: Pilsner — 1 кг.", decision.ReplyText);
        Assert.Equal(InventoryReceiptFlowTests.entryId, decision.EntryId);
        Assert.Equal(["recover"], fixture.Calls);
    }

    [Fact]
    public async Task ProcessAsync_CleanMissWithoutExactNameMayFallBackReadOnly()
    {
        var fixture = new Fixture { CatalogCandidateName = "Magnum" };

        var decision = await fixture.RunAsync();

        AssertBare(InventoryReceiptFlowDecisionKind.ReadOnlyFallback, decision);
        Assert.Equal(["recover", "catalog"], fixture.Calls);
    }

    [Fact]
    public async Task ProcessAsync_UnsupportedTextRecoversFirstButDoesNotSearchOrPropose()
    {
        var fixture = new Fixture();

        var decision = await fixture.RunAsync(
            envelope: InventoryReceiptFlowTests.envelope with
            {
                Text = "Покажи остатки",
            }
        );

        AssertBare(InventoryReceiptFlowDecisionKind.ReadOnlyFallback, decision);
        Assert.Equal(["recover"], fixture.Calls);
    }

    [Fact]
    public async Task ProcessAsync_GenuineFailureRepliesSafelyForRecoveryAndExecution()
    {
        var recovered = new Fixture { Recovered = Failed() };
        var executed = new Fixture { Executed = Failed() with { ExecutedInThisCall = true } };

        var recovery = await recovered.RunAsync();
        var execution = await executed.RunAsync();

        AssertSafe(recovery);
        Assert.Equal(recovery, execution);
        Assert.Equal(["recover"], recovered.Calls);
        Assert.Equal(["recover", "catalog", "propose", "execute"], executed.Calls);
    }

    [Fact]
    public async Task ProcessAsync_AllNonReadyRecoveryOutcomesExceptCleanMissDefer()
    {
        foreach (var outcome in Enum.GetValues<InventoryReceiptRecoveryOutcome>())
        {
            if (outcome != InventoryReceiptRecoveryOutcome.NotFound)
            {
                var fixture = new Fixture
                {
                    Recovered = new InventoryReceiptRecoveryResult(outcome),
                };

                AssertBare(InventoryReceiptFlowDecisionKind.Defer, await fixture.RunAsync());
                Assert.Equal(["recover"], fixture.Calls);
            }
        }

        var unknown = new Fixture
        {
            Recovered = new InventoryReceiptRecoveryResult(
                (InventoryReceiptRecoveryOutcome)int.MaxValue
            ),
        };
        AssertBare(InventoryReceiptFlowDecisionKind.Defer, await unknown.RunAsync());
        Assert.Equal(["recover"], unknown.Calls);
    }

    [Fact]
    public async Task ProcessAsync_DirtyMissNeverInvitesANewProposal()
    {
        var miss = new InventoryReceiptRecoveryResult(InventoryReceiptRecoveryOutcome.NotFound);
        InventoryReceiptRecoveryResult[] dirty =
        [
            miss with
            {
                EntryId = Guid.Empty,
            },
            miss with
            {
                CorrelationId = InventoryReceiptFlowTests.inboxId,
            },
            miss with
            {
                Receipt = Receipt(),
            },
            miss with
            {
                PreparedArguments = StoredArguments(),
            },
            miss with
            {
                CommandError = new CommandError(CommandFailureKind.Conflict, secret),
            },
            miss with
            {
                ExecutedInThisCall = true,
            },
            miss with
            {
                DeliveredInThisCall = true,
            },
            miss with
            {
                DeliveryAlreadyCompleted = true,
            },
        ];

        foreach (var result in dirty)
        {
            var fixture = new Fixture { Recovered = result };
            AssertBare(InventoryReceiptFlowDecisionKind.Defer, await fixture.RunAsync());
            Assert.Equal(["recover"], fixture.Calls);
        }
    }

    [Fact]
    public async Task ProcessAsync_MalformedReadyOrFailedRecoveryNeverRepliesOrReplans()
    {
        var ready = Ready();
        var failed = Failed();
        InventoryReceiptRecoveryResult[] dirty =
        [
            ready with
            {
                CorrelationId = Guid.NewGuid(),
            },
            ready with
            {
                EntryId = Guid.Empty,
            },
            ready with
            {
                PreparedArguments = null,
            },
            ready with
            {
                Receipt = Receipt() with { ReceivedAmount = 1m },
            },
            ready with
            {
                DeliveredInThisCall = true,
            },
            ready with
            {
                DeliveryAlreadyCompleted = true,
            },
            ready with
            {
                CommandError = failed.CommandError,
            },
            failed with
            {
                EntryId = null,
            },
            failed with
            {
                CorrelationId = Guid.NewGuid(),
            },
            failed with
            {
                CommandError = null,
            },
            failed with
            {
                Receipt = Receipt(),
            },
            failed with
            {
                DeliveredInThisCall = true,
            },
            failed with
            {
                DeliveryAlreadyCompleted = true,
            },
        ];

        foreach (var result in dirty)
        {
            var fixture = new Fixture { Recovered = result };
            AssertBare(InventoryReceiptFlowDecisionKind.Defer, await fixture.RunAsync());
            Assert.Equal(["recover"], fixture.Calls);
        }
    }

    [Theory]
    [InlineData(InventoryReceiptRecoveryOutcome.NotFound)]
    [InlineData(InventoryReceiptRecoveryOutcome.Busy)]
    [InlineData(InventoryReceiptRecoveryOutcome.CommitOutcomeUnknown)]
    [InlineData(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed)]
    [InlineData(InventoryReceiptRecoveryOutcome.Completed)]
    public async Task ProcessAsync_IndeterminateExecutionNeverRetriesOrReplies(
        InventoryReceiptRecoveryOutcome outcome
    )
    {
        var fixture = new Fixture { Executed = new InventoryReceiptRecoveryResult(outcome) };

        AssertBare(InventoryReceiptFlowDecisionKind.Defer, await fixture.RunAsync());
        Assert.Equal(["recover", "catalog", "propose", "execute"], fixture.Calls);
    }

    [Fact]
    public async Task ProcessAsync_HostileOrMissingProposalsGetOnlyASafeClarification()
    {
        var proposal = InventoryReceiptFlowTests.proposal;
        var valid = ModelResult(proposal);
        InventoryTextTurnResult[] invalid =
        [
            ModelResult(null),
            ModelResult(proposal with { Amount = 2m }),
            ModelResult(proposal with { Amount = 1000m, Unit = "g" }),
            ModelResult(proposal with { Unit = "кг" }),
            ModelResult(proposal with { OriginalName = "Magnum" }),
            ModelResult(proposal with { CanonicalIngredientId = Guid.NewGuid() }),
            ModelResult(proposal with { CanonicalIngredientId = null }),
            ModelResult(proposal with { IngredientKind = "Hop" }),
            ModelResult(proposal with { PurchasedOn = new DateOnly(2026, 12, 31) }),
            valid with
            {
                Outcome = InventoryTurnOutcome.TextReply,
                ReplyText = secret,
            },
            valid with
            {
                Outcome = InventoryTurnOutcome.ClarificationRequired,
                ReplyText = secret,
            },
            valid with
            {
                ReplyText = secret,
            },
            valid with
            {
                QueryError = new QueryError(QueryFailureKind.InvalidData, secret),
            },
            valid with
            {
                CommandError = new CommandError(CommandFailureKind.Conflict, secret),
            },
            valid with
            {
                BindingErrorCode = InventoryToolBindingErrorCode.InvalidPropertyValue,
            },
            valid with
            {
                CommittedReceipt = Receipt(),
            },
        ];

        foreach (var response in invalid)
        {
            var fixture = new Fixture { Proposed = response };
            AssertSafe(await fixture.RunAsync());
            Assert.Equal(["recover", "catalog", "propose"], fixture.Calls);
        }
    }

    [Fact]
    public async Task ProcessAsync_InvalidProposalOwnerOrCorrelationDefersSilently()
    {
        var valid = ModelResult(InventoryReceiptFlowTests.proposal);
        InventoryTextTurnResult[] invalid =
        [
            valid with
            {
                CorrelationId = Guid.Empty,
            },
            valid with
            {
                CorrelationId = Guid.NewGuid(),
            },
            valid with
            {
                Outcome = InventoryTurnOutcome.AuthenticationRequired,
            },
            valid with
            {
                Outcome = InventoryTurnOutcome.PermissionDenied,
            },
        ];

        foreach (var response in invalid)
        {
            var fixture = new Fixture { Proposed = response };
            AssertBare(InventoryReceiptFlowDecisionKind.Defer, await fixture.RunAsync());
            Assert.Equal(["recover", "catalog", "propose"], fixture.Calls);
        }
    }

    [Fact]
    public async Task ProcessAsync_InvalidEnvelopeOrRouteDeferBeforeRecovery()
    {
        var envelope = InventoryReceiptFlowTests.envelope;
        var identity = InventoryReceiptFlowTests.identity;
        var scope = envelope.ConversationScope!;
        var fixture = new Fixture();
        InventoryVerifiedTurnEnvelope[] invalidEnvelopes =
        [
            envelope with
            {
                CorrelationId = Guid.Empty,
            },
            envelope with
            {
                CorrelationId = Guid.NewGuid(),
            },
            envelope with
            {
                ResolvedUserId = Guid.Empty,
            },
            envelope with
            {
                ResolvedUserId = Guid.NewGuid(),
            },
            envelope with
            {
                IsIdentityAllowed = false,
            },
            envelope with
            {
                IsIdentityActive = false,
            },
            envelope with
            {
                UpdateKind = InventoryTurnUpdateKind.Voice,
            },
            envelope with
            {
                Text = null,
            },
            envelope with
            {
                Text = "  ",
            },
            envelope with
            {
                Text = "  /stock",
            },
            envelope with
            {
                TrustedContext = new InventoryTrustedTurnContext(
                    envelope.ResolvedUserId,
                    scope,
                    null
                ),
            },
            envelope with
            {
                ConversationScope = null,
            },
            envelope with
            {
                ConversationScope = scope with { BotKey = "BOT-MAIN" },
            },
            envelope with
            {
                ConversationScope = scope with { ChatKey = "456" },
            },
            envelope with
            {
                ConversationScope = scope with { ChannelOrThreadKey = "MAIN" },
            },
        ];

        foreach (var invalid in invalidEnvelopes)
        {
            AssertBare(
                InventoryReceiptFlowDecisionKind.Defer,
                await fixture.RunAsync(envelope: invalid)
            );
        }

        InventoryReceiptIdentity[] invalidIdentities =
        [
            identity with
            {
                Route = null!,
            },
            identity with
            {
                UpdateId = 0,
            },
            identity with
            {
                TelegramMessageId = -1,
            },
            identity with
            {
                Route = identity.Route with { ThreadKey = "" },
            },
            identity with
            {
                Route = identity.Route with { ThreadKey = "1" },
            },
        ];

        foreach (var invalid in invalidIdentities)
        {
            AssertBare(
                InventoryReceiptFlowDecisionKind.Defer,
                await fixture.RunAsync(identity: invalid)
            );
        }

        foreach (
            var chat in new[]
            {
                "",
                "0",
                "-123",
                "+123",
                "0123",
                " 123",
                "１２３",
                "9223372036854775808",
            }
        )
        {
            AssertBare(
                InventoryReceiptFlowDecisionKind.Defer,
                await fixture.RunAsync(
                    envelope: envelope with
                    {
                        ConversationScope = scope with { ChatKey = chat },
                    },
                    identity: identity with
                    {
                        Route = identity.Route with { ChatKey = chat },
                    }
                )
            );
        }

        foreach (var bot in new[] { "", " bot-main", "bot\0main" })
        {
            AssertBare(
                InventoryReceiptFlowDecisionKind.Defer,
                await fixture.RunAsync(
                    envelope: envelope with
                    {
                        ConversationScope = scope with { BotKey = bot },
                    },
                    identity: identity with
                    {
                        Route = identity.Route with { BotKey = bot },
                    }
                )
            );
        }

        Assert.Empty(fixture.Calls);
    }

    [Fact]
    public async Task ProcessAsync_InvalidControlsOrActorDeferBeforeRecovery()
    {
        var controls = InventoryReceiptFlowTests.controls;
        var fixture = new Fixture();
        InventoryTurnControls[] invalid =
        [
            controls with
            {
                InventoryGroupEnabled = false,
            },
            controls with
            {
                CanonicalGroupEnabled = false,
            },
            controls with
            {
                WritesEnabled = false,
            },
            controls with
            {
                MutationIdempotencyKey = "",
            },
            controls with
            {
                MutationIdempotencyKey = secret,
            },
            controls with
            {
                MaxModelSteps = 0,
            },
            controls with
            {
                MaxToolCalls = -1,
            },
            controls with
            {
                TotalTokenBudget = 0,
            },
        ];

        foreach (var invalidControls in invalid)
        {
            AssertBare(
                InventoryReceiptFlowDecisionKind.Defer,
                await fixture.RunAsync(controls: invalidControls)
            );
        }

        fixture.CanMutateDomain = false;
        AssertBare(InventoryReceiptFlowDecisionKind.Defer, await fixture.RunAsync());
        fixture.CanMutateDomain = true;
        fixture.UserId = Guid.NewGuid();
        AssertBare(InventoryReceiptFlowDecisionKind.Defer, await fixture.RunAsync());
        Assert.Empty(fixture.Calls);
    }

    [Theory]
    [InlineData("recover", 1)]
    [InlineData("catalog", 2)]
    [InlineData("propose", 3)]
    [InlineData("execute", 4)]
    public async Task ProcessAsync_ActorDriftAcrossAwaitsSuppressesFurtherWork(
        string boundary,
        int calls
    )
    {
        var fixture = new Fixture();
        fixture.OnBoundary = step =>
        {
            if (step == boundary)
            {
                fixture.UserId = Guid.NewGuid();
            }
        };

        AssertBare(InventoryReceiptFlowDecisionKind.Defer, await fixture.RunAsync());
        Assert.Equal(calls, fixture.Calls.Count);
        Assert.Equal(boundary, fixture.Calls[^1]);
    }

    [Fact]
    public async Task ProcessAsync_LostMutationAccessAfterRecoverySuppressesAReadyReply()
    {
        var fixture = new Fixture { Recovered = Ready() };
        fixture.OnBoundary = _ => fixture.CanMutateDomain = false;

        AssertBare(InventoryReceiptFlowDecisionKind.Defer, await fixture.RunAsync());
        Assert.Equal(["recover"], fixture.Calls);
    }

    [Fact]
    public async Task ProcessAsync_PreCancellationDoesNotCallAnyPort()
    {
        var fixture = new Fixture();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            fixture.RunAsync(cancellationToken: cancellation.Token)
        );
        Assert.Empty(fixture.Calls);
    }

    [Theory]
    [InlineData("recover", 1)]
    [InlineData("catalog", 2)]
    [InlineData("propose", 3)]
    [InlineData("execute", 4)]
    public async Task ProcessAsync_CancellationAfterAnyPortSuppressesFurtherWork(
        string boundary,
        int calls
    )
    {
        var fixture = new Fixture();
        using var cancellation = new CancellationTokenSource();
        fixture.OnBoundary = step =>
        {
            if (step == boundary)
            {
                cancellation.Cancel();
            }
        };

        var cancelled = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            fixture.RunAsync(cancellationToken: cancellation.Token)
        );
        Assert.Equal(cancellation.Token, cancelled.CancellationToken);
        Assert.Equal(calls, fixture.Calls.Count);
        Assert.Equal(boundary, fixture.Calls[^1]);
    }

    private static void AssertBare(
        InventoryReceiptFlowDecisionKind kind,
        InventoryReceiptFlowDecision decision
    )
    {
        Assert.Equal(kind, decision.Kind);
        Assert.Null(decision.EntryId);
        Assert.Null(decision.ReplyText);
    }

    private static void AssertSafe(InventoryReceiptFlowDecision decision)
    {
        Assert.Equal(InventoryReceiptFlowDecisionKind.SafeReply, decision.Kind);
        Assert.Null(decision.EntryId);
        Assert.False(string.IsNullOrWhiteSpace(decision.ReplyText));
        Assert.DoesNotContain(secret, decision.ReplyText);
        Assert.DoesNotContain(InventoryReceiptFlowTests.inboxId.ToString(), decision.ReplyText);
    }

    private static InventoryReceiptArguments StoredArguments() =>
        InventoryReceiptFlowTests.proposal with
        {
            OriginalName = "Pilsner",
            IngredientKind = "Malt",
        };

    private static RecordInventoryReceiptResult Receipt(bool wasReplayed = false) =>
        new(
            OperationId: Guid.Parse("6cab7da9-1209-4047-9648-b4244c154371"),
            InventoryItemId: Guid.Parse("ade5e11d-fecc-4633-b16b-9605919a9d51"),
            InventoryTransactionId: Guid.Parse("292529c4-d461-4feb-9e0d-0ac90b97ee5e"),
            ReceivedAmount: 1000m,
            Unit: "g",
            CommittedAt: new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero),
            WasReplayed: wasReplayed
        );

    private static InventoryReceiptRecoveryResult Ready(bool wasReplayed = false) =>
        new(
            InventoryReceiptRecoveryOutcome.ReadyForOutbox,
            EntryId: InventoryReceiptFlowTests.entryId,
            CorrelationId: InventoryReceiptFlowTests.inboxId,
            Receipt: Receipt(wasReplayed),
            ExecutedInThisCall: !wasReplayed
        )
        {
            PreparedArguments = StoredArguments(),
        };

    private static InventoryReceiptRecoveryResult Failed() =>
        new(
            InventoryReceiptRecoveryOutcome.ExecutionFailed,
            EntryId: InventoryReceiptFlowTests.entryId,
            CorrelationId: InventoryReceiptFlowTests.inboxId,
            CommandError: new CommandError(CommandFailureKind.InvalidData, secret)
        );

    private static InventoryTextTurnResult ModelResult(InventoryReceiptArguments? arguments) =>
        new(
            InventoryTurnOutcome.ReceiptProposed,
            InventoryReceiptFlowTests.inboxId,
            ReplyText: null,
            DetailedPage: null,
            PackageHistoryPage: null,
            CommittedReceipt: null,
            QueryError: null,
            CommandError: null,
            BindingErrorCode: null,
            new InventoryTurnTokenTotals(3, 0),
            ModelStepsExecuted: 1,
            ToolCallsDispatched: 0,
            ProposalTrace: [],
            DispatchTrace: []
        )
        {
            ProposedReceipt = arguments,
        };

    private sealed class Fixture
        : IApplicationActorContext,
            IInventoryReceiptExecutionCoordinator,
            ICanonicalIngredientQueries
    {
        public Guid UserId { get; set; } = InventoryReceiptFlowTests.ownerId;
        public bool CanMutateDomain { get; set; } = true;
        public List<string> Calls { get; } = [];
        public List<CancellationToken> Tokens { get; } = [];
        public Action<string>? OnBoundary { get; set; }
        public InventoryReceiptRecoveryRequest? RecoveryRequest { get; private set; }
        public InventoryReceiptPrepareRequest? ExecutionRequest { get; private set; }
        public InventoryVerifiedTurnEnvelope? ProposedEnvelope { get; private set; }
        public InventoryTurnControls? ProposedControls { get; private set; }
        public CanonicalIngredientSearchQuery? SearchQuery { get; private set; }
        public string CatalogCandidateName { get; init; } = "Pilsner";

        public InventoryReceiptRecoveryResult Recovered { get; init; } =
            new(InventoryReceiptRecoveryOutcome.NotFound);

        public InventoryReceiptRecoveryResult Executed { get; init; } = Ready();
        public InventoryTextTurnResult Proposed { get; init; } =
            ModelResult(InventoryReceiptFlowTests.proposal);

        public Task<InventoryReceiptFlowDecision> RunAsync(
            InventoryVerifiedTurnEnvelope? envelope = null,
            InventoryReceiptIdentity? identity = null,
            InventoryTurnControls? controls = null,
            CancellationToken cancellationToken = default
        ) =>
            new InventoryReceiptFlow(this, this, this, this.ProposeAsync).ProcessAsync(
                envelope ?? InventoryReceiptFlowTests.envelope,
                identity ?? InventoryReceiptFlowTests.identity,
                controls ?? InventoryReceiptFlowTests.controls,
                cancellationToken
            );

        public async Task<InventoryReceiptRecoveryResult> RecoverForOutboxAsync(
            InventoryReceiptRecoveryRequest request,
            CancellationToken cancellationToken = default
        )
        {
            this.RecoveryRequest = request;
            await this.ReachAsync("recover", cancellationToken);
            return this.Recovered;
        }

        public async Task<InventoryReceiptRecoveryResult> ExecuteForOutboxAsync(
            InventoryReceiptPrepareRequest request,
            CancellationToken cancellationToken = default
        )
        {
            this.ExecutionRequest = request;
            await this.ReachAsync("execute", cancellationToken);
            return this.Executed;
        }

        public async Task<QueryResult<CanonicalIngredientSearchPage>> SearchAsync(
            CanonicalIngredientSearchQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.SearchQuery = query;
            await this.ReachAsync("catalog", cancellationToken);
            var candidate = new CanonicalIngredientCandidate(
                new IngredientIdentity("Malt", InventoryReceiptFlowTests.pilsnerId),
                this.CatalogCandidateName,
                ParentIngredient: null,
                ParentName: null,
                IsActive: true
            );
            return QueryResult<CanonicalIngredientSearchPage>.Success(
                new CanonicalIngredientSearchPage(
                    [candidate],
                    query,
                    TotalRows: 1,
                    HasMore: false,
                    CanonicalIngredientMatchStatus.Unique
                )
            );
        }

        private async Task<InventoryTextTurnResult> ProposeAsync(
            InventoryVerifiedTurnEnvelope envelope,
            InventoryTurnControls controls,
            CancellationToken cancellationToken
        )
        {
            this.ProposedEnvelope = envelope;
            this.ProposedControls = controls;
            await this.ReachAsync("propose", cancellationToken);
            return this.Proposed;
        }

        private async Task ReachAsync(string step, CancellationToken cancellationToken)
        {
            this.Calls.Add(step);
            this.Tokens.Add(cancellationToken);
            await Task.Yield();
            this.OnBoundary?.Invoke(step);
        }
    }
}
