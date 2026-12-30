using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Communication.Recovery;
using BrewBotApp.Application.Communication.Tools.Inventory;
using Xunit;

namespace BrewBotApp.Application.Tests.Communication.Recovery;

public sealed class InventoryReceiptRecoveryTests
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
        IngredientKind: "Fermentable",
        PurchasedOn: new DateOnly(2026, 12, 29)
    );

    private static InventoryReceiptActor AllowedActor(Guid? userId = null) =>
        new(userId ?? ownerUserId, IsAllowed: true, IsActive: true);

    private static InventoryReceiptRecoveryCoordinator CreateCoordinator(
        MutableTestActorContext actorContext,
        InMemoryInventoryReceiptRecoveryStore store,
        SimulatedInventoryReceiptBackend backend,
        RecordingInventoryReceiptDeliveryPort deliveryPort,
        string scopeId = "scope-1"
    )
    {
        var adapter = new ScopedRecordingInventoryToolAdapter(scopeId, actorContext, backend);
        return new InventoryReceiptRecoveryCoordinator(actorContext, store, adapter, deliveryPort);
    }

    [Fact]
    public async Task ExecutePreparedAsync_InitialSuccessAndDuplicate_ExecutesOnceAndDeliversOnceInOrder()
    {
        var eventLog = new List<string>();
        var store = new InMemoryInventoryReceiptRecoveryStore(eventLog);
        var backend = new SimulatedInventoryReceiptBackend(eventLog);
        var delivery = new RecordingInventoryReceiptDeliveryPort(eventLog);
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
        var coordinator = CreateCoordinator(actorContext, store, backend, delivery, "scope-1");

        var correlationId = Guid.NewGuid();
        var identity = new InventoryReceiptIdentity(defaultRoute, 1001, 501, correlationId);
        var request = new InventoryReceiptPrepareRequest(
            AllowedActor(),
            identity,
            defaultArgs,
            "srv-key-001"
        );

        var first = await coordinator.ExecutePreparedAsync(request);

        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, first.Outcome);
        Assert.NotNull(first.EntryId);
        Assert.Equal(correlationId, first.CorrelationId);
        Assert.NotNull(first.Receipt);
        Assert.False(first.Receipt!.WasReplayed);
        Assert.True(first.ExecutedInThisCall);
        Assert.True(first.DeliveredInThisCall);
        Assert.False(first.DeliveryAlreadyCompleted);

        Assert.Equal(
            [
                "store:prepare",
                "store:claim-exec",
                "adapter:scope-1",
                "store:save-exec-success",
                "store:claim-delivery",
                "delivery:send",
                "store:save-delivery-success",
            ],
            eventLog
        );

        var duplicateCoordinator = CreateCoordinator(
            actorContext,
            store,
            backend,
            delivery,
            "scope-2"
        );
        var duplicate = await duplicateCoordinator.ExecutePreparedAsync(
            request with
            {
                Arguments = defaultArgs with { Amount = 99m },
                IdempotencyKey = "srv-key-ignored-duplicate",
            }
        );

        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, duplicate.Outcome);
        Assert.Equal(first.EntryId, duplicate.EntryId);
        Assert.Equal(correlationId, duplicate.CorrelationId);
        Assert.Equal(first.Receipt.OperationId, duplicate.Receipt!.OperationId);
        Assert.False(duplicate.ExecutedInThisCall);
        Assert.False(duplicate.DeliveredInThisCall);
        Assert.True(duplicate.DeliveryAlreadyCompleted);

        Assert.Equal(1, backend.ActualTransactionCount);
        var call = Assert.Single(backend.Calls);
        Assert.Equal("srv-key-001", call.IdempotencyKey);
        Assert.Equal(defaultArgs, call.Arguments);

        var delivered = Assert.Single(delivery.Messages);
        Assert.Equal(defaultRoute, delivered.TrustedRoute);
        Assert.Equal(501, delivered.TelegramMessageId);
        Assert.Equal(correlationId, delivered.CorrelationId);
        Assert.Equal(first.Receipt.OperationId, delivered.Receipt.OperationId);
    }

    [Fact]
    public async Task ExecutePreparedAsync_SecondUpdateSameMessage_AliasesOriginalEntryWithoutRewritingOrReexecuting()
    {
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

        var firstCorrelation = Guid.NewGuid();
        var first = await CreateCoordinator(actorContext, store, backend, delivery, "scope-1")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 2001, 601, firstCorrelation),
                    defaultArgs,
                    "srv-key-msg-601"
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, first.Outcome);

        var second = await CreateCoordinator(actorContext, store, backend, delivery, "scope-2")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 2002, 601, Guid.NewGuid()),
                    defaultArgs with
                    {
                        OriginalName = "Changed Malt",
                        Amount = 12m,
                    },
                    "srv-key-msg-601-second-update"
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, second.Outcome);
        Assert.Equal(first.EntryId, second.EntryId);
        Assert.Equal(firstCorrelation, second.CorrelationId);
        Assert.Equal(first.Receipt!.OperationId, second.Receipt!.OperationId);
        Assert.False(second.ExecutedInThisCall);
        Assert.False(second.DeliveredInThisCall);
        Assert.True(second.DeliveryAlreadyCompleted);

        Assert.Equal(1, store.EntryCount);
        Assert.Equal(1, backend.ActualTransactionCount);
        Assert.Single(backend.Calls);
        Assert.Single(delivery.Messages);
    }

    [Fact]
    public async Task ExecutePreparedAsync_NewMessageWithSameText_ExecutesAndDeliversSeparately()
    {
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

        var first = await CreateCoordinator(actorContext, store, backend, delivery, "scope-1")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 3001, 701, Guid.NewGuid()),
                    defaultArgs,
                    "srv-key-701"
                )
            );

        var second = await CreateCoordinator(actorContext, store, backend, delivery, "scope-2")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 3002, 702, Guid.NewGuid()),
                    defaultArgs,
                    "srv-key-702"
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, first.Outcome);
        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, second.Outcome);
        Assert.NotEqual(first.EntryId, second.EntryId);
        Assert.NotEqual(first.Receipt!.OperationId, second.Receipt!.OperationId);
        Assert.Equal(2, backend.ActualTransactionCount);
        Assert.Equal(2, backend.Calls.Count);
        Assert.Equal("srv-key-701", backend.Calls[0].IdempotencyKey);
        Assert.Equal("srv-key-702", backend.Calls[1].IdempotencyKey);
        Assert.Equal(2, delivery.Messages.Count);
    }

    [Fact]
    public async Task ExecutePreparedAsync_SameUpdateIdDifferentBot_KeepsEntriesAndRoutesIsolated()
    {
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

        var botARoute = new InventoryReceiptRoute("bot-alpha", "chat-100", "thread-1");
        var botBRoute = new InventoryReceiptRoute("bot-beta", "chat-100", "thread-1");

        var first = await CreateCoordinator(actorContext, store, backend, delivery, "scope-a")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(botARoute, 4001, 801, Guid.NewGuid()),
                    defaultArgs,
                    "srv-key-bot-a"
                )
            );

        var second = await CreateCoordinator(actorContext, store, backend, delivery, "scope-b")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(botBRoute, 4001, 801, Guid.NewGuid()),
                    defaultArgs,
                    "srv-key-bot-b"
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, first.Outcome);
        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, second.Outcome);
        Assert.NotEqual(first.EntryId, second.EntryId);
        Assert.NotEqual(first.Receipt!.OperationId, second.Receipt!.OperationId);
        Assert.Equal(2, backend.ActualTransactionCount);
        Assert.Equal(2, delivery.Messages.Count);
        Assert.Equal(botARoute, delivery.Messages[0].TrustedRoute);
        Assert.Equal(botBRoute, delivery.Messages[1].TrustedRoute);
    }

    [Fact]
    public async Task ExecutePreparedAsync_AmbiguousAliasCollisionAndConflictingKeys_FailsClosed()
    {
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

        var entryA = await CreateCoordinator(actorContext, store, backend, delivery, "scope-a")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 5001, 901, Guid.NewGuid()),
                    defaultArgs,
                    "srv-key-a"
                )
            );
        var entryB = await CreateCoordinator(actorContext, store, backend, delivery, "scope-b")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 5002, 902, Guid.NewGuid()),
                    defaultArgs,
                    "srv-key-b"
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, entryA.Outcome);
        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, entryB.Outcome);

        // Ambiguous collision: UpdateId from A + MessageId from B.
        var collision = await CreateCoordinator(actorContext, store, backend, delivery, "scope-c")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 5001, 902, Guid.NewGuid()),
                    defaultArgs,
                    "srv-key-c"
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.Conflict, collision.Outcome);
        Assert.Null(collision.Receipt);

        // Conflicting key: UpdateId from A + unseen MessageId.
        var conflictingMessage = await CreateCoordinator(
                actorContext,
                store,
                backend,
                delivery,
                "scope-d"
            )
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 5001, 999, Guid.NewGuid()),
                    defaultArgs,
                    "srv-key-d"
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.Conflict, conflictingMessage.Outcome);
        Assert.Null(conflictingMessage.Receipt);

        // Conflicting idempotency key reused on a brand new message.
        var reusedKey = await CreateCoordinator(actorContext, store, backend, delivery, "scope-e")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 5003, 903, Guid.NewGuid()),
                    defaultArgs,
                    "srv-key-a"
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.Conflict, reusedKey.Outcome);
        Assert.Null(reusedKey.Receipt);

        Assert.Equal(2, store.EntryCount);
        Assert.Equal(2, backend.ActualTransactionCount);
        Assert.Equal(2, delivery.Messages.Count);
    }

    [Fact]
    public async Task ExecutePreparedAsync_ConcurrentWorkersWithDifferentProposals_UsesWinnerOnlyAndReturnsBusyToLoser()
    {
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

        var enteredAdapter = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var releaseAdapter = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        backend.EnqueueCustomHandler(
            async (_, commit, ct) =>
            {
                enteredAdapter.TrySetResult();
                await releaseAdapter.Task.WaitAsync(ct);
                return commit();
            }
        );

        var argsA = defaultArgs with { OriginalName = "Winner Malt", Amount = 4m };
        var argsB = defaultArgs with { OriginalName = "Loser Malt", Amount = 9m };
        var corrA = Guid.NewGuid();
        var corrB = Guid.NewGuid();

        using var startBarrier = new Barrier(2);

        var worker1 = Task.Run(async () =>
        {
            startBarrier.SignalAndWait();
            return await CreateCoordinator(actorContext, store, backend, delivery, "worker-1")
                .ExecutePreparedAsync(
                    new InventoryReceiptPrepareRequest(
                        AllowedActor(),
                        new InventoryReceiptIdentity(defaultRoute, 6001, 1001, corrA),
                        argsA,
                        "srv-key-worker-1"
                    )
                );
        });

        var worker2 = Task.Run(async () =>
        {
            startBarrier.SignalAndWait();
            return await CreateCoordinator(actorContext, store, backend, delivery, "worker-2")
                .ExecutePreparedAsync(
                    new InventoryReceiptPrepareRequest(
                        AllowedActor(),
                        new InventoryReceiptIdentity(defaultRoute, 6001, 1001, corrB),
                        argsB,
                        "srv-key-worker-2"
                    )
                );
        });

        await enteredAdapter.Task.WaitAsync(TimeSpan.FromSeconds(5));
        releaseAdapter.TrySetResult();

        var results = await Task.WhenAll(worker1, worker2);

        var completed = Assert.Single(
            results,
            r => r.Outcome == InventoryReceiptRecoveryOutcome.Completed
        );
        var busy = Assert.Single(results, r => r.Outcome == InventoryReceiptRecoveryOutcome.Busy);

        Assert.Equal(completed.EntryId, busy.EntryId);
        Assert.Null(busy.Receipt);
        Assert.Equal(1, backend.ActualTransactionCount);
        var call = Assert.Single(backend.Calls);
        Assert.Single(delivery.Messages);

        var snapshot = store.GetSnapshot(completed.EntryId!.Value);
        Assert.NotNull(snapshot);
        Assert.Equal(snapshot!.IdempotencyKey, call.IdempotencyKey);
        Assert.Equal(snapshot.Arguments, call.Arguments);
        Assert.Equal(snapshot.CorrelationId, completed.CorrelationId);
        Assert.Equal(snapshot.CorrelationId, delivery.Messages[0].CorrelationId);
    }

    [Fact]
    public async Task RecoverAsync_StaleExecutionTokenAfterTakeover_DoesNotOverwriteResultOrDeliver()
    {
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

        var worker1Entered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var releaseWorker1 = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        backend.EnqueueCustomHandler(
            async (_, commit, ct) =>
            {
                worker1Entered.TrySetResult();
                await releaseWorker1.Task.WaitAsync(ct);
                return commit();
            }
        );

        var correlationId = Guid.NewGuid();
        var identity = new InventoryReceiptIdentity(defaultRoute, 7001, 1101, correlationId);

        var worker1Task = CreateCoordinator(actorContext, store, backend, delivery, "worker-1")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    identity,
                    defaultArgs,
                    "srv-key-stale-exec"
                )
            );

        await worker1Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var lookup = await store.TryGetByIdentityAsync(
            ownerUserId,
            new InventoryReceiptRecoveryLookup(defaultRoute, 7001, 1101)
        );
        Assert.Equal(ReceiptJournalLookupStatus.Found, lookup.Status);
        var entryId = lookup.Entry!.EntryId;

        store.ExpireExecutionClaim(entryId);

        var worker2Result = await CreateCoordinator(
                actorContext,
                store,
                backend,
                delivery,
                "worker-2"
            )
            .RecoverAsync(
                new InventoryReceiptRecoveryRequest(
                    AllowedActor(),
                    new InventoryReceiptRecoveryLookup(defaultRoute, 7001, 1101)
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, worker2Result.Outcome);
        Assert.NotNull(worker2Result.Receipt);
        Assert.True(worker2Result.ExecutedInThisCall);
        Assert.True(worker2Result.DeliveredInThisCall);

        releaseWorker1.TrySetResult();
        var worker1Result = await worker1Task;

        Assert.Equal(InventoryReceiptRecoveryOutcome.StaleClaim, worker1Result.Outcome);
        Assert.Null(worker1Result.Receipt);
        Assert.False(worker1Result.DeliveredInThisCall);

        Assert.Equal(1, backend.ActualTransactionCount);
        Assert.Equal(2, backend.Calls.Count);
        Assert.All(backend.Calls, c => Assert.Equal("srv-key-stale-exec", c.IdempotencyKey));
        Assert.Single(delivery.Messages);

        var finalSnapshot = store.GetSnapshot(entryId);
        Assert.Equal(InventoryReceiptExecutionState.Succeeded, finalSnapshot!.ExecutionState);
        Assert.Equal(InventoryReceiptDeliveryState.Delivered, finalSnapshot.DeliveryState);
        Assert.Equal(worker2Result.Receipt!.OperationId, finalSnapshot.ReceiptResult!.OperationId);
    }

    [Fact]
    public async Task RecoverAsync_StaleDeliveryTokenAfterTakeover_DoesNotOverwriteCompletedDelivery()
    {
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

        var delivery1Entered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var releaseDelivery1 = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        delivery.EnqueueHandler(
            async (_, ct) =>
            {
                delivery1Entered.TrySetResult();
                await releaseDelivery1.Task.WaitAsync(ct);
                return InventoryReceiptDeliveryAttemptResult.Failed("timeout");
            }
        );

        var identity = new InventoryReceiptIdentity(defaultRoute, 7101, 1151, Guid.NewGuid());
        var worker1Task = CreateCoordinator(actorContext, store, backend, delivery, "worker-1")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    identity,
                    defaultArgs,
                    "srv-key-stale-delivery"
                )
            );

        await delivery1Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var lookup = await store.TryGetByIdentityAsync(
            ownerUserId,
            new InventoryReceiptRecoveryLookup(defaultRoute, 7101, 1151)
        );
        var entryId = lookup.Entry!.EntryId;
        store.ExpireDeliveryClaim(entryId);

        var worker2Result = await CreateCoordinator(
                actorContext,
                store,
                backend,
                delivery,
                "worker-2"
            )
            .RecoverAsync(
                new InventoryReceiptRecoveryRequest(
                    AllowedActor(),
                    new InventoryReceiptRecoveryLookup(defaultRoute, 7101, 1151)
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, worker2Result.Outcome);
        Assert.False(worker2Result.ExecutedInThisCall);
        Assert.True(worker2Result.DeliveredInThisCall);

        releaseDelivery1.TrySetResult();
        var worker1Result = await worker1Task;

        Assert.Equal(InventoryReceiptRecoveryOutcome.StaleClaim, worker1Result.Outcome);
        Assert.Equal(1, backend.ActualTransactionCount);
        Assert.Single(backend.Calls);

        var finalSnapshot = store.GetSnapshot(entryId);
        Assert.Equal(InventoryReceiptDeliveryState.Delivered, finalSnapshot!.DeliveryState);
    }

    [Fact]
    public async Task RecoverAsync_AfterCommitOutcomeUnknownWhenCommitted_ReplaysSameKeyWithOriginalIdAndWasReplayedTrue()
    {
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

        backend.EnqueueMode(SimulatedReceiptScriptMode.CommitThenThrowUnknown);

        var correlationId = Guid.NewGuid();
        var first = await CreateCoordinator(actorContext, store, backend, delivery, "scope-1")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 8001, 1201, correlationId),
                    defaultArgs,
                    "srv-key-unknown-commit"
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.CommitOutcomeUnknown, first.Outcome);
        Assert.Null(first.Receipt);
        Assert.False(first.DeliveredInThisCall);
        Assert.Empty(delivery.Messages);
        Assert.Equal(1, backend.ActualTransactionCount);

        // Fresh scope explicit recovery without new proposal or model.
        var recovered = await CreateCoordinator(actorContext, store, backend, delivery, "scope-2")
            .RecoverAsync(
                new InventoryReceiptRecoveryRequest(
                    AllowedActor(),
                    new InventoryReceiptRecoveryLookup(defaultRoute, 8001, 1201)
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, recovered.Outcome);
        Assert.Equal(first.EntryId, recovered.EntryId);
        Assert.Equal(correlationId, recovered.CorrelationId);
        Assert.NotNull(recovered.Receipt);
        Assert.True(recovered.Receipt!.WasReplayed);
        Assert.True(recovered.ExecutedInThisCall);
        Assert.True(recovered.DeliveredInThisCall);

        Assert.Equal(1, backend.ActualTransactionCount);
        Assert.Equal(2, backend.Calls.Count);
        Assert.Equal("scope-1", backend.Calls[0].ScopeId);
        Assert.Equal("scope-2", backend.Calls[1].ScopeId);
        Assert.Equal("srv-key-unknown-commit", backend.Calls[0].IdempotencyKey);
        Assert.Equal("srv-key-unknown-commit", backend.Calls[1].IdempotencyKey);
        Assert.Equal(defaultArgs, backend.Calls[1].Arguments);

        var delivered = Assert.Single(delivery.Messages);
        Assert.Equal(recovered.Receipt.OperationId, delivered.Receipt.OperationId);
        Assert.True(delivered.Receipt.WasReplayed);
    }

    [Fact]
    public async Task RecoverAsync_AfterCommitOutcomeUnknownWhenRolledBack_RetriesSameKeyWithWasReplayedFalse()
    {
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

        backend.EnqueueMode(SimulatedReceiptScriptMode.RollbackThenThrowUnknown);

        var first = await CreateCoordinator(actorContext, store, backend, delivery, "scope-1")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 8101, 1251, Guid.NewGuid()),
                    defaultArgs,
                    "srv-key-unknown-rollback"
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.CommitOutcomeUnknown, first.Outcome);
        Assert.Null(first.Receipt);
        Assert.Empty(delivery.Messages);
        Assert.Equal(0, backend.ActualTransactionCount);

        var recovered = await CreateCoordinator(actorContext, store, backend, delivery, "scope-2")
            .RecoverAsync(
                new InventoryReceiptRecoveryRequest(
                    AllowedActor(),
                    new InventoryReceiptRecoveryLookup(defaultRoute, 8101, 1251)
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, recovered.Outcome);
        Assert.NotNull(recovered.Receipt);
        Assert.False(recovered.Receipt!.WasReplayed);
        Assert.True(recovered.ExecutedInThisCall);
        Assert.True(recovered.DeliveredInThisCall);

        Assert.Equal(1, backend.ActualTransactionCount);
        Assert.Equal(2, backend.Calls.Count);
        Assert.Equal("srv-key-unknown-rollback", backend.Calls[0].IdempotencyKey);
        Assert.Equal("srv-key-unknown-rollback", backend.Calls[1].IdempotencyKey);
        Assert.Single(delivery.Messages);
    }

    [Fact]
    public async Task RecoverAsync_FailureAfterDomainCommitBeforeSave_DoesNotDeliverAndReplaysOnFreshRecovery()
    {
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

        store.FailNextSaveExecutionSuccess(
            new InvalidOperationException("SECRET_DB_CONN_STRING_DO_NOT_LEAK")
        );

        var first = await CreateCoordinator(actorContext, store, backend, delivery, "scope-1")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 9001, 1301, Guid.NewGuid()),
                    defaultArgs,
                    "srv-key-save-fail"
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed, first.Outcome);
        Assert.Null(first.Receipt);
        Assert.False(first.DeliveredInThisCall);
        Assert.Empty(delivery.Messages);
        Assert.Equal(1, backend.ActualTransactionCount);

        store.ExpireExecutionClaim(first.EntryId!.Value);

        var recovered = await CreateCoordinator(actorContext, store, backend, delivery, "scope-2")
            .RecoverAsync(
                new InventoryReceiptRecoveryRequest(
                    AllowedActor(),
                    new InventoryReceiptRecoveryLookup(defaultRoute, 9001, 1301)
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, recovered.Outcome);
        Assert.NotNull(recovered.Receipt);
        Assert.True(recovered.Receipt!.WasReplayed);
        Assert.True(recovered.ExecutedInThisCall);
        Assert.True(recovered.DeliveredInThisCall);
        Assert.Equal(1, backend.ActualTransactionCount);
        Assert.Equal(2, backend.Calls.Count);
        Assert.All(backend.Calls, c => Assert.Equal("srv-key-save-fail", c.IdempotencyKey));
        var delivered = Assert.Single(delivery.Messages);
        Assert.Equal(recovered.Receipt.OperationId, delivered.Receipt.OperationId);
    }

    [Fact]
    public async Task RecoverAsync_DeliveryFailureThenFreshRetry_DoesNotReexecuteAdapterAndDoesNotLeakExceptionBody()
    {
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

        delivery.EnqueueHandler(
            (_, _) => throw new InvalidOperationException("SENSITIVE_BOT_TOKEN_99999")
        );

        var first = await CreateCoordinator(actorContext, store, backend, delivery, "scope-1")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 10001, 1401, Guid.NewGuid()),
                    defaultArgs,
                    "srv-key-delivery-retry"
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.DeliveryFailed, first.Outcome);
        Assert.NotNull(first.Receipt);
        Assert.True(first.ExecutedInThisCall);
        Assert.False(first.DeliveredInThisCall);
        Assert.Equal(1, backend.ActualTransactionCount);
        Assert.Single(backend.Calls);
        Assert.Single(delivery.Messages);

        var failureCode = store.GetLastDeliveryFailureCode(first.EntryId!.Value);
        Assert.NotNull(failureCode);
        Assert.DoesNotContain("SENSITIVE_BOT_TOKEN_99999", failureCode, StringComparison.Ordinal);

        // Retry delivery in fresh scope: must NOT call adapter again!
        var retried = await CreateCoordinator(actorContext, store, backend, delivery, "scope-2")
            .RecoverAsync(
                new InventoryReceiptRecoveryRequest(
                    AllowedActor(),
                    new InventoryReceiptRecoveryLookup(defaultRoute, 10001, 1401)
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, retried.Outcome);
        Assert.Equal(first.Receipt!.OperationId, retried.Receipt!.OperationId);
        Assert.False(retried.ExecutedInThisCall);
        Assert.True(retried.DeliveredInThisCall);
        Assert.False(retried.DeliveryAlreadyCompleted);

        Assert.Equal(1, backend.ActualTransactionCount);
        Assert.Single(backend.Calls);
        Assert.Equal(2, delivery.Messages.Count);
        Assert.Equal(defaultRoute, delivery.Messages[1].TrustedRoute);

        // Subsequent duplicate/recovery does not resend completed delivery.
        var afterCompleted = await CreateCoordinator(
                actorContext,
                store,
                backend,
                delivery,
                "scope-3"
            )
            .RecoverAsync(
                new InventoryReceiptRecoveryRequest(
                    AllowedActor(),
                    new InventoryReceiptRecoveryLookup(defaultRoute, 10001, 1401)
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, afterCompleted.Outcome);
        Assert.False(afterCompleted.ExecutedInThisCall);
        Assert.False(afterCompleted.DeliveredInThisCall);
        Assert.True(afterCompleted.DeliveryAlreadyCompleted);
        Assert.Single(backend.Calls);
        Assert.Equal(2, delivery.Messages.Count);
    }

    [Fact]
    public async Task ExecutePreparedAsync_TypedConflictFailure_IsNotSuccessDoesNotRotateKeyAndDoesNotDeliver()
    {
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

        backend.EnqueueMode(SimulatedReceiptScriptMode.ReturnConflict);

        var first = await CreateCoordinator(actorContext, store, backend, delivery, "scope-1")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 11001, 1501, Guid.NewGuid()),
                    defaultArgs,
                    "srv-key-conflict"
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.ExecutionFailed, first.Outcome);
        Assert.Null(first.Receipt);
        Assert.Equal(CommandFailureKind.Conflict, first.CommandError?.Kind);
        Assert.Empty(delivery.Messages);

        // Recovery returns saved typed failure without rotating key or re-invoking adapter.
        var recovered = await CreateCoordinator(actorContext, store, backend, delivery, "scope-2")
            .RecoverAsync(
                new InventoryReceiptRecoveryRequest(
                    AllowedActor(),
                    new InventoryReceiptRecoveryLookup(defaultRoute, 11001, 1501)
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.ExecutionFailed, recovered.Outcome);
        Assert.Null(recovered.Receipt);
        Assert.Equal(CommandFailureKind.Conflict, recovered.CommandError?.Kind);
        Assert.Single(backend.Calls);
        Assert.Equal("srv-key-conflict", backend.Calls[0].IdempotencyKey);
        Assert.Empty(delivery.Messages);
    }

    [Fact]
    public async Task ExecutePreparedAsync_AndRecoverAsync_AccessRevokedOwnerOrChatChanged_FailsClosedWithNoExposureOrChanges()
    {
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();

        // 1. Pre-preparation denials: unauthenticated, disallowed, inactive, no mutation rights, actor mismatch.
        var unauthContext = new MutableTestActorContext(Guid.Empty, canMutateDomain: true);
        var unauth = await CreateCoordinator(unauthContext, store, backend, delivery)
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 12001, 1601, Guid.NewGuid()),
                    defaultArgs,
                    "srv-key-unauth"
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.AuthenticationRequired, unauth.Outcome);

        var readOnlyContext = new MutableTestActorContext(ownerUserId, canMutateDomain: false);
        var readOnly = await CreateCoordinator(readOnlyContext, store, backend, delivery)
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 12002, 1602, Guid.NewGuid()),
                    defaultArgs,
                    "srv-key-readonly"
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.PermissionDenied, readOnly.Outcome);

        var validContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
        var disallowed = await CreateCoordinator(validContext, store, backend, delivery)
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    new InventoryReceiptActor(ownerUserId, IsAllowed: false, IsActive: true),
                    new InventoryReceiptIdentity(defaultRoute, 12003, 1603, Guid.NewGuid()),
                    defaultArgs,
                    "srv-key-disallowed"
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.PermissionDenied, disallowed.Outcome);

        Assert.Equal(0, store.EntryCount);
        Assert.Empty(backend.Calls);
        Assert.Empty(delivery.Messages);

        // 2. Prepare and execute with delivery failure so there is a saved receipt waiting for delivery.
        delivery.EnqueueHandler(
            (_, _) => Task.FromResult(InventoryReceiptDeliveryAttemptResult.Failed("network_down"))
        );
        var prepared = await CreateCoordinator(validContext, store, backend, delivery, "scope-1")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 12010, 1610, Guid.NewGuid()),
                    defaultArgs,
                    "srv-key-access-check"
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.DeliveryFailed, prepared.Outcome);
        Assert.Single(delivery.Messages);

        // 3. Access revoked before recovery/delivery: must not expose receipt or deliver.
        var revoked = await CreateCoordinator(validContext, store, backend, delivery, "scope-2")
            .RecoverAsync(
                new InventoryReceiptRecoveryRequest(
                    new InventoryReceiptActor(ownerUserId, IsAllowed: false, IsActive: true),
                    new InventoryReceiptRecoveryLookup(defaultRoute, 12010, 1610)
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.PermissionDenied, revoked.Outcome);
        Assert.Null(revoked.Receipt);

        // 4. Owner changed: must not expose receipt or deliver.
        var otherActorContext = new MutableTestActorContext(otherUserId, canMutateDomain: true);
        var wrongOwner = await CreateCoordinator(
                otherActorContext,
                store,
                backend,
                delivery,
                "scope-3"
            )
            .RecoverAsync(
                new InventoryReceiptRecoveryRequest(
                    AllowedActor(otherUserId),
                    new InventoryReceiptRecoveryLookup(defaultRoute, 12010, 1610)
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.PermissionDenied, wrongOwner.Outcome);
        Assert.Null(wrongOwner.Receipt);

        // 5. Chat changed (replacement address): must not expose receipt or deliver to new chat.
        var replacementChatRoute = defaultRoute with
        {
            ChatKey = "chat-attacker",
        };
        var wrongChat = await CreateCoordinator(validContext, store, backend, delivery, "scope-4")
            .RecoverAsync(
                new InventoryReceiptRecoveryRequest(
                    AllowedActor(),
                    new InventoryReceiptRecoveryLookup(replacementChatRoute, 12010, 1610)
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.PermissionDenied, wrongChat.Outcome);
        Assert.Null(wrongChat.Receipt);

        // 6. Thread changed: must not expose receipt or deliver.
        var replacementThreadRoute = defaultRoute with
        {
            ThreadKey = "thread-other",
        };
        var wrongThread = await CreateCoordinator(validContext, store, backend, delivery, "scope-5")
            .RecoverAsync(
                new InventoryReceiptRecoveryRequest(
                    AllowedActor(),
                    new InventoryReceiptRecoveryLookup(replacementThreadRoute, 12010, 1610)
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.PermissionDenied, wrongThread.Outcome);
        Assert.Null(wrongThread.Receipt);

        // Confirm no additional adapter or delivery calls occurred during all denials.
        Assert.Single(backend.Calls);
        Assert.Single(delivery.Messages);
    }

    [Fact]
    public async Task ExecutePreparedAsync_AndRecoverAsync_PreCancelledToken_ThrowsBeforeAnyPortCall()
    {
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
        var coordinator = CreateCoordinator(actorContext, store, backend, delivery);

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            coordinator.ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 13001, 1701, Guid.NewGuid()),
                    defaultArgs,
                    "srv-key-cancel"
                ),
                cts.Token
            )
        );

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            coordinator.RecoverAsync(
                new InventoryReceiptRecoveryRequest(
                    AllowedActor(),
                    new InventoryReceiptRecoveryLookup(defaultRoute, 13001, 1701)
                ),
                cts.Token
            )
        );

        Assert.Equal(0, store.PrepareCallCount);
        Assert.Equal(0, store.LookupCallCount);
        Assert.Empty(backend.Calls);
        Assert.Empty(delivery.Messages);
    }

    [Fact]
    public async Task ReceiptRecoveryToolAdapter_OfflineBoundaryWrapper_RoutesTypedReceiptToCoordinator()
    {
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
        var coordinator = CreateCoordinator(actorContext, store, backend, delivery, "scope-wrap");

        var identity = new InventoryReceiptIdentity(defaultRoute, 14001, 1801, Guid.NewGuid());
        IInventoryToolAdapter wrappedAdapter = new ReceiptRecoveryToolAdapter(
            coordinator,
            AllowedActor(),
            identity
        );

        var commandResult = await wrappedAdapter.RecordReceiptAsync(defaultArgs, "srv-key-wrapped");

        Assert.True(commandResult.IsSuccess);
        Assert.NotNull(commandResult.Value);
        Assert.Equal(1, backend.ActualTransactionCount);
        var call = Assert.Single(backend.Calls);
        Assert.Equal("srv-key-wrapped", call.IdempotencyKey);
        Assert.Equal(defaultArgs, call.Arguments);
        var delivered = Assert.Single(delivery.Messages);
        Assert.Equal(defaultRoute, delivered.TrustedRoute);
        Assert.Equal(commandResult.Value!.OperationId, delivered.Receipt.OperationId);
    }

    [Theory]
    [InlineData(ReceiptMutationStatus.NotFound)]
    [InlineData(ReceiptMutationStatus.InvalidState)]
    public async Task ExecutePreparedAsync_NonUpdatedSaveDeliverySucceeded_FailsClosedWithResultPersistenceFailed(
        ReceiptMutationStatus rejectedStatus
    )
    {
        var innerStore = new InMemoryInventoryReceiptRecoveryStore();
        var store = new FaultInjectingReceiptRecoveryStore(innerStore)
        {
            OverrideSaveDeliverySucceeded = (_, _, _) =>
                Task.FromResult(new ReceiptMutationResult(rejectedStatus)),
        };
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
        var coordinator = new InventoryReceiptRecoveryCoordinator(
            actorContext,
            store,
            new ScopedRecordingInventoryToolAdapter("scope-1", actorContext, backend),
            delivery
        );

        var result = await coordinator.ExecutePreparedAsync(
            new InventoryReceiptPrepareRequest(
                AllowedActor(),
                new InventoryReceiptIdentity(defaultRoute, 15001, 1901, Guid.NewGuid()),
                defaultArgs,
                "srv-key-save-deliv-ok-reject"
            )
        );

        Assert.Equal(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed, result.Outcome);
        Assert.Null(result.Receipt);
        Assert.False(result.DeliveredInThisCall);
        Assert.False(result.DeliveryAlreadyCompleted);
    }

    [Theory]
    [InlineData(ReceiptMutationStatus.NotFound)]
    [InlineData(ReceiptMutationStatus.InvalidState)]
    public async Task ExecutePreparedAsync_NonUpdatedSaveDeliveryFailed_DoesNotPretendFailureIsRecorded(
        ReceiptMutationStatus rejectedStatus
    )
    {
        var innerStore = new InMemoryInventoryReceiptRecoveryStore();
        var store = new FaultInjectingReceiptRecoveryStore(innerStore)
        {
            OverrideSaveDeliveryFailed = (_, _, _, _) =>
                Task.FromResult(new ReceiptMutationResult(rejectedStatus)),
        };
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        delivery.EnqueueHandler(
            (_, _) => Task.FromResult(InventoryReceiptDeliveryAttemptResult.Failed("temporary"))
        );
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
        var coordinator = new InventoryReceiptRecoveryCoordinator(
            actorContext,
            store,
            new ScopedRecordingInventoryToolAdapter("scope-1", actorContext, backend),
            delivery
        );

        var result = await coordinator.ExecutePreparedAsync(
            new InventoryReceiptPrepareRequest(
                AllowedActor(),
                new InventoryReceiptIdentity(defaultRoute, 15002, 1902, Guid.NewGuid()),
                defaultArgs,
                "srv-key-save-deliv-fail-reject"
            )
        );

        Assert.Equal(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed, result.Outcome);
        Assert.Null(result.Receipt);
        Assert.False(result.DeliveredInThisCall);
        Assert.False(result.DeliveryAlreadyCompleted);
    }

    [Theory]
    [InlineData(ReceiptMutationStatus.NotFound)]
    [InlineData(ReceiptMutationStatus.InvalidState)]
    public async Task ExecutePreparedAsync_NonUpdatedSaveExecutionFailure_FailsClosedWithResultPersistenceFailed(
        ReceiptMutationStatus rejectedStatus
    )
    {
        var innerStore = new InMemoryInventoryReceiptRecoveryStore();
        var store = new FaultInjectingReceiptRecoveryStore(innerStore)
        {
            OverrideSaveExecutionFailure = (_, _, _, _) =>
                Task.FromResult(new ReceiptMutationResult(rejectedStatus)),
        };
        var backend = new SimulatedInventoryReceiptBackend();
        backend.EnqueueMode(SimulatedReceiptScriptMode.ReturnConflict);
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
        var coordinator = new InventoryReceiptRecoveryCoordinator(
            actorContext,
            store,
            new ScopedRecordingInventoryToolAdapter("scope-1", actorContext, backend),
            delivery
        );

        var result = await coordinator.ExecutePreparedAsync(
            new InventoryReceiptPrepareRequest(
                AllowedActor(),
                new InventoryReceiptIdentity(defaultRoute, 15003, 1903, Guid.NewGuid()),
                defaultArgs,
                "srv-key-save-exec-fail-reject"
            )
        );

        Assert.Equal(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed, result.Outcome);
        Assert.Null(result.Receipt);
        Assert.Null(result.CommandError);
        Assert.False(result.ExecutedInThisCall);
        Assert.Empty(delivery.Messages);
    }

    [Theory]
    [InlineData(ReceiptMutationStatus.NotFound)]
    [InlineData(ReceiptMutationStatus.InvalidState)]
    public async Task ExecutePreparedAsync_NonUpdatedSaveCommitOutcomeUnknown_PreservesUnknownSemantics(
        ReceiptMutationStatus rejectedStatus
    )
    {
        var innerStore = new InMemoryInventoryReceiptRecoveryStore();
        var store = new FaultInjectingReceiptRecoveryStore(innerStore)
        {
            OverrideSaveCommitOutcomeUnknown = (_, _, _) =>
                Task.FromResult(new ReceiptMutationResult(rejectedStatus)),
        };
        var backend = new SimulatedInventoryReceiptBackend();
        backend.EnqueueMode(SimulatedReceiptScriptMode.CommitThenThrowUnknown);
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
        var coordinator = new InventoryReceiptRecoveryCoordinator(
            actorContext,
            store,
            new ScopedRecordingInventoryToolAdapter("scope-1", actorContext, backend),
            delivery
        );

        var result = await coordinator.ExecutePreparedAsync(
            new InventoryReceiptPrepareRequest(
                AllowedActor(),
                new InventoryReceiptIdentity(defaultRoute, 15004, 1904, Guid.NewGuid()),
                defaultArgs,
                "srv-key-save-unknown-reject"
            )
        );

        Assert.Equal(InventoryReceiptRecoveryOutcome.CommitOutcomeUnknown, result.Outcome);
        Assert.Null(result.Receipt);
        Assert.Null(result.CommandError);
        Assert.Empty(delivery.Messages);
    }

    [Fact]
    public async Task ExecutePreparedAsync_SaveCommitOutcomeUnknownThrows_PreservesUnknownSemantics()
    {
        var innerStore = new InMemoryInventoryReceiptRecoveryStore();
        var store = new FaultInjectingReceiptRecoveryStore(innerStore)
        {
            OverrideSaveCommitOutcomeUnknown = (_, _, _) =>
                throw new InvalidOperationException("SECRET_STORE_ERROR_DO_NOT_LEAK"),
        };
        var backend = new SimulatedInventoryReceiptBackend();
        backend.EnqueueMode(SimulatedReceiptScriptMode.CommitThenThrowUnknown);
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
        var coordinator = new InventoryReceiptRecoveryCoordinator(
            actorContext,
            store,
            new ScopedRecordingInventoryToolAdapter("scope-1", actorContext, backend),
            delivery
        );

        var result = await coordinator.ExecutePreparedAsync(
            new InventoryReceiptPrepareRequest(
                AllowedActor(),
                new InventoryReceiptIdentity(defaultRoute, 15005, 1905, Guid.NewGuid()),
                defaultArgs,
                "srv-key-save-unknown-throw"
            )
        );

        Assert.Equal(InventoryReceiptRecoveryOutcome.CommitOutcomeUnknown, result.Outcome);
        Assert.Null(result.Receipt);
        Assert.Empty(delivery.Messages);
    }

    [Fact]
    public async Task ExecutePreparedAsync_DeliveryAttemptArbitraryFailureCode_PersistsSafeFixedCodeOnly()
    {
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

        const string unsafeFailureBody =
            "Bearer FAKE_BOT_TOKEN_123456: upstream 502 raw error body";
        delivery.EnqueueHandler(
            (_, _) =>
                Task.FromResult(InventoryReceiptDeliveryAttemptResult.Failed(unsafeFailureBody))
        );

        var result = await CreateCoordinator(actorContext, store, backend, delivery, "scope-1")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 15101, 1911, Guid.NewGuid()),
                    defaultArgs,
                    "srv-key-unsafe-failure-code"
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.DeliveryFailed, result.Outcome);
        var persistedCode = store.GetLastDeliveryFailureCode(result.EntryId!.Value);
        Assert.Equal("delivery_failed", persistedCode);
        Assert.DoesNotContain("FAKE_BOT_TOKEN_123456", persistedCode!, StringComparison.Ordinal);
        Assert.DoesNotContain("upstream 502", persistedCode!, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(" bot-main", "chat-100", "thread-7")]
    [InlineData("bot-main ", "chat-100", "thread-7")]
    [InlineData("bot-main", " chat-100", "thread-7")]
    [InlineData("bot-main", "chat-100 ", "thread-7")]
    [InlineData("bot-main", "chat-100", " thread-7")]
    [InlineData("bot-main", "chat-100", "thread-7 ")]
    public async Task ExecutePreparedAsync_AndRecoverAsync_NonCanonicalWhitespacePaddedRoute_RejectedAsInvalidRequest(
        string botKey,
        string chatKey,
        string threadKey
    )
    {
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

        // Seed canonical entry first to verify padded route is never merged with it.
        var canonical = await CreateCoordinator(actorContext, store, backend, delivery, "scope-1")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 15201, 1921, Guid.NewGuid()),
                    defaultArgs,
                    "srv-key-canonical-route"
                )
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, canonical.Outcome);

        var paddedRoute = new InventoryReceiptRoute(botKey, chatKey, threadKey);
        var preparePadded = await CreateCoordinator(
                actorContext,
                store,
                backend,
                delivery,
                "scope-2"
            )
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(paddedRoute, 15201, 1921, Guid.NewGuid()),
                    defaultArgs,
                    "srv-key-padded-route"
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.InvalidRequest, preparePadded.Outcome);
        Assert.Null(preparePadded.Receipt);

        var recoverPadded = await CreateCoordinator(
                actorContext,
                store,
                backend,
                delivery,
                "scope-3"
            )
            .RecoverAsync(
                new InventoryReceiptRecoveryRequest(
                    AllowedActor(),
                    new InventoryReceiptRecoveryLookup(paddedRoute, 15201, 1921)
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.InvalidRequest, recoverPadded.Outcome);
        Assert.Null(recoverPadded.Receipt);

        Assert.Equal(1, store.PrepareCallCount);
        Assert.Equal(0, store.LookupCallCount);
        Assert.Single(backend.Calls);
        Assert.Single(delivery.Messages);
    }

    [Fact]
    public async Task ExecutePreparedAsync_DuplicateAfterCommitOutcomeUnknown_DoesNotRetryUntilExplicitRecoverAsync()
    {
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

        backend.EnqueueMode(SimulatedReceiptScriptMode.CommitThenThrowUnknown);

        var correlationId = Guid.NewGuid();
        var first = await CreateCoordinator(actorContext, store, backend, delivery, "scope-1")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 15301, 1931, correlationId),
                    defaultArgs,
                    "srv-key-dup-unknown"
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.CommitOutcomeUnknown, first.Outcome);
        Assert.Null(first.Receipt);
        Assert.Single(backend.Calls);
        Assert.Empty(delivery.Messages);

        // Duplicate ExecutePreparedAsync with a new proposal & key must NOT retry unknown action.
        var duplicate = await CreateCoordinator(actorContext, store, backend, delivery, "scope-2")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 15301, 1931, Guid.NewGuid()),
                    defaultArgs with
                    {
                        OriginalName = "New Proposal Malt",
                        Amount = 42m,
                    },
                    "srv-key-dup-unknown-new"
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.CommitOutcomeUnknown, duplicate.Outcome);
        Assert.Equal(first.EntryId, duplicate.EntryId);
        Assert.Equal(correlationId, duplicate.CorrelationId);
        Assert.Null(duplicate.Receipt);
        Assert.False(duplicate.ExecutedInThisCall);
        Assert.False(duplicate.DeliveredInThisCall);
        Assert.Single(backend.Calls);
        Assert.Empty(delivery.Messages);

        // Explicit RecoverAsync in fresh scope retries the ORIGINAL winning key and succeeds.
        var recovered = await CreateCoordinator(actorContext, store, backend, delivery, "scope-3")
            .RecoverAsync(
                new InventoryReceiptRecoveryRequest(
                    AllowedActor(),
                    new InventoryReceiptRecoveryLookup(defaultRoute, 15301, 1931)
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, recovered.Outcome);
        Assert.NotNull(recovered.Receipt);
        Assert.True(recovered.Receipt!.WasReplayed);
        Assert.Equal(1, backend.ActualTransactionCount);
        Assert.Equal(2, backend.Calls.Count);
        Assert.Equal("srv-key-dup-unknown", backend.Calls[1].IdempotencyKey);
        Assert.Equal(defaultArgs, backend.Calls[1].Arguments);
        Assert.Single(delivery.Messages);
    }

    [Fact]
    public async Task ExecutePreparedAsync_DuplicateAfterLostExecutionLease_DoesNotRetryUntilExplicitRecoverAsync()
    {
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

        store.FailNextSaveExecutionSuccess(
            new InvalidOperationException("simulated save failure after commit")
        );

        var correlationId = Guid.NewGuid();
        var first = await CreateCoordinator(actorContext, store, backend, delivery, "scope-1")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 15302, 1932, correlationId),
                    defaultArgs,
                    "srv-key-lost-lease"
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed, first.Outcome);
        Assert.Null(first.Receipt);
        Assert.Equal(1, backend.ActualTransactionCount);
        Assert.Single(backend.Calls);

        // Execution lease expires after possible commit.
        store.ExpireExecutionClaim(first.EntryId!.Value);

        // Duplicate ExecutePreparedAsync with a new proposal & key must NOT take over or retry.
        var duplicate = await CreateCoordinator(actorContext, store, backend, delivery, "scope-2")
            .ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 15302, 1932, Guid.NewGuid()),
                    defaultArgs with
                    {
                        OriginalName = "Competing Proposal",
                        Amount = 77m,
                    },
                    "srv-key-lost-lease-new"
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.CommitOutcomeUnknown, duplicate.Outcome);
        Assert.Equal(first.EntryId, duplicate.EntryId);
        Assert.Equal(correlationId, duplicate.CorrelationId);
        Assert.Null(duplicate.Receipt);
        Assert.False(duplicate.ExecutedInThisCall);
        Assert.Single(backend.Calls);
        Assert.Empty(delivery.Messages);

        // Explicit RecoverAsync in fresh scope takes over and replays the SAME key.
        var recovered = await CreateCoordinator(actorContext, store, backend, delivery, "scope-3")
            .RecoverAsync(
                new InventoryReceiptRecoveryRequest(
                    AllowedActor(),
                    new InventoryReceiptRecoveryLookup(defaultRoute, 15302, 1932)
                )
            );

        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, recovered.Outcome);
        Assert.NotNull(recovered.Receipt);
        Assert.True(recovered.Receipt!.WasReplayed);
        Assert.Equal(1, backend.ActualTransactionCount);
        Assert.Equal(2, backend.Calls.Count);
        Assert.Equal("srv-key-lost-lease", backend.Calls[1].IdempotencyKey);
        Assert.Equal(defaultArgs, backend.Calls[1].Arguments);
        Assert.Single(delivery.Messages);
    }

    [Fact]
    public async Task ExecutePreparedAsync_MalformedExecutionClaim_FailsClosedWithNoSideEffects()
    {
        var cases = new Func<PreparedInventoryReceiptRecord, ReceiptClaimResult>[]
        {
            // Non-positive fencing token (0).
            entry => new ReceiptClaimResult(ReceiptClaimStatus.Claimed, 0, entry),
            // Negative fencing token.
            entry => new ReceiptClaimResult(ReceiptClaimStatus.Claimed, -5, entry),
            // Null claimed entry (must not fall back to unclaimed entry).
            _ => new ReceiptClaimResult(ReceiptClaimStatus.Claimed, 10, null),
            // Mismatched EntryId.
            entry => new ReceiptClaimResult(
                ReceiptClaimStatus.Claimed,
                10,
                entry with
                {
                    EntryId = Guid.NewGuid(),
                }
            ),
        };

        for (var i = 0; i < cases.Length; i++)
        {
            var innerStore = new InMemoryInventoryReceiptRecoveryStore();
            var claimFactory = cases[i];
            var store = new FaultInjectingReceiptRecoveryStore(innerStore)
            {
                OverrideTryClaimExecution = (entryId, _, _) =>
                {
                    var snapshot = innerStore.GetSnapshot(entryId)!;
                    return Task.FromResult(claimFactory(snapshot));
                },
            };
            var backend = new SimulatedInventoryReceiptBackend();
            var delivery = new RecordingInventoryReceiptDeliveryPort();
            var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
            var coordinator = new InventoryReceiptRecoveryCoordinator(
                actorContext,
                store,
                new ScopedRecordingInventoryToolAdapter($"scope-exec-{i}", actorContext, backend),
                delivery
            );

            var result = await coordinator.ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 15400 + i, 1940 + i, Guid.NewGuid()),
                    defaultArgs,
                    $"srv-key-malformed-exec-{i}"
                )
            );

            Assert.Equal(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed, result.Outcome);
            Assert.Null(result.Receipt);
            Assert.Empty(backend.Calls);
            Assert.Empty(delivery.Messages);
        }
    }

    [Fact]
    public async Task ExecutePreparedAsync_MalformedDeliveryClaim_FailsClosedWithNoDelivery()
    {
        var cases = new Func<PreparedInventoryReceiptRecord, ReceiptClaimResult>[]
        {
            // Non-positive fencing token (0).
            entry => new ReceiptClaimResult(ReceiptClaimStatus.Claimed, 0, entry),
            // Negative fencing token.
            entry => new ReceiptClaimResult(ReceiptClaimStatus.Claimed, -3, entry),
            // Null claimed entry (must not fall back to unclaimed entry).
            _ => new ReceiptClaimResult(ReceiptClaimStatus.Claimed, 10, null),
            // Mismatched EntryId.
            entry => new ReceiptClaimResult(
                ReceiptClaimStatus.Claimed,
                10,
                entry with
                {
                    EntryId = Guid.NewGuid(),
                }
            ),
            // Claimed entry missing ReceiptResult.
            entry => new ReceiptClaimResult(
                ReceiptClaimStatus.Claimed,
                10,
                entry with
                {
                    ReceiptResult = null,
                }
            ),
        };

        for (var i = 0; i < cases.Length; i++)
        {
            var innerStore = new InMemoryInventoryReceiptRecoveryStore();
            var claimFactory = cases[i];
            var store = new FaultInjectingReceiptRecoveryStore(innerStore)
            {
                OverrideTryClaimDelivery = (entryId, _) =>
                {
                    var snapshot = innerStore.GetSnapshot(entryId)!;
                    return Task.FromResult(claimFactory(snapshot));
                },
            };
            var backend = new SimulatedInventoryReceiptBackend();
            var delivery = new RecordingInventoryReceiptDeliveryPort();
            var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
            var coordinator = new InventoryReceiptRecoveryCoordinator(
                actorContext,
                store,
                new ScopedRecordingInventoryToolAdapter($"scope-deliv-{i}", actorContext, backend),
                delivery
            );

            var result = await coordinator.ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 15500 + i, 1950 + i, Guid.NewGuid()),
                    defaultArgs,
                    $"srv-key-malformed-deliv-{i}"
                )
            );

            Assert.Equal(InventoryReceiptRecoveryOutcome.ResultPersistenceFailed, result.Outcome);
            Assert.Null(result.Receipt);
            Assert.False(result.DeliveredInThisCall);
            Assert.Empty(delivery.Messages);
        }
    }

    [Fact]
    public async Task ExecutePreparedAsync_ClaimedEntryOwnerOrRouteMismatch_FailsClosedWithPermissionDeniedAndNoDisclosure()
    {
        var mismatchCases = new Func<
            PreparedInventoryReceiptRecord,
            PreparedInventoryReceiptRecord
        >[]
        {
            entry => entry with { OwnerUserId = otherUserId },
            entry => entry with { TrustedRoute = defaultRoute with { ChatKey = "chat-hijacked" } },
        };

        for (var i = 0; i < mismatchCases.Length; i++)
        {
            var mutate = mismatchCases[i];

            // Execution claim mismatch: no adapter call, no disclosure.
            var innerExec = new InMemoryInventoryReceiptRecoveryStore();
            var execStore = new FaultInjectingReceiptRecoveryStore(innerExec)
            {
                OverrideTryClaimExecution = (entryId, _, _) =>
                {
                    var snapshot = innerExec.GetSnapshot(entryId)!;
                    return Task.FromResult(
                        new ReceiptClaimResult(ReceiptClaimStatus.Claimed, 10, mutate(snapshot))
                    );
                },
            };
            var execBackend = new SimulatedInventoryReceiptBackend();
            var execDelivery = new RecordingInventoryReceiptDeliveryPort();
            var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);
            var execCoordinator = new InventoryReceiptRecoveryCoordinator(
                actorContext,
                execStore,
                new ScopedRecordingInventoryToolAdapter(
                    $"scope-exec-auth-{i}",
                    actorContext,
                    execBackend
                ),
                execDelivery
            );

            var execResult = await execCoordinator.ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 15600 + i, 1960 + i, Guid.NewGuid()),
                    defaultArgs,
                    $"srv-key-exec-mismatch-{i}"
                )
            );

            Assert.Equal(InventoryReceiptRecoveryOutcome.PermissionDenied, execResult.Outcome);
            Assert.Null(execResult.EntryId);
            Assert.Null(execResult.CorrelationId);
            Assert.Null(execResult.Receipt);
            Assert.Empty(execBackend.Calls);
            Assert.Empty(execDelivery.Messages);

            // Delivery claim mismatch: no delivery call, no disclosure.
            var innerDeliv = new InMemoryInventoryReceiptRecoveryStore();
            var delivStore = new FaultInjectingReceiptRecoveryStore(innerDeliv)
            {
                OverrideTryClaimDelivery = (entryId, _) =>
                {
                    var snapshot = innerDeliv.GetSnapshot(entryId)!;
                    return Task.FromResult(
                        new ReceiptClaimResult(ReceiptClaimStatus.Claimed, 20, mutate(snapshot))
                    );
                },
            };
            var delivBackend = new SimulatedInventoryReceiptBackend();
            var delivPort = new RecordingInventoryReceiptDeliveryPort();
            var delivCoordinator = new InventoryReceiptRecoveryCoordinator(
                actorContext,
                delivStore,
                new ScopedRecordingInventoryToolAdapter(
                    $"scope-deliv-auth-{i}",
                    actorContext,
                    delivBackend
                ),
                delivPort
            );

            var delivResult = await delivCoordinator.ExecutePreparedAsync(
                new InventoryReceiptPrepareRequest(
                    AllowedActor(),
                    new InventoryReceiptIdentity(defaultRoute, 15610 + i, 1970 + i, Guid.NewGuid()),
                    defaultArgs,
                    $"srv-key-deliv-mismatch-{i}"
                )
            );

            Assert.Equal(InventoryReceiptRecoveryOutcome.PermissionDenied, delivResult.Outcome);
            Assert.Null(delivResult.EntryId);
            Assert.Null(delivResult.CorrelationId);
            Assert.Null(delivResult.Receipt);
            Assert.Empty(delivPort.Messages);
        }
    }

    [Fact]
    public async Task ExecutePreparedAsync_RaceWithCommitOutcomeUnknown_AtomicStoreClaimRejectsDuplicateRetry()
    {
        var innerStore = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

        var worker1EnteredAdapter = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var worker2Prepared = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var worker1SavedUnknown = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        backend.EnqueueCustomHandler(
            async (call, commit, ct) =>
            {
                worker1EnteredAdapter.TrySetResult();
                await worker2Prepared.Task.WaitAsync(ct);
                _ = commit();
                throw new BrewBotApp.Application.Persistence.CommitOutcomeUnknownException(
                    new InvalidOperationException("simulated drop after commit")
                );
            }
        );

        var worker1Store = new FaultInjectingReceiptRecoveryStore(innerStore)
        {
            OverrideSaveCommitOutcomeUnknown = async (entryId, token, ct) =>
            {
                var res = await innerStore.SaveCommitOutcomeUnknownAsync(entryId, token, ct);
                worker1SavedUnknown.TrySetResult();
                return res;
            },
        };

        var worker2Store = new FaultInjectingReceiptRecoveryStore(innerStore)
        {
            OverrideTryClaimExecution = async (entryId, mode, ct) =>
            {
                // Worker 2 already passed PrepareOrGetAsync while Executing, then races into claim after Unknown save.
                worker2Prepared.TrySetResult();
                await worker1SavedUnknown.Task.WaitAsync(ct);
                return await innerStore.TryClaimExecutionAsync(entryId, mode, ct);
            },
        };

        var correlationId = Guid.NewGuid();
        var worker1Task = new InventoryReceiptRecoveryCoordinator(
            actorContext,
            worker1Store,
            new ScopedRecordingInventoryToolAdapter("race-1", actorContext, backend),
            delivery
        ).ExecutePreparedAsync(
            new InventoryReceiptPrepareRequest(
                AllowedActor(),
                new InventoryReceiptIdentity(defaultRoute, 15701, 1981, correlationId),
                defaultArgs,
                "srv-key-race-unknown"
            )
        );

        await worker1EnteredAdapter.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var worker2Task = new InventoryReceiptRecoveryCoordinator(
            actorContext,
            worker2Store,
            new ScopedRecordingInventoryToolAdapter("race-2", actorContext, backend),
            delivery
        ).ExecutePreparedAsync(
            new InventoryReceiptPrepareRequest(
                AllowedActor(),
                new InventoryReceiptIdentity(defaultRoute, 15701, 1981, Guid.NewGuid()),
                defaultArgs with
                {
                    OriginalName = "Competing Race Malt",
                    Amount = 88m,
                },
                "srv-key-race-unknown-competing"
            )
        );

        var results = await Task.WhenAll(worker1Task, worker2Task);

        Assert.All(
            results,
            r =>
            {
                Assert.Equal(InventoryReceiptRecoveryOutcome.CommitOutcomeUnknown, r.Outcome);
                Assert.Null(r.Receipt);
            }
        );
        Assert.Single(backend.Calls);
        Assert.Equal("srv-key-race-unknown", backend.Calls[0].IdempotencyKey);
        Assert.Empty(delivery.Messages);
    }

    [Fact]
    public async Task ExecutePreparedAsync_StaleFencingOnSaves_RemainsDistinctFromResultPersistenceFailed()
    {
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

        // Stale on SaveCommitOutcomeUnknownAsync.
        var innerUnknown = new InMemoryInventoryReceiptRecoveryStore();
        var staleUnknownStore = new FaultInjectingReceiptRecoveryStore(innerUnknown)
        {
            OverrideSaveCommitOutcomeUnknown = (_, _, _) =>
                Task.FromResult(new ReceiptMutationResult(ReceiptMutationStatus.StaleFencingToken)),
        };
        var backendUnknown = new SimulatedInventoryReceiptBackend();
        backendUnknown.EnqueueMode(SimulatedReceiptScriptMode.CommitThenThrowUnknown);
        var resUnknown = await new InventoryReceiptRecoveryCoordinator(
            actorContext,
            staleUnknownStore,
            new ScopedRecordingInventoryToolAdapter("stale-u", actorContext, backendUnknown),
            new RecordingInventoryReceiptDeliveryPort()
        ).ExecutePreparedAsync(
            new InventoryReceiptPrepareRequest(
                AllowedActor(),
                new InventoryReceiptIdentity(defaultRoute, 15801, 1991, Guid.NewGuid()),
                defaultArgs,
                "srv-key-stale-u"
            )
        );
        Assert.Equal(InventoryReceiptRecoveryOutcome.StaleClaim, resUnknown.Outcome);
        Assert.Null(resUnknown.Receipt);

        // Stale on SaveExecutionFailureAsync.
        var innerFail = new InMemoryInventoryReceiptRecoveryStore();
        var staleFailStore = new FaultInjectingReceiptRecoveryStore(innerFail)
        {
            OverrideSaveExecutionFailure = (_, _, _, _) =>
                Task.FromResult(new ReceiptMutationResult(ReceiptMutationStatus.StaleFencingToken)),
        };
        var backendFail = new SimulatedInventoryReceiptBackend();
        backendFail.EnqueueMode(SimulatedReceiptScriptMode.ReturnConflict);
        var resFail = await new InventoryReceiptRecoveryCoordinator(
            actorContext,
            staleFailStore,
            new ScopedRecordingInventoryToolAdapter("stale-f", actorContext, backendFail),
            new RecordingInventoryReceiptDeliveryPort()
        ).ExecutePreparedAsync(
            new InventoryReceiptPrepareRequest(
                AllowedActor(),
                new InventoryReceiptIdentity(defaultRoute, 15802, 1992, Guid.NewGuid()),
                defaultArgs,
                "srv-key-stale-f"
            )
        );
        Assert.Equal(InventoryReceiptRecoveryOutcome.StaleClaim, resFail.Outcome);
        Assert.Null(resFail.CommandError);

        // Stale on SaveDeliverySucceededAsync.
        var innerDeliv = new InMemoryInventoryReceiptRecoveryStore();
        var staleDelivStore = new FaultInjectingReceiptRecoveryStore(innerDeliv)
        {
            OverrideSaveDeliverySucceeded = (_, _, _) =>
                Task.FromResult(new ReceiptMutationResult(ReceiptMutationStatus.StaleFencingToken)),
        };
        var resDeliv = await new InventoryReceiptRecoveryCoordinator(
            actorContext,
            staleDelivStore,
            new ScopedRecordingInventoryToolAdapter(
                "stale-d",
                actorContext,
                new SimulatedInventoryReceiptBackend()
            ),
            new RecordingInventoryReceiptDeliveryPort()
        ).ExecutePreparedAsync(
            new InventoryReceiptPrepareRequest(
                AllowedActor(),
                new InventoryReceiptIdentity(defaultRoute, 15803, 1993, Guid.NewGuid()),
                defaultArgs,
                "srv-key-stale-d"
            )
        );
        Assert.Equal(InventoryReceiptRecoveryOutcome.StaleClaim, resDeliv.Outcome);
        Assert.Null(resDeliv.Receipt);
    }

    [Fact]
    public async Task ExecutePreparedAsync_DuplicateAfterSucceededExecutionAndFailedDelivery_RetriesDeliverySafelyWithoutReexecution()
    {
        var store = new InMemoryInventoryReceiptRecoveryStore();
        var backend = new SimulatedInventoryReceiptBackend();
        var delivery = new RecordingInventoryReceiptDeliveryPort();
        var actorContext = new MutableTestActorContext(ownerUserId, canMutateDomain: true);

        delivery.EnqueueHandler(
            (_, _) => Task.FromResult(InventoryReceiptDeliveryAttemptResult.Failed("transient"))
        );

        var correlationId = Guid.NewGuid();
        var request = new InventoryReceiptPrepareRequest(
            AllowedActor(),
            new InventoryReceiptIdentity(defaultRoute, 15901, 2001, correlationId),
            defaultArgs,
            "srv-key-dup-delivery-retry"
        );

        var first = await CreateCoordinator(actorContext, store, backend, delivery, "scope-1")
            .ExecutePreparedAsync(request);
        Assert.Equal(InventoryReceiptRecoveryOutcome.DeliveryFailed, first.Outcome);
        Assert.Single(backend.Calls);
        Assert.Single(delivery.Messages);

        // Duplicate ExecutePreparedAsync safely retries delivery without calling adapter again.
        var second = await CreateCoordinator(actorContext, store, backend, delivery, "scope-2")
            .ExecutePreparedAsync(
                request with
                {
                    Arguments = defaultArgs with { Amount = 999m },
                    IdempotencyKey = "srv-key-ignored",
                }
            );
        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, second.Outcome);
        Assert.Equal(first.Receipt!.OperationId, second.Receipt!.OperationId);
        Assert.False(second.ExecutedInThisCall);
        Assert.True(second.DeliveredInThisCall);
        Assert.Single(backend.Calls);
        Assert.Equal(2, delivery.Messages.Count);
    }

    private sealed class FaultInjectingReceiptRecoveryStore : IInventoryReceiptRecoveryStore
    {
        private readonly IInventoryReceiptRecoveryStore inner;

        public FaultInjectingReceiptRecoveryStore(IInventoryReceiptRecoveryStore inner)
        {
            this.inner = inner;
        }

        public Func<
            Guid,
            ReceiptExecutionClaimMode,
            CancellationToken,
            Task<ReceiptClaimResult>
        >? OverrideTryClaimExecution { get; init; }
        public Func<
            Guid,
            CancellationToken,
            Task<ReceiptClaimResult>
        >? OverrideTryClaimDelivery { get; init; }
        public Func<
            Guid,
            long,
            CommandError,
            CancellationToken,
            Task<ReceiptMutationResult>
        >? OverrideSaveExecutionFailure { get; init; }
        public Func<
            Guid,
            long,
            CancellationToken,
            Task<ReceiptMutationResult>
        >? OverrideSaveCommitOutcomeUnknown { get; init; }
        public Func<
            Guid,
            long,
            CancellationToken,
            Task<ReceiptMutationResult>
        >? OverrideSaveDeliverySucceeded { get; init; }
        public Func<
            Guid,
            long,
            string,
            CancellationToken,
            Task<ReceiptMutationResult>
        >? OverrideSaveDeliveryFailed { get; init; }

        public Task<ReceiptJournalPrepareResult> PrepareOrGetAsync(
            Guid ownerUserId,
            InventoryReceiptIdentity identity,
            InventoryReceiptArguments arguments,
            string idempotencyKey,
            CancellationToken cancellationToken = default
        ) =>
            this.inner.PrepareOrGetAsync(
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
        ) => this.inner.TryGetByIdentityAsync(ownerUserId, lookup, cancellationToken);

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
            BrewBotApp.Application.Inventory.Models.Results.RecordInventoryReceiptResult receipt,
            CancellationToken cancellationToken = default
        ) =>
            this.inner.SaveExecutionSuccessAsync(entryId, fencingToken, receipt, cancellationToken);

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
        ) =>
            this.OverrideSaveCommitOutcomeUnknown is not null
                ? this.OverrideSaveCommitOutcomeUnknown(entryId, fencingToken, cancellationToken)
                : this.inner.SaveCommitOutcomeUnknownAsync(
                    entryId,
                    fencingToken,
                    cancellationToken
                );

        public Task<ReceiptClaimResult> TryClaimDeliveryAsync(
            Guid entryId,
            CancellationToken cancellationToken = default
        ) =>
            this.OverrideTryClaimDelivery is not null
                ? this.OverrideTryClaimDelivery(entryId, cancellationToken)
                : this.inner.TryClaimDeliveryAsync(entryId, cancellationToken);

        public Task<ReceiptMutationResult> SaveDeliverySucceededAsync(
            Guid entryId,
            long fencingToken,
            CancellationToken cancellationToken = default
        ) =>
            this.OverrideSaveDeliverySucceeded is not null
                ? this.OverrideSaveDeliverySucceeded(entryId, fencingToken, cancellationToken)
                : this.inner.SaveDeliverySucceededAsync(entryId, fencingToken, cancellationToken);

        public Task<ReceiptMutationResult> SaveDeliveryFailedAsync(
            Guid entryId,
            long fencingToken,
            string failureCode,
            CancellationToken cancellationToken = default
        ) =>
            this.OverrideSaveDeliveryFailed is not null
                ? this.OverrideSaveDeliveryFailed(
                    entryId,
                    fencingToken,
                    failureCode,
                    cancellationToken
                )
                : this.inner.SaveDeliveryFailedAsync(
                    entryId,
                    fencingToken,
                    failureCode,
                    cancellationToken
                );
    }
}
