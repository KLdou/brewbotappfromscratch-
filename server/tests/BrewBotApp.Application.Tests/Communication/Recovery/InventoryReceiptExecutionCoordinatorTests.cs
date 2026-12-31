using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Communication.Recovery;
using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Tests.Communication.Tools.Inventory;
using BrewBotApp.Application.Tests.Communication.Turns;
using Xunit;

namespace BrewBotApp.Application.Tests.Communication.Recovery;

public sealed class InventoryReceiptExecutionCoordinatorTests
{
    private static readonly Guid ownerUserId = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid otherUserId = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid canonicalMaltId = Guid.Parse(
        "33333333-3333-4333-8333-333333333333"
    );

    private static readonly InventoryReceiptRoute defaultRoute = new(
        BotKey: "bot-main",
        ChatKey: "chat-100",
        ThreadKey: "thread-7"
    );

    private static readonly InventoryReceiptArguments defaultArgs = new(
        OriginalName: "Pilsner Malt",
        Amount: 5.0m,
        Unit: "kg",
        CanonicalIngredientId: canonicalMaltId,
        IngredientKind: "Malt",
        PurchasedOn: new DateOnly(2026, 12, 30)
    );

    private static InventoryReceiptActor AllowedActor(Guid? userId = null) =>
        new(userId ?? ownerUserId, IsAllowed: true, IsActive: true);

    private static InventoryReceiptExecutionCoordinator CreateExecutionCoordinator(
        MutableTestActorContext actorContext,
        IInventoryReceiptRecoveryStore store,
        SimulatedInventoryReceiptBackend backend,
        string scopeId = "scope-1"
    ) =>
        new(
            actorContext,
            store,
            new ScopedRecordingInventoryToolAdapter(scopeId, actorContext, backend)
        );

    [Fact]
    public void Contracts_PreserveExistingOutcomesAndExecutionCoordinatorHasNoDeliveryDependency()
    {
        Assert.Equal(0, (int)InventoryReceiptRecoveryOutcome.Completed);
        Assert.Equal(11, (int)InventoryReceiptRecoveryOutcome.InvalidRequest);
        Assert.Equal(12, (int)InventoryReceiptRecoveryOutcome.ReadyForOutbox);

        var ctors = typeof(InventoryReceiptExecutionCoordinator).GetConstructors();
        var ctor = Assert.Single(ctors);
        var parameterTypes = ctor.GetParameters().Select(p => p.ParameterType).ToArray();
        Assert.Equal(
            [
                typeof(BrewBotApp.Application.Common.Identity.IApplicationActorContext),
                typeof(IInventoryReceiptRecoveryStore),
                typeof(IInventoryToolAdapter),
            ],
            parameterTypes
        );
    }

    [Fact]
    public async Task ProposalToExecutionToReplayAfterMissedStaging_ExecutesOnceWithoutModelOrDelivery()
    {
        var eventLog = new List<string>();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
        var receiptCommands = new RecordingInventoryReceiptCommands();
        var model = new ScriptedInventoryTurnModel();
        var turnHandler = new InventoryTextTurnHandler(
            actorContext,
            new InventoryToolBinder(),
            new InventoryToolAdapter(
                new RecordingInventoryQueries(),
                new RecordingInventoryPackageQueries(),
                receiptCommands,
                actorContext
            ),
            new RecordingCanonicalIngredientQueries(),
            model
        );

        var correlationId = Guid.NewGuid();
        model.EnqueueStep(
            (_, _) =>
                Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            CallId: "rcpt-bridge-1",
                            ToolName: InventoryToolNames.RecordReceipt,
                            ArgumentsJson: $$$"""{"originalName":"Pilsner Malt","amount":5.0,"unit":"kg","canonicalIngredientId":"{{{canonicalMaltId}}}","ingredientKind":"Malt","purchasedOn":"2026-12-30"}"""
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
                    )
                )
        );

        var proposal = await turnHandler.ProposeAsync(
            new InventoryVerifiedTurnEnvelope(
                CorrelationId: correlationId,
                ResolvedUserId: ownerUserId,
                IsIdentityAllowed: true,
                IsIdentityActive: true,
                UpdateKind: InventoryTurnUpdateKind.TextMessage,
                Text: "Купил 5 кг Pilsner Malt"
            ),
            new InventoryTurnControls(
                InventoryGroupEnabled: true,
                WritesEnabled: true,
                MutationIdempotencyKey: "srv-bridge-001",
                MaxModelSteps: 3,
                MaxToolCalls: 3,
                TotalTokenBudget: 100
            )
        );

        Assert.Equal(InventoryTurnOutcome.ReceiptProposed, proposal.Outcome);
        Assert.Equal(defaultArgs, proposal.ProposedReceipt);
        Assert.Empty(receiptCommands.ReceiptCalls);
        Assert.Single(model.RecordedCalls);

        var store = new InMemoryInventoryReceiptRecoveryStore(eventLog);
        var backend = new SimulatedInventoryReceiptBackend(eventLog);
        var firstCoordinator = CreateExecutionCoordinator(actorContext, store, backend, "exec-1");

        var first = await firstCoordinator.ExecuteForOutboxAsync(
            new InventoryReceiptPrepareRequest(
                AllowedActor(),
                new InventoryReceiptIdentity(defaultRoute, 1001, 501, correlationId),
                proposal.ProposedReceipt!,
                "srv-bridge-001"
            )
        );

        Assert.Equal(InventoryReceiptRecoveryOutcome.ReadyForOutbox, first.Outcome);
        Assert.NotNull(first.EntryId);
        Assert.Equal(correlationId, first.CorrelationId);
        Assert.NotNull(first.Receipt);
        Assert.Equal(defaultArgs, first.PreparedArguments);
        Assert.True(first.ExecutedInThisCall);
        Assert.False(first.DeliveredInThisCall);
        Assert.False(first.DeliveryAlreadyCompleted);
        Assert.Equal(0, store.DeliveryClaimCallCount);
        Assert.Equal(
            ["store:prepare", "store:claim-exec", "adapter:exec-1", "store:save-exec-success"],
            eventLog
        );

        // Missed outbox staging: replay via ExecuteForOutboxAsync in a new scope with alias/changed args.
        var replay = await CreateExecutionCoordinator(actorContext, store, backend, "exec-2")
            .ExecuteForOutboxAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 1002, 501, Guid.NewGuid()),
                    defaultArgs with
                    {
                        Amount = 99m,
                    },
                    "srv-bridge-ignored"
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.ReadyForOutbox, replay.Outcome);
        Assert.Equal(first.EntryId, replay.EntryId);
        Assert.Equal(correlationId, replay.CorrelationId);
        Assert.Equal(first.Receipt!.OperationId, replay.Receipt!.OperationId);
        Assert.Equal(defaultArgs, replay.PreparedArguments);
        Assert.False(replay.ExecutedInThisCall);
        Assert.False(replay.DeliveredInThisCall);
        Assert.False(replay.DeliveryAlreadyCompleted);

        // Also replay via RecoverForOutboxAsync using alias updateId.
        var recovered = await CreateExecutionCoordinator(actorContext, store, backend, "exec-3")
            .RecoverForOutboxAsync(
                new InventoryReceiptRecoveryRequest(
                    AllowedActor(),
                    new InventoryReceiptRecoveryLookup(defaultRoute, 1002, 501)
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.ReadyForOutbox, recovered.Outcome);
        Assert.Equal(first.EntryId, recovered.EntryId);
        Assert.Equal(correlationId, recovered.CorrelationId);
        Assert.Equal(first.Receipt.OperationId, recovered.Receipt!.OperationId);
        Assert.Equal(defaultArgs, recovered.PreparedArguments);
        Assert.False(recovered.ExecutedInThisCall);
        Assert.False(recovered.DeliveredInThisCall);
        Assert.False(recovered.DeliveryAlreadyCompleted);

        Assert.Single(model.RecordedCalls);
        Assert.Equal(1, backend.ActualTransactionCount);
        Assert.Single(backend.Calls);
        Assert.Equal(0, store.DeliveryClaimCallCount);
        Assert.DoesNotContain(eventLog, e => e.Contains("delivery", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ExecuteForOutboxAsync_ConcurrentDifferentArguments_UsesWinnerAndReturnsBusyToLoser()
    {
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        backend.EnqueueCustomHandler(
            async (_, commit, ct) =>
            {
                entered.TrySetResult();
                await release.Task.WaitAsync(ct);
                return commit();
            }
        );

        var argsA = defaultArgs with { OriginalName = "Winner", Amount = 4m };
        var argsB = defaultArgs with { OriginalName = "Loser", Amount = 9m };
        using var barrier = new Barrier(2);

        var task1 = Task.Run(async () =>
        {
            barrier.SignalAndWait();
            return await CreateExecutionCoordinator(actorContext, store, backend, "w1")
                .ExecuteForOutboxAsync(
                    new InventoryReceiptPrepareRequest(
                        AllowedActor(),
                        new InventoryReceiptIdentity(defaultRoute, 2001, 601, Guid.NewGuid()),
                        argsA,
                        "srv-race-1"
                    )
                );
        });
        var task2 = Task.Run(async () =>
        {
            barrier.SignalAndWait();
            return await CreateExecutionCoordinator(actorContext, store, backend, "w2")
                .ExecuteForOutboxAsync(
                    new InventoryReceiptPrepareRequest(
                        AllowedActor(),
                        new InventoryReceiptIdentity(defaultRoute, 2001, 601, Guid.NewGuid()),
                        argsB,
                        "srv-race-2"
                    )
                );
        });

        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        release.TrySetResult();

        var results = await Task.WhenAll(task1, task2);
        var ready = Assert.Single(
            results,
            r => r.Outcome == InventoryReceiptRecoveryOutcome.ReadyForOutbox
        );
        var busy = Assert.Single(results, r => r.Outcome == InventoryReceiptRecoveryOutcome.Busy);

        var snapshot = store.GetSnapshot(ready.EntryId!.Value)!;
        Assert.Equal(snapshot.Arguments, ready.PreparedArguments);
        Assert.Equal(snapshot.CorrelationId, ready.CorrelationId);
        Assert.Equal(ready.EntryId, busy.EntryId);
        Assert.Null(busy.Receipt);
        Assert.Null(busy.PreparedArguments);
        Assert.Equal(1, backend.ActualTransactionCount);
        Assert.Equal(0, store.DeliveryClaimCallCount);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task RecoverForOutboxAsync_UnknownCommitInNewScope_RetriesWithOriginalKey(
        bool commitBeforeDrop,
        bool expectedReplayed
    )
    {
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
        backend.EnqueueMode(
            commitBeforeDrop
                ? SimulatedReceiptScriptMode.CommitThenThrowUnknown
                : SimulatedReceiptScriptMode.RollbackThenThrowUnknown
        );

        var correlationId = Guid.NewGuid();
        var request = new InventoryReceiptPrepareRequest(
            AllowedActor(),
            new InventoryReceiptIdentity(defaultRoute, 3001, 701, correlationId),
            defaultArgs,
            "srv-unknown-key"
        );

        var first = await CreateExecutionCoordinator(actorContext, store, backend, "s1")
            .ExecuteForOutboxAsync(request);
        Assert.Equal(InventoryReceiptRecoveryOutcome.CommitOutcomeUnknown, first.Outcome);
        Assert.Null(first.Receipt);
        Assert.Null(first.PreparedArguments);

        var dup = await CreateExecutionCoordinator(actorContext, store, backend, "s2")
            .ExecuteForOutboxAsync(request with { IdempotencyKey = "srv-other-key" });
        Assert.Equal(InventoryReceiptRecoveryOutcome.CommitOutcomeUnknown, dup.Outcome);
        Assert.Null(dup.Receipt);
        Assert.Null(dup.PreparedArguments);
        Assert.Single(backend.Calls);

        var recovered = await CreateExecutionCoordinator(actorContext, store, backend, "s3")
            .RecoverForOutboxAsync(
                new InventoryReceiptRecoveryRequest(
                    AllowedActor(),
                    new InventoryReceiptRecoveryLookup(defaultRoute, 3001, 701)
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.ReadyForOutbox, recovered.Outcome);
        Assert.Equal(first.EntryId, recovered.EntryId);
        Assert.Equal(correlationId, recovered.CorrelationId);
        Assert.Equal(defaultArgs, recovered.PreparedArguments);
        Assert.True(recovered.ExecutedInThisCall);
        Assert.False(recovered.DeliveredInThisCall);
        Assert.False(recovered.DeliveryAlreadyCompleted);
        Assert.Equal(expectedReplayed, recovered.Receipt!.WasReplayed);
        Assert.Equal(2, backend.Calls.Count);
        Assert.Equal("srv-unknown-key", backend.Calls[1].IdempotencyKey);
        Assert.Equal(defaultArgs, backend.Calls[1].Arguments);
        Assert.Equal(1, backend.ActualTransactionCount);
        Assert.Equal(0, store.DeliveryClaimCallCount);
    }

    [Fact]
    public async Task ExecuteForOutboxAsync_FailedPersistenceTerminalFailureAndStaleClaim_NeverReadyOrDelivered()
    {
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

        // SaveExecutionSuccess throws -> ResultPersistenceFailed.
        var persistStore = new InMemoryInventoryReceiptRecoveryStore();
        var persistBackend = new SimulatedInventoryReceiptBackend();
        persistStore.FailNextSaveExecutionSuccess(new IOException("db unavailable"));
        var persistResult = await CreateExecutionCoordinator(
                actorContext,
                persistStore,
                persistBackend
            )
            .ExecuteForOutboxAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 4001, 801, Guid.NewGuid()),
                    defaultArgs,
                    "srv-persist-fail"
                )
            );
        Assert.Equal(
            InventoryReceiptRecoveryOutcome.ResultPersistenceFailed,
            persistResult.Outcome
        );
        Assert.Null(persistResult.Receipt);
        Assert.Null(persistResult.PreparedArguments);
        Assert.Equal(0, persistStore.DeliveryClaimCallCount);

        // Terminal failure -> ExecutionFailed with typed CommandError, no retry.
        var failStore = new InMemoryInventoryReceiptRecoveryStore();
        var failBackend = new SimulatedInventoryReceiptBackend();
        failBackend.EnqueueMode(SimulatedReceiptScriptMode.ReturnConflict);
        var failReq = new InventoryReceiptPrepareRequest(
            AllowedActor(),
            new InventoryReceiptIdentity(defaultRoute, 4002, 802, Guid.NewGuid()),
            defaultArgs,
            "srv-term-fail"
        );
        var failFirst = await CreateExecutionCoordinator(actorContext, failStore, failBackend)
            .ExecuteForOutboxAsync(failReq);
        Assert.Equal(InventoryReceiptRecoveryOutcome.ExecutionFailed, failFirst.Outcome);
        Assert.Equal(CommandFailureKind.Conflict, failFirst.CommandError?.Kind);
        Assert.Null(failFirst.Receipt);
        Assert.Null(failFirst.PreparedArguments);

        var failReplay = await CreateExecutionCoordinator(actorContext, failStore, failBackend)
            .RecoverForOutboxAsync(
                new InventoryReceiptRecoveryRequest(
                    AllowedActor(),
                    new InventoryReceiptRecoveryLookup(defaultRoute, 4002, 802)
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.ExecutionFailed, failReplay.Outcome);
        Assert.Null(failReplay.Receipt);
        Assert.Null(failReplay.PreparedArguments);
        Assert.Single(failBackend.Calls);
        Assert.Equal(0, failStore.DeliveryClaimCallCount);

        // Stale fencing token on SaveExecutionSuccess -> StaleClaim.
        var innerStale = new InMemoryInventoryReceiptRecoveryStore();
        var staleStore = new FaultInjectingExecutionStore(innerStale)
        {
            OverrideSaveExecutionSuccess = (entryId, _, _, _) =>
                Task.FromResult(
                    new ReceiptMutationResult(
                        ReceiptMutationStatus.StaleFencingToken,
                        innerStale.GetSnapshot(entryId)
                    )
                ),
        };
        var staleBackend = new SimulatedInventoryReceiptBackend();
        var staleResult = await CreateExecutionCoordinator(actorContext, staleStore, staleBackend)
            .ExecuteForOutboxAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 4003, 803, Guid.NewGuid()),
                    defaultArgs,
                    "srv-stale-claim"
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.StaleClaim, staleResult.Outcome);
        Assert.Null(staleResult.Receipt);
        Assert.Null(staleResult.PreparedArguments);
        Assert.Equal(0, innerStale.DeliveryClaimCallCount);
    }

    [Fact]
    public async Task ExecuteForOutboxAsync_DeliveredAndOtherDeliveryStates_HandledClosedWithoutDelivery()
    {
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
        var backend = new SimulatedInventoryReceiptBackend();

        // 1. Delivered -> Completed with DeliveryAlreadyCompleted=true, PreparedArguments=null.
        var deliveredStore = new InMemoryInventoryReceiptRecoveryStore();
        var deliveredReq = new InventoryReceiptPrepareRequest(
            AllowedActor(),
            new InventoryReceiptIdentity(defaultRoute, 5001, 901, Guid.NewGuid()),
            defaultArgs,
            "srv-deliv-done"
        );
        var ready = await CreateExecutionCoordinator(actorContext, deliveredStore, backend)
            .ExecuteForOutboxAsync(deliveredReq);
        Assert.Equal(InventoryReceiptRecoveryOutcome.ReadyForOutbox, ready.Outcome);
        var delivClaim = await deliveredStore.TryClaimDeliveryAsync(ready.EntryId!.Value);
        await deliveredStore.SaveDeliverySucceededAsync(
            ready.EntryId.Value,
            delivClaim.FencingToken
        );
        var beforeCalls = deliveredStore.DeliveryClaimCallCount;

        var completed = await CreateExecutionCoordinator(actorContext, deliveredStore, backend)
            .ExecuteForOutboxAsync(deliveredReq);
        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, completed.Outcome);
        Assert.True(completed.DeliveryAlreadyCompleted);
        Assert.False(completed.DeliveredInThisCall);
        Assert.False(completed.ExecutedInThisCall);
        Assert.Equal(ready.Receipt!.OperationId, completed.Receipt!.OperationId);
        Assert.Null(completed.PreparedArguments);
        Assert.Equal(beforeCalls, deliveredStore.DeliveryClaimCallCount);

        // 2. Delivering (in-flight) -> Busy, no Receipt, no PreparedArguments.
        var inflightStore = new InMemoryInventoryReceiptRecoveryStore();
        var inflightReq = new InventoryReceiptPrepareRequest(
            AllowedActor(),
            new InventoryReceiptIdentity(defaultRoute, 5002, 902, Guid.NewGuid()),
            defaultArgs,
            "srv-deliv-inflight"
        );
        var inflightReady = await CreateExecutionCoordinator(actorContext, inflightStore, backend)
            .ExecuteForOutboxAsync(inflightReq);
        _ = await inflightStore.TryClaimDeliveryAsync(inflightReady.EntryId!.Value);
        var inflightBefore = inflightStore.DeliveryClaimCallCount;

        var busy = await CreateExecutionCoordinator(actorContext, inflightStore, backend)
            .RecoverForOutboxAsync(
                new InventoryReceiptRecoveryRequest(
                    AllowedActor(),
                    new InventoryReceiptRecoveryLookup(defaultRoute, 5002, 902)
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.Busy, busy.Outcome);
        Assert.Null(busy.Receipt);
        Assert.Null(busy.PreparedArguments);
        Assert.Equal(inflightBefore, inflightStore.DeliveryClaimCallCount);

        // 3. Failed delivery -> fails closed, no ready result, no delivery claim.
        var failedDelivStore = new InMemoryInventoryReceiptRecoveryStore();
        var failedDelivReq = new InventoryReceiptPrepareRequest(
            AllowedActor(),
            new InventoryReceiptIdentity(defaultRoute, 5003, 903, Guid.NewGuid()),
            defaultArgs,
            "srv-deliv-failed"
        );
        var failedDelivReady = await CreateExecutionCoordinator(
                actorContext,
                failedDelivStore,
                backend
            )
            .ExecuteForOutboxAsync(failedDelivReq);
        var failedClaim = await failedDelivStore.TryClaimDeliveryAsync(
            failedDelivReady.EntryId!.Value
        );
        await failedDelivStore.SaveDeliveryFailedAsync(
            failedDelivReady.EntryId.Value,
            failedClaim.FencingToken,
            "delivery_failed"
        );
        var failedBefore = failedDelivStore.DeliveryClaimCallCount;

        var failedDeliv = await CreateExecutionCoordinator(actorContext, failedDelivStore, backend)
            .RecoverForOutboxAsync(
                new InventoryReceiptRecoveryRequest(
                    AllowedActor(),
                    new InventoryReceiptRecoveryLookup(defaultRoute, 5003, 903)
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed, failedDeliv.Outcome);
        Assert.Null(failedDeliv.Receipt);
        Assert.Null(failedDeliv.PreparedArguments);
        Assert.Equal(failedBefore, failedDelivStore.DeliveryClaimCallCount);

        // 4. NotReady with Succeeded -> fails closed.
        var innerNotReady = new InMemoryInventoryReceiptRecoveryStore();
        var notReadyStore = new FaultInjectingExecutionStore(innerNotReady)
        {
            OverrideSaveExecutionSuccess = async (entryId, token, receipt, ct) =>
            {
                var updated = await innerNotReady.SaveExecutionSuccessAsync(
                    entryId,
                    token,
                    receipt,
                    ct
                );
                return updated with
                {
                    Entry = updated.Entry! with
                    {
                        DeliveryState = InventoryReceiptDeliveryState.NotReady,
                    },
                };
            },
        };
        var notReadyResult = await CreateExecutionCoordinator(actorContext, notReadyStore, backend)
            .ExecuteForOutboxAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 5004, 904, Guid.NewGuid()),
                    defaultArgs,
                    "srv-deliv-notready"
                )
            );
        Assert.Equal(
            InventoryReceiptRecoveryOutcome.ResultPersistenceFailed,
            notReadyResult.Outcome
        );
        Assert.Null(notReadyResult.Receipt);
        Assert.Null(notReadyResult.PreparedArguments);
    }

    [Fact]
    public async Task RecoverForOutboxAsync_OnlyNotFoundIndicatesNoPriorIntent()
    {
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
        var backend = new SimulatedInventoryReceiptBackend();
        var lookup = new InventoryReceiptRecoveryRequest(
            AllowedActor(),
            new InventoryReceiptRecoveryLookup(defaultRoute, 6001, 1001)
        );

        var emptyStore = new InMemoryInventoryReceiptRecoveryStore();
        var notFound = await CreateExecutionCoordinator(actorContext, emptyStore, backend)
            .RecoverForOutboxAsync(lookup);
        Assert.Equal(InventoryReceiptRecoveryOutcome.NotFound, notFound.Outcome);

        var nullEntryStore = new FaultInjectingExecutionStore(emptyStore)
        {
            OverrideTryGetByIdentity = (_, _, _) =>
                Task.FromResult(
                    new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.Found, null)
                ),
        };
        var foundNull = await CreateExecutionCoordinator(actorContext, nullEntryStore, backend)
            .RecoverForOutboxAsync(lookup);
        Assert.NotEqual(InventoryReceiptRecoveryOutcome.NotFound, foundNull.Outcome);
        Assert.Equal(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed, foundNull.Outcome);

        var conflictStore = new FaultInjectingExecutionStore(emptyStore)
        {
            OverrideTryGetByIdentity = (_, _, _) =>
                Task.FromResult(
                    new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.Conflict)
                ),
        };
        var conflict = await CreateExecutionCoordinator(actorContext, conflictStore, backend)
            .RecoverForOutboxAsync(lookup);
        Assert.Equal(InventoryReceiptRecoveryOutcome.Conflict, conflict.Outcome);
    }

    [Fact]
    public async Task ExecuteForOutboxAsync_OwnerRouteMessageMismatchAndAccessRevoked_FailsClosedWithNoDisclosure()
    {
        var baseEntry = new PreparedInventoryReceiptRecord(
            EntryId: Guid.NewGuid(),
            OwnerUserId: ownerUserId,
            TrustedRoute: defaultRoute,
            PrimaryUpdateId: 7001,
            TelegramMessageId: 1101,
            CorrelationId: Guid.NewGuid(),
            Arguments: defaultArgs,
            IdempotencyKey: "srv-mismatch-base",
            ExecutionState: InventoryReceiptExecutionState.Prepared,
            DeliveryState: InventoryReceiptDeliveryState.NotReady,
            Version: 1
        );

        var mismatchCases = new (
            PreparedInventoryReceiptRecord Entry,
            InventoryReceiptRecoveryOutcome Expected
        )[]
        {
            (
                baseEntry with
                {
                    OwnerUserId = otherUserId,
                },
                InventoryReceiptRecoveryOutcome.PermissionDenied
            ),
            (
                baseEntry with
                {
                    TrustedRoute = defaultRoute with { ChatKey = "other-chat" },
                },
                InventoryReceiptRecoveryOutcome.PermissionDenied
            ),
            (baseEntry with { TelegramMessageId = 9999 }, InventoryReceiptRecoveryOutcome.Conflict),
        };

        foreach (var (entry, expected) in mismatchCases)
        {
            var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
            var backend = new SimulatedInventoryReceiptBackend();
            var store = new FaultInjectingExecutionStore(
                new InMemoryInventoryReceiptRecoveryStore()
            )
            {
                OverridePrepareOrGet = (_, _, _, _, _) =>
                    Task.FromResult(
                        new ReceiptJournalPrepareResult(ReceiptJournalPrepareStatus.Existing, entry)
                    ),
            };

            var result = await CreateExecutionCoordinator(actorContext, store, backend)
                .ExecuteForOutboxAsync(
                    new InventoryReceiptPrepareRequest(
                        AllowedActor(),
                        new InventoryReceiptIdentity(defaultRoute, 7001, 1101, Guid.NewGuid()),
                        defaultArgs,
                        "srv-mismatch-req"
                    )
                );

            Assert.Equal(expected, result.Outcome);
            Assert.Null(result.EntryId);
            Assert.Null(result.CorrelationId);
            Assert.Null(result.Receipt);
            Assert.Null(result.PreparedArguments);
            Assert.Empty(backend.Calls);
        }

        // Access revoked before disclosure (during SaveExecutionSuccessAsync).
        var revokeContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
        var innerRevoke = new InMemoryInventoryReceiptRecoveryStore();
        var revokeStore = new FaultInjectingExecutionStore(innerRevoke)
        {
            OverrideSaveExecutionSuccess = async (entryId, token, receipt, ct) =>
            {
                var updated = await innerRevoke.SaveExecutionSuccessAsync(
                    entryId,
                    token,
                    receipt,
                    ct
                );
                revokeContext.CanMutateDomain = false;
                return updated;
            },
        };
        var revokeBackend = new SimulatedInventoryReceiptBackend();
        var revoked = await CreateExecutionCoordinator(revokeContext, revokeStore, revokeBackend)
            .ExecuteForOutboxAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 7010, 1110, Guid.NewGuid()),
                    defaultArgs,
                    "srv-revoke-disclosure"
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.PermissionDenied, revoked.Outcome);
        Assert.Null(revoked.EntryId);
        Assert.Null(revoked.CorrelationId);
        Assert.Null(revoked.Receipt);
        Assert.Null(revoked.PreparedArguments);
    }

    [Fact]
    public async Task ExecuteForOutboxAsync_ClaimAndSaveSilentSubstitution_FailsClosed()
    {
        var claimMutations = new Func<
            PreparedInventoryReceiptRecord,
            PreparedInventoryReceiptRecord
        >[]
        {
            e => e with { EntryId = Guid.NewGuid() },
            e => e with { PrimaryUpdateId = e.PrimaryUpdateId + 1 },
            e => e with { TelegramMessageId = e.TelegramMessageId + 1 },
            e => e with { CorrelationId = Guid.NewGuid() },
            e => e with { Arguments = e.Arguments with { Amount = e.Arguments.Amount + 1m } },
            e => e with { IdempotencyKey = "srv-substituted-key" },
            e => e with { ExecutionState = InventoryReceiptExecutionState.Prepared },
            e => e with { DeliveryState = InventoryReceiptDeliveryState.Pending },
            e => e with { Version = 0 },
        };

        for (var i = 0; i < claimMutations.Length; i++)
        {
            var mutate = claimMutations[i];
            var inner = new InMemoryInventoryReceiptRecoveryStore();
            var store = new FaultInjectingExecutionStore(inner)
            {
                OverrideTryClaimExecution = async (entryId, mode, ct) =>
                {
                    var claim = await inner.TryClaimExecutionAsync(entryId, mode, ct);
                    return claim with { Entry = mutate(claim.Entry!) };
                },
            };
            var backend = new SimulatedInventoryReceiptBackend();
            var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

            var result = await CreateExecutionCoordinator(actorContext, store, backend)
                .ExecuteForOutboxAsync(
                    new InventoryReceiptPrepareRequest(
                        AllowedActor(),
                        new InventoryReceiptIdentity(
                            defaultRoute,
                            8000 + i,
                            1200 + i,
                            Guid.NewGuid()
                        ),
                        defaultArgs,
                        $"srv-sub-claim-{i}"
                    )
                );

            Assert.Equal(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed, result.Outcome);
            Assert.Null(result.Receipt);
            Assert.Null(result.PreparedArguments);
            Assert.Empty(backend.Calls);
        }

        var saveMutations = new Func<
            PreparedInventoryReceiptRecord,
            PreparedInventoryReceiptRecord
        >[]
        {
            e => e with { EntryId = Guid.NewGuid() },
            e => e with { PrimaryUpdateId = e.PrimaryUpdateId + 1 },
            e => e with { TelegramMessageId = e.TelegramMessageId + 1 },
            e => e with { CorrelationId = Guid.NewGuid() },
            e => e with { Arguments = e.Arguments with { OriginalName = "Other Malt" } },
            e => e with { IdempotencyKey = "srv-substituted-save-key" },
            e => e with { ReceiptResult = e.ReceiptResult! with { ReceivedAmount = 999m } },
            e => e with { CommandError = new CommandError(CommandFailureKind.Conflict) },
            e => e with { Version = 0 },
        };

        for (var i = 0; i < saveMutations.Length; i++)
        {
            var mutate = saveMutations[i];
            var inner = new InMemoryInventoryReceiptRecoveryStore();
            var store = new FaultInjectingExecutionStore(inner)
            {
                OverrideSaveExecutionSuccess = async (entryId, token, receipt, ct) =>
                {
                    var saved = await inner.SaveExecutionSuccessAsync(entryId, token, receipt, ct);
                    return saved with { Entry = mutate(saved.Entry!) };
                },
            };
            var backend = new SimulatedInventoryReceiptBackend();
            var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

            var result = await CreateExecutionCoordinator(actorContext, store, backend)
                .ExecuteForOutboxAsync(
                    new InventoryReceiptPrepareRequest(
                        AllowedActor(),
                        new InventoryReceiptIdentity(
                            defaultRoute,
                            8100 + i,
                            1300 + i,
                            Guid.NewGuid()
                        ),
                        defaultArgs,
                        $"srv-sub-save-{i}"
                    )
                );

            Assert.Equal(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed, result.Outcome);
            Assert.Null(result.Receipt);
            Assert.Null(result.PreparedArguments);
            Assert.Equal(0, inner.DeliveryClaimCallCount);
        }
    }

    [Fact]
    public async Task ExecuteForOutboxAsync_CancellationAndInvalidIdentities_NeverReadyOrDelivered()
    {
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();

        using (var preCancelled = new CancellationTokenSource())
        {
            preCancelled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                CreateExecutionCoordinator(actorContext, store, backend)
                    .ExecuteForOutboxAsync(
                        new InventoryReceiptPrepareRequest(
                            AllowedActor(),
                            new InventoryReceiptIdentity(defaultRoute, 9001, 1401, Guid.NewGuid()),
                            defaultArgs,
                            "srv-cancel-pre"
                        ),
                        preCancelled.Token
                    )
            );
            Assert.Equal(0, store.PrepareCallCount);
            Assert.Empty(backend.Calls);
        }

        // Cancellation triggered right after SaveExecutionSuccess throws before ReadyForOutbox.
        using (var postSaveCts = new CancellationTokenSource())
        {
            var inner = new InMemoryInventoryReceiptRecoveryStore();
            var cancelStore = new FaultInjectingExecutionStore(inner)
            {
                OverrideSaveExecutionSuccess = async (entryId, token, receipt, ct) =>
                {
                    var saved = await inner.SaveExecutionSuccessAsync(entryId, token, receipt, ct);
                    postSaveCts.Cancel();
                    return saved;
                },
            };
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                CreateExecutionCoordinator(actorContext, cancelStore, backend)
                    .ExecuteForOutboxAsync(
                        new InventoryReceiptPrepareRequest(
                            AllowedActor(),
                            new InventoryReceiptIdentity(defaultRoute, 9002, 1402, Guid.NewGuid()),
                            defaultArgs,
                            "srv-cancel-post-save"
                        ),
                        postSaveCts.Token
                    )
            );
        }

        var invalidResult = await CreateExecutionCoordinator(actorContext, store, backend)
            .ExecuteForOutboxAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(
                        new InventoryReceiptRoute(" bot-padded ", "chat-1"),
                        9003,
                        1403,
                        Guid.NewGuid()
                    ),
                    defaultArgs,
                    "srv-invalid-route"
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.InvalidRequest, invalidResult.Outcome);
        Assert.Null(invalidResult.Receipt);
        Assert.Null(invalidResult.PreparedArguments);
    }

    [Fact]
    public async Task ImmediateDeliveryCoordinator_PreservesSemanticsAndRejectsSubstitutedSave()
    {
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
        var inner = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();

        var normalCoordinator = new InventoryReceiptRecoveryCoordinator(
            actorContext,
            inner,
            new ScopedRecordingInventoryToolAdapter("imm-1", actorContext, backend),
            delivery
        );
        var normal = await normalCoordinator.ExecutePreparedAsync(
            new InventoryReceiptPrepareRequest(
                AllowedActor(),
                new InventoryReceiptIdentity(defaultRoute, 9501, 1501, Guid.NewGuid()),
                defaultArgs,
                "srv-imm-ok"
            )
        );
        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, normal.Outcome);
        Assert.True(normal.ExecutedInThisCall);
        Assert.True(normal.DeliveredInThisCall);
        Assert.Null(normal.PreparedArguments);

        var subInner = new InMemoryInventoryReceiptRecoveryStore();
        var subStore = new FaultInjectingExecutionStore(subInner)
        {
            OverrideSaveExecutionSuccess = async (entryId, token, receipt, ct) =>
            {
                var saved = await subInner.SaveExecutionSuccessAsync(entryId, token, receipt, ct);
                return saved with { Entry = saved.Entry! with { IdempotencyKey = "srv-tampered" } };
            },
        };
        var subDelivery = new RecordingInventoryReceiptDeliveryPort();
        var subCoordinator = new InventoryReceiptRecoveryCoordinator(
            actorContext,
            subStore,
            new ScopedRecordingInventoryToolAdapter("imm-2", actorContext, backend),
            subDelivery
        );
        var subResult = await subCoordinator.ExecutePreparedAsync(
            new InventoryReceiptPrepareRequest(
                AllowedActor(),
                new InventoryReceiptIdentity(defaultRoute, 9502, 1502, Guid.NewGuid()),
                defaultArgs,
                "srv-imm-tampered"
            )
        );
        Assert.Equal(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed, subResult.Outcome);
        Assert.Null(subResult.Receipt);
        Assert.Empty(subDelivery.Messages);
    }

    [Fact]
    public async Task ClaimNotFoundAfterPriorIntent_FailsClosedForOutboxAndPreservesImmediateDelivery()
    {
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

        // ExecuteForOutboxAsync: Prepare creates entry, Claim returns NotFound -> ResultPersistenceFailed.
        var execInner = new InMemoryInventoryReceiptRecoveryStore();
        var execStore = new FaultInjectingExecutionStore(execInner)
        {
            OverrideTryClaimExecution = (_, _, _) =>
                Task.FromResult(new ReceiptClaimResult(ReceiptClaimStatus.NotFound)),
        };
        var execBackend = new SimulatedInventoryReceiptBackend();
        var execOutbox = await CreateExecutionCoordinator(actorContext, execStore, execBackend)
            .ExecuteForOutboxAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 9601, 1601, Guid.NewGuid()),
                    defaultArgs,
                    "srv-c1-exec-claim-nf"
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed, execOutbox.Outcome);
        Assert.Null(execOutbox.Receipt);
        Assert.Null(execOutbox.PreparedArguments);
        Assert.Empty(execBackend.Calls);
        Assert.Equal(0, execInner.DeliveryClaimCallCount);

        // RecoverForOutboxAsync: Lookup finds entry, Claim returns NotFound -> ResultPersistenceFailed.
        var recInner = new InMemoryInventoryReceiptRecoveryStore();
        var recIdentity = new InventoryReceiptIdentity(defaultRoute, 9602, 1602, Guid.NewGuid());
        await recInner.PrepareOrGetAsync(
            ownerUserId,
            recIdentity,
            defaultArgs,
            "srv-c1-rec-claim-nf"
        );
        var recStore = new FaultInjectingExecutionStore(recInner)
        {
            OverrideTryClaimExecution = (_, _, _) =>
                Task.FromResult(new ReceiptClaimResult(ReceiptClaimStatus.NotFound)),
        };
        var recBackend = new SimulatedInventoryReceiptBackend();
        var recOutbox = await CreateExecutionCoordinator(actorContext, recStore, recBackend)
            .RecoverForOutboxAsync(
                new InventoryReceiptRecoveryRequest(
                    AllowedActor(),
                    new InventoryReceiptRecoveryLookup(defaultRoute, 9602, 1602)
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed, recOutbox.Outcome);
        Assert.NotEqual(InventoryReceiptRecoveryOutcome.NotFound, recOutbox.Outcome);
        Assert.Null(recOutbox.Receipt);
        Assert.Null(recOutbox.PreparedArguments);
        Assert.Empty(recBackend.Calls);
        Assert.Equal(0, recInner.DeliveryClaimCallCount);

        // Immediate delivery APIs preserve NotFound behavior on claim miss.
        var immExecInner = new InMemoryInventoryReceiptRecoveryStore();
        var immExecStore = new FaultInjectingExecutionStore(immExecInner)
        {
            OverrideTryClaimExecution = (_, _, _) =>
                Task.FromResult(new ReceiptClaimResult(ReceiptClaimStatus.NotFound)),
        };
        var immDelivery = new RecordingInventoryReceiptDeliveryPort();
        var immExec = await new InventoryReceiptRecoveryCoordinator(
            actorContext,
            immExecStore,
            new ScopedRecordingInventoryToolAdapter(
                "imm-nf-1",
                actorContext,
                new SimulatedInventoryReceiptBackend()
            ),
            immDelivery
        ).ExecutePreparedAsync(
            new InventoryReceiptPrepareRequest(
                AllowedActor(),
                new InventoryReceiptIdentity(defaultRoute, 9603, 1603, Guid.NewGuid()),
                defaultArgs,
                "srv-c1-imm-exec-nf"
            )
        );
        Assert.Equal(InventoryReceiptRecoveryOutcome.NotFound, immExec.Outcome);
        Assert.Empty(immDelivery.Messages);

        var immRecInner = new InMemoryInventoryReceiptRecoveryStore();
        await immRecInner.PrepareOrGetAsync(
            ownerUserId,
            new InventoryReceiptIdentity(defaultRoute, 9604, 1604, Guid.NewGuid()),
            defaultArgs,
            "srv-c1-imm-rec-nf"
        );
        var immRecStore = new FaultInjectingExecutionStore(immRecInner)
        {
            OverrideTryClaimExecution = (_, _, _) =>
                Task.FromResult(new ReceiptClaimResult(ReceiptClaimStatus.NotFound)),
        };
        var immRec = await new InventoryReceiptRecoveryCoordinator(
            actorContext,
            immRecStore,
            new ScopedRecordingInventoryToolAdapter(
                "imm-nf-2",
                actorContext,
                new SimulatedInventoryReceiptBackend()
            ),
            immDelivery
        ).RecoverAsync(
            new InventoryReceiptRecoveryRequest(
                AllowedActor(),
                new InventoryReceiptRecoveryLookup(defaultRoute, 9604, 1604)
            )
        );
        Assert.Equal(InventoryReceiptRecoveryOutcome.NotFound, immRec.Outcome);
        Assert.Empty(immDelivery.Messages);
    }

    [Fact]
    public async Task MalformedCommandErrorForExecutionState_FailsClosedWithAccessPrecedence()
    {
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
        var badError = new CommandError(CommandFailureKind.Conflict, "test");
        var undefinedError = new CommandError((CommandFailureKind)999);

        var baseEntry = new PreparedInventoryReceiptRecord(
            EntryId: Guid.NewGuid(),
            OwnerUserId: ownerUserId,
            TrustedRoute: defaultRoute,
            PrimaryUpdateId: 9701,
            TelegramMessageId: 1701,
            CorrelationId: Guid.NewGuid(),
            Arguments: defaultArgs,
            IdempotencyKey: "srv-c1-err-shape",
            ExecutionState: InventoryReceiptExecutionState.Prepared,
            DeliveryState: InventoryReceiptDeliveryState.NotReady,
            Version: 1
        );

        var malformedLoaded = new[]
        {
            baseEntry with
            {
                ExecutionState = InventoryReceiptExecutionState.Prepared,
                CommandError = badError,
            },
            baseEntry with
            {
                ExecutionState = InventoryReceiptExecutionState.Executing,
                CommandError = badError,
            },
            baseEntry with
            {
                ExecutionState = InventoryReceiptExecutionState.CommitOutcomeUnknown,
                CommandError = badError,
            },
            baseEntry with
            {
                ExecutionState = InventoryReceiptExecutionState.Failed,
                CommandError = null,
            },
            baseEntry with
            {
                ExecutionState = InventoryReceiptExecutionState.Failed,
                CommandError = undefinedError,
            },
        };

        for (var i = 0; i < malformedLoaded.Length; i++)
        {
            var entry = malformedLoaded[i];
            var backend = new SimulatedInventoryReceiptBackend();
            var prepStore = new FaultInjectingExecutionStore(
                new InMemoryInventoryReceiptRecoveryStore()
            )
            {
                OverridePrepareOrGet = (_, _, _, _, _) =>
                    Task.FromResult(
                        new ReceiptJournalPrepareResult(ReceiptJournalPrepareStatus.Existing, entry)
                    ),
            };
            var prepRes = await CreateExecutionCoordinator(actorContext, prepStore, backend)
                .ExecuteForOutboxAsync(
                    new InventoryReceiptPrepareRequest(
                        AllowedActor(),
                        new InventoryReceiptIdentity(defaultRoute, 9701, 1701, Guid.NewGuid()),
                        defaultArgs,
                        $"srv-c1-bad-load-{i}"
                    )
                );
            Assert.Equal(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed, prepRes.Outcome);
            Assert.Null(prepRes.Receipt);
            Assert.Null(prepRes.PreparedArguments);
            Assert.Null(prepRes.CommandError);
            Assert.Empty(backend.Calls);

            var lookupStore = new FaultInjectingExecutionStore(
                new InMemoryInventoryReceiptRecoveryStore()
            )
            {
                OverrideTryGetByIdentity = (_, _, _) =>
                    Task.FromResult(
                        new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.Found, entry)
                    ),
            };
            var recRes = await CreateExecutionCoordinator(actorContext, lookupStore, backend)
                .RecoverForOutboxAsync(
                    new InventoryReceiptRecoveryRequest(
                        AllowedActor(),
                        new InventoryReceiptRecoveryLookup(defaultRoute, 9701, 1701)
                    )
                );
            Assert.Equal(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed, recRes.Outcome);
            Assert.Null(recRes.Receipt);
            Assert.Null(recRes.PreparedArguments);
            Assert.Null(recRes.CommandError);
            Assert.Empty(backend.Calls);
        }

        // Claimed Executing with CommandError -> ResultPersistenceFailed, no command dispatched.
        var claimErrInner = new InMemoryInventoryReceiptRecoveryStore();
        var claimErrStore = new FaultInjectingExecutionStore(claimErrInner)
        {
            OverrideTryClaimExecution = async (entryId, mode, ct) =>
            {
                var claim = await claimErrInner.TryClaimExecutionAsync(entryId, mode, ct);
                return claim with { Entry = claim.Entry! with { CommandError = badError } };
            },
        };
        var claimErrBackend = new SimulatedInventoryReceiptBackend();
        var claimErrRes = await CreateExecutionCoordinator(
                actorContext,
                claimErrStore,
                claimErrBackend
            )
            .ExecuteForOutboxAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 9710, 1710, Guid.NewGuid()),
                    defaultArgs,
                    "srv-c1-claim-err"
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed, claimErrRes.Outcome);
        Assert.Null(claimErrRes.Receipt);
        Assert.Null(claimErrRes.PreparedArguments);
        Assert.Empty(claimErrBackend.Calls);

        // NotEligible Failed without CommandError -> ResultPersistenceFailed, no error disclosed.
        var neErrInner = new InMemoryInventoryReceiptRecoveryStore();
        var neErrStore = new FaultInjectingExecutionStore(neErrInner)
        {
            OverrideTryClaimExecution = (entryId, _, _) =>
            {
                var snap = neErrInner.GetSnapshot(entryId)!;
                return Task.FromResult(
                    new ReceiptClaimResult(
                        ReceiptClaimStatus.NotEligible,
                        Entry: snap with
                        {
                            ExecutionState = InventoryReceiptExecutionState.Failed,
                            CommandError = null,
                            Version = snap.Version + 1,
                        }
                    )
                );
            },
        };
        var neErrRes = await CreateExecutionCoordinator(actorContext, neErrStore, claimErrBackend)
            .ExecuteForOutboxAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 9711, 1711, Guid.NewGuid()),
                    defaultArgs,
                    "srv-c1-ne-err"
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed, neErrRes.Outcome);
        Assert.Null(neErrRes.CommandError);
        Assert.Empty(claimErrBackend.Calls);

        // Access-denial precedence: wrong owner + malformed CommandError -> PermissionDenied.
        var authPreStore = new FaultInjectingExecutionStore(
            new InMemoryInventoryReceiptRecoveryStore()
        )
        {
            OverridePrepareOrGet = (_, _, _, _, _) =>
                Task.FromResult(
                    new ReceiptJournalPrepareResult(
                        ReceiptJournalPrepareStatus.Existing,
                        baseEntry with
                        {
                            OwnerUserId = otherUserId,
                            ExecutionState = InventoryReceiptExecutionState.Prepared,
                            CommandError = badError,
                        }
                    )
                ),
        };
        var authPreRes = await CreateExecutionCoordinator(
                actorContext,
                authPreStore,
                claimErrBackend
            )
            .ExecuteForOutboxAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 9701, 1701, Guid.NewGuid()),
                    defaultArgs,
                    "srv-c1-auth-pre"
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.PermissionDenied, authPreRes.Outcome);
        Assert.Null(authPreRes.EntryId);
        Assert.Empty(claimErrBackend.Calls);
    }

    [Fact]
    public async Task SaveExecutionFailure_NullOrSubstitutedSnapshot_FailsClosedWithAccessPrecedence()
    {
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
        var mutations = new Func<PreparedInventoryReceiptRecord, PreparedInventoryReceiptRecord?>[]
        {
            _ => null,
            e => e with { EntryId = Guid.NewGuid() },
            e => e with { CommandError = null },
            e => e with { CommandError = new CommandError(CommandFailureKind.InvalidData) },
            e => e with { CommandError = new CommandError(CommandFailureKind.Conflict, "other") },
            e => e with { CommandError = new CommandError((CommandFailureKind)999) },
        };

        for (var i = 0; i < mutations.Length; i++)
        {
            var mutate = mutations[i];
            var inner = new InMemoryInventoryReceiptRecoveryStore();
            var store = new FaultInjectingExecutionStore(inner)
            {
                OverrideSaveExecutionFailure = async (entryId, token, error, ct) =>
                {
                    var saved = await inner.SaveExecutionFailureAsync(entryId, token, error, ct);
                    return saved with { Entry = mutate(saved.Entry!) };
                },
            };
            var backend = new SimulatedInventoryReceiptBackend();
            backend.EnqueueMode(SimulatedReceiptScriptMode.ReturnConflict);

            var res = await CreateExecutionCoordinator(actorContext, store, backend)
                .ExecuteForOutboxAsync(
                    new InventoryReceiptPrepareRequest(
                        AllowedActor(),
                        new InventoryReceiptIdentity(
                            defaultRoute,
                            9800 + i,
                            1800 + i,
                            Guid.NewGuid()
                        ),
                        defaultArgs,
                        $"srv-c1-fail-snap-{i}"
                    )
                );
            Assert.Equal(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed, res.Outcome);
            Assert.Null(res.EntryId);
            Assert.Null(res.CorrelationId);
            Assert.Null(res.CommandError);
            Assert.Null(res.Receipt);
            Assert.Null(res.PreparedArguments);
        }

        // Access-denial precedence: wrong owner + null CommandError on Updated failure -> PermissionDenied.
        var authInner = new InMemoryInventoryReceiptRecoveryStore();
        var authStore = new FaultInjectingExecutionStore(authInner)
        {
            OverrideSaveExecutionFailure = async (entryId, token, error, ct) =>
            {
                var saved = await authInner.SaveExecutionFailureAsync(entryId, token, error, ct);
                return saved with
                {
                    Entry = saved.Entry! with { OwnerUserId = otherUserId, CommandError = null },
                };
            },
        };
        var authBackend = new SimulatedInventoryReceiptBackend();
        authBackend.EnqueueMode(SimulatedReceiptScriptMode.ReturnConflict);
        var authRes = await CreateExecutionCoordinator(actorContext, authStore, authBackend)
            .ExecuteForOutboxAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 9820, 1820, Guid.NewGuid()),
                    defaultArgs,
                    "srv-c1-fail-auth-pre"
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.PermissionDenied, authRes.Outcome);
        Assert.Null(authRes.EntryId);
        Assert.Null(authRes.CommandError);

        // Stale fencing token on SaveExecutionFailure still yields StaleClaim.
        var staleInner = new InMemoryInventoryReceiptRecoveryStore();
        var staleStore = new FaultInjectingExecutionStore(staleInner)
        {
            OverrideSaveExecutionFailure = (entryId, _, _, _) =>
                Task.FromResult(
                    new ReceiptMutationResult(
                        ReceiptMutationStatus.StaleFencingToken,
                        staleInner.GetSnapshot(entryId)
                    )
                ),
        };
        var staleBackend = new SimulatedInventoryReceiptBackend();
        staleBackend.EnqueueMode(SimulatedReceiptScriptMode.ReturnConflict);
        var staleRes = await CreateExecutionCoordinator(actorContext, staleStore, staleBackend)
            .ExecuteForOutboxAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 9821, 1821, Guid.NewGuid()),
                    defaultArgs,
                    "srv-c1-fail-stale"
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.StaleClaim, staleRes.Outcome);
        Assert.Null(staleRes.CommandError);
    }

    [Fact]
    public async Task NonAdvancingVersionOnClaimAndSave_FailsClosedAndAllowsOpaqueToken()
    {
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

        // Non-advancing claim (same version and regressed version) -> ResultPersistenceFailed, no command.
        foreach (var delta in new[] { 0L, -1L })
        {
            var inner = new InMemoryInventoryReceiptRecoveryStore();
            var store = new FaultInjectingExecutionStore(inner)
            {
                OverrideTryClaimExecution = async (entryId, mode, ct) =>
                {
                    var pre = inner.GetSnapshot(entryId)!;
                    var claim = await inner.TryClaimExecutionAsync(entryId, mode, ct);
                    return claim with
                    {
                        Entry = claim.Entry! with { Version = pre.Version + delta },
                    };
                },
            };
            var backend = new SimulatedInventoryReceiptBackend();
            var res = await CreateExecutionCoordinator(actorContext, store, backend)
                .ExecuteForOutboxAsync(
                    new InventoryReceiptPrepareRequest(
                        AllowedActor(),
                        new InventoryReceiptIdentity(
                            defaultRoute,
                            9901 + (delta < 0 ? 1 : 0),
                            1901,
                            Guid.NewGuid()
                        ),
                        defaultArgs,
                        $"srv-c1-ver-claim-{delta}"
                    )
                );
            Assert.Equal(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed, res.Outcome);
            Assert.Null(res.Receipt);
            Assert.Null(res.PreparedArguments);
            Assert.Empty(backend.Calls);
        }

        // Non-advancing SaveExecutionSuccess (same and regressed vs claimed record) -> ResultPersistenceFailed.
        foreach (var delta in new[] { 0L, -1L })
        {
            long claimedVersion = 0;
            var inner = new InMemoryInventoryReceiptRecoveryStore();
            var store = new FaultInjectingExecutionStore(inner)
            {
                OverrideTryClaimExecution = async (entryId, mode, ct) =>
                {
                    var claim = await inner.TryClaimExecutionAsync(entryId, mode, ct);
                    claimedVersion = claim.Entry!.Version;
                    return claim;
                },
                OverrideSaveExecutionSuccess = async (entryId, token, receipt, ct) =>
                {
                    var saved = await inner.SaveExecutionSuccessAsync(entryId, token, receipt, ct);
                    return saved with
                    {
                        Entry = saved.Entry! with { Version = claimedVersion + delta },
                    };
                },
            };
            var backend = new SimulatedInventoryReceiptBackend();
            var res = await CreateExecutionCoordinator(actorContext, store, backend)
                .ExecuteForOutboxAsync(
                    new InventoryReceiptPrepareRequest(
                        AllowedActor(),
                        new InventoryReceiptIdentity(
                            defaultRoute,
                            9911 + (delta < 0 ? 1 : 0),
                            1911,
                            Guid.NewGuid()
                        ),
                        defaultArgs,
                        $"srv-c1-ver-succ-{delta}"
                    )
                );
            Assert.Equal(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed, res.Outcome);
            Assert.Null(res.Receipt);
            Assert.Null(res.PreparedArguments);
            Assert.Equal(0, inner.DeliveryClaimCallCount);
        }

        // Non-advancing SaveExecutionFailure (same and regressed vs claimed record) -> ResultPersistenceFailed.
        foreach (var delta in new[] { 0L, -1L })
        {
            long claimedVersion = 0;
            var inner = new InMemoryInventoryReceiptRecoveryStore();
            var store = new FaultInjectingExecutionStore(inner)
            {
                OverrideTryClaimExecution = async (entryId, mode, ct) =>
                {
                    var claim = await inner.TryClaimExecutionAsync(entryId, mode, ct);
                    claimedVersion = claim.Entry!.Version;
                    return claim;
                },
                OverrideSaveExecutionFailure = async (entryId, token, error, ct) =>
                {
                    var saved = await inner.SaveExecutionFailureAsync(entryId, token, error, ct);
                    return saved with
                    {
                        Entry = saved.Entry! with { Version = claimedVersion + delta },
                    };
                },
            };
            var backend = new SimulatedInventoryReceiptBackend();
            backend.EnqueueMode(SimulatedReceiptScriptMode.ReturnConflict);
            var res = await CreateExecutionCoordinator(actorContext, store, backend)
                .ExecuteForOutboxAsync(
                    new InventoryReceiptPrepareRequest(
                        AllowedActor(),
                        new InventoryReceiptIdentity(
                            defaultRoute,
                            9921 + (delta < 0 ? 1 : 0),
                            1921,
                            Guid.NewGuid()
                        ),
                        defaultArgs,
                        $"srv-c1-ver-fail-{delta}"
                    )
                );
            Assert.Equal(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed, res.Outcome);
            Assert.Null(res.CommandError);
            Assert.Null(res.Receipt);
            Assert.Null(res.PreparedArguments);
        }

        // Positive control: fencing token is opaque and independent of Version (token=1 < version=10 -> 11 -> 12).
        var opaqueInner = new InMemoryInventoryReceiptRecoveryStore();
        var opaqueStore = new FaultInjectingExecutionStore(opaqueInner)
        {
            OverridePrepareOrGet = async (owner, id, args, key, ct) =>
            {
                var prepared = await opaqueInner.PrepareOrGetAsync(owner, id, args, key, ct);
                return prepared with { Entry = prepared.Entry! with { Version = 10 } };
            },
            OverrideTryClaimExecution = async (entryId, mode, ct) =>
            {
                var claim = await opaqueInner.TryClaimExecutionAsync(entryId, mode, ct);
                return claim with { FencingToken = 1, Entry = claim.Entry! with { Version = 11 } };
            },
            OverrideSaveExecutionSuccess = async (entryId, _, receipt, ct) =>
            {
                var realClaim = opaqueInner.GetSnapshot(entryId)!;
                return new ReceiptMutationResult(
                    ReceiptMutationStatus.Updated,
                    realClaim with
                    {
                        ExecutionState = InventoryReceiptExecutionState.Succeeded,
                        DeliveryState = InventoryReceiptDeliveryState.Pending,
                        ReceiptResult = receipt,
                        CommandError = null,
                        Version = 12,
                    }
                );
            },
        };
        var opaqueBackend = new SimulatedInventoryReceiptBackend();
        var opaqueRes = await CreateExecutionCoordinator(actorContext, opaqueStore, opaqueBackend)
            .ExecuteForOutboxAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 9930, 1930, Guid.NewGuid()),
                    defaultArgs,
                    "srv-c1-opaque-token"
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.ReadyForOutbox, opaqueRes.Outcome);
        Assert.Equal(defaultArgs, opaqueRes.PreparedArguments);
        Assert.NotNull(opaqueRes.Receipt);
    }

    private sealed class FaultInjectingExecutionStore : IInventoryReceiptRecoveryStore
    {
        private readonly IInventoryReceiptRecoveryStore inner;

        public FaultInjectingExecutionStore(IInventoryReceiptRecoveryStore inner)
        {
            this.inner = inner;
        }

        public Func<
            Guid,
            InventoryReceiptIdentity,
            InventoryReceiptArguments,
            string,
            CancellationToken,
            Task<ReceiptJournalPrepareResult>
        >? OverridePrepareOrGet { get; init; }

        public Func<
            Guid,
            InventoryReceiptRecoveryLookup,
            CancellationToken,
            Task<ReceiptJournalLookupResult>
        >? OverrideTryGetByIdentity { get; init; }

        public Func<
            Guid,
            ReceiptExecutionClaimMode,
            CancellationToken,
            Task<ReceiptClaimResult>
        >? OverrideTryClaimExecution { get; init; }

        public Func<
            Guid,
            long,
            RecordInventoryReceiptResult,
            CancellationToken,
            Task<ReceiptMutationResult>
        >? OverrideSaveExecutionSuccess { get; init; }

        public Func<
            Guid,
            long,
            CommandError,
            CancellationToken,
            Task<ReceiptMutationResult>
        >? OverrideSaveExecutionFailure { get; init; }

        public Task<ReceiptJournalPrepareResult> PrepareOrGetAsync(
            Guid ownerUserId,
            InventoryReceiptIdentity identity,
            InventoryReceiptArguments arguments,
            string idempotencyKey,
            CancellationToken cancellationToken = default
        ) =>
            this.OverridePrepareOrGet is not null
                ? this.OverridePrepareOrGet(
                    ownerUserId,
                    identity,
                    arguments,
                    idempotencyKey,
                    cancellationToken
                )
                : this.inner.PrepareOrGetAsync(
                    ownerUserId,
                    identity,
                    arguments,
                    idempotencyKey,
                    cancellationToken
                );

        public Task<ReceiptJournalLookupResult> TryGetByIdentityAsync(
            Guid ownerUserId,
            InventoryReceiptRecoveryLookup lookup,
            CancellationToken cancellationToken = default
        ) =>
            this.OverrideTryGetByIdentity is not null
                ? this.OverrideTryGetByIdentity(ownerUserId, lookup, cancellationToken)
                : this.inner.TryGetByIdentityAsync(ownerUserId, lookup, cancellationToken);

        public Task<ReceiptClaimResult> TryClaimExecutionAsync(
            Guid entryId,
            ReceiptExecutionClaimMode mode = ReceiptExecutionClaimMode.InitialOnly,
            CancellationToken cancellationToken = default
        ) =>
            this.OverrideTryClaimExecution is not null
                ? this.OverrideTryClaimExecution(entryId, mode, cancellationToken)
                : this.inner.TryClaimExecutionAsync(entryId, mode, cancellationToken);

        public Task<ReceiptMutationResult> SaveExecutionSuccessAsync(
            Guid entryId,
            long fencingToken,
            RecordInventoryReceiptResult receipt,
            CancellationToken cancellationToken = default
        ) =>
            this.OverrideSaveExecutionSuccess is not null
                ? this.OverrideSaveExecutionSuccess(
                    entryId,
                    fencingToken,
                    receipt,
                    cancellationToken
                )
                : this.inner.SaveExecutionSuccessAsync(
                    entryId,
                    fencingToken,
                    receipt,
                    cancellationToken
                );

        public Task<ReceiptMutationResult> SaveExecutionFailureAsync(
            Guid entryId,
            long fencingToken,
            CommandError error,
            CancellationToken cancellationToken = default
        ) =>
            this.OverrideSaveExecutionFailure is not null
                ? this.OverrideSaveExecutionFailure(entryId, fencingToken, error, cancellationToken)
                : this.inner.SaveExecutionFailureAsync(
                    entryId,
                    fencingToken,
                    error,
                    cancellationToken
                );

        public Task<ReceiptMutationResult> SaveCommitOutcomeUnknownAsync(
            Guid entryId,
            long fencingToken,
            CancellationToken cancellationToken = default
        ) => this.inner.SaveCommitOutcomeUnknownAsync(entryId, fencingToken, cancellationToken);

        public Task<ReceiptClaimResult> TryClaimDeliveryAsync(
            Guid entryId,
            CancellationToken cancellationToken = default
        ) => this.inner.TryClaimDeliveryAsync(entryId, cancellationToken);

        public Task<ReceiptMutationResult> SaveDeliverySucceededAsync(
            Guid entryId,
            long fencingToken,
            CancellationToken cancellationToken = default
        ) => this.inner.SaveDeliverySucceededAsync(entryId, fencingToken, cancellationToken);

        public Task<ReceiptMutationResult> SaveDeliveryFailedAsync(
            Guid entryId,
            long fencingToken,
            string failureCode,
            CancellationToken cancellationToken = default
        ) =>
            this.inner.SaveDeliveryFailedAsync(
                entryId,
                fencingToken,
                failureCode,
                cancellationToken
            );
    }
}
