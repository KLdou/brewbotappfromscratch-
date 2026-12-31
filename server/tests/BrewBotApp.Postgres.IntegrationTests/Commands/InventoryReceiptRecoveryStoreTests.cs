using System.Data.Common;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Communication.Recovery;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.TestSupport.Postgres;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class InventoryReceiptRecoveryStoreTests
{
    private static readonly DateTimeOffset baseUtc = new(2026, 12, 31, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Concurrent_prepare_races_same_update_message_and_overlapping_keys_with_single_immutable_winner()
    {
        await using var env = await JournalTestEnv.CreateAsync();
        var ownerId = await env.SeedUserAsync("Owner A");
        var actor = new TestActorContext(ownerId, true);
        var clock = new ManualTimeProvider(baseUtc);
        var store = env.CreateStore(actor, clock);

        var route = new InventoryReceiptRoute("bot-race", "chat-1", "thread-1");
        var args1 = new InventoryReceiptArguments(
            "Pilsner Malt",
            2.500m,
            "kg",
            Guid.NewGuid(),
            "Malt",
            new DateOnly(2026, 12, 31)
        );
        var args2 = new InventoryReceiptArguments("Munich Malt", 9.000m, "kg");

        // Race 6 independent scopes on same message with different updates, proposals, and keys
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable
            .Range(0, 6)
            .Select(async i =>
            {
                await start.Task;
                var identity = new InventoryReceiptIdentity(route, 100 + i, 500, Guid.NewGuid());
                return await store.PrepareOrGetAsync(
                    ownerId,
                    identity,
                    i == 0 ? args1 : args2,
                    $"race-key-{i}"
                );
            })
            .ToArray();
        start.SetResult();
        var results = await Task.WhenAll(tasks);

        Assert.Equal(1, results.Count(r => r.Status == ReceiptJournalPrepareStatus.Created));
        Assert.Equal(5, results.Count(r => r.Status == ReceiptJournalPrepareStatus.Existing));
        var winner = results.Single(r => r.Status == ReceiptJournalPrepareStatus.Created).Entry!;
        Assert.All(
            results,
            r =>
            {
                Assert.NotNull(r.Entry);
                Assert.Equal(winner.EntryId, r.Entry!.EntryId);
                Assert.Equal(winner.CorrelationId, r.Entry.CorrelationId);
                Assert.Equal(winner.Arguments, r.Entry.Arguments);
                Assert.Equal(winner.IdempotencyKey, r.Entry.IdempotencyKey);
                Assert.Equal(1L, r.Entry.Version);
            }
        );

        // Verify all 6 updates mapped atomically to the same winner
        Assert.Equal(6L, await env.CountAsync("brew.inventory_receipt_journal_update"));
        Assert.Equal(1L, await env.CountAsync("brew.inventory_receipt_journal"));

        // Race 2 overlapping calls reusing winner's key on a new message vs same update
        var overlapStart = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var sameUpdateTask = Task.Run(async () =>
        {
            await overlapStart.Task;
            return await store.PrepareOrGetAsync(
                ownerId,
                new InventoryReceiptIdentity(route, 100, 500, Guid.NewGuid()),
                args2,
                "unused-key"
            );
        });
        var collidingKeyTask = Task.Run(async () =>
        {
            await overlapStart.Task;
            return await store.PrepareOrGetAsync(
                ownerId,
                new InventoryReceiptIdentity(route, 999, 999, Guid.NewGuid()),
                args2,
                winner.IdempotencyKey
            );
        });
        overlapStart.SetResult();
        var sameUpdate = await sameUpdateTask;
        var collidingKey = await collidingKeyTask;

        Assert.Equal(ReceiptJournalPrepareStatus.Existing, sameUpdate.Status);
        Assert.Equal(winner.EntryId, sameUpdate.Entry!.EntryId);
        Assert.Equal(ReceiptJournalPrepareStatus.Conflict, collidingKey.Status);
        Assert.Null(collidingKey.Entry);
    }

    [Fact]
    public async Task Lookup_aliases_conflicts_foreign_and_revoked_actor_fail_closed()
    {
        await using var env = await JournalTestEnv.CreateAsync();
        var ownerA = await env.SeedUserAsync("Owner A");
        var ownerB = await env.SeedUserAsync("Owner B");
        var clock = new ManualTimeProvider(baseUtc);
        var actorA = new TestActorContext(ownerA, true);
        var actorB = new TestActorContext(ownerB, true);
        var storeA = env.CreateStore(actorA, clock);
        var storeB = env.CreateStore(actorB, clock);

        var route = new InventoryReceiptRoute("bot-acl", "chat-42", "thread-7");
        var otherThread = route with { ThreadKey = "thread-8" };
        var args = new InventoryReceiptArguments("Citra Hops", 100.50m, "g");

        var created = await storeA.PrepareOrGetAsync(
            ownerA,
            new InventoryReceiptIdentity(route, 10, 20, Guid.NewGuid()),
            args,
            "acl-key-1"
        );
        Assert.Equal(ReceiptJournalPrepareStatus.Created, created.Status);
        var entryId = created.Entry!.EntryId;

        // Lookup with new update on same message finds entry WITHOUT creating alias row
        var lookupAlias = await storeA.TryGetByIdentityAsync(
            ownerA,
            new InventoryReceiptRecoveryLookup(route, 11, 20)
        );
        Assert.Equal(ReceiptJournalLookupStatus.Found, lookupAlias.Status);
        Assert.Equal(entryId, lookupAlias.Entry!.EntryId);
        Assert.Equal(1L, await env.CountAsync("brew.inventory_receipt_journal_update"));

        // Different thread is access fence (no alias bound, no data returned)
        var wrongThreadPrep = await storeA.PrepareOrGetAsync(
            ownerA,
            new InventoryReceiptIdentity(otherThread, 12, 20, Guid.NewGuid()),
            args,
            "acl-key-other-thread"
        );
        Assert.Equal(ReceiptJournalPrepareStatus.AccessMismatch, wrongThreadPrep.Status);
        Assert.Null(wrongThreadPrep.Entry);
        Assert.Equal(1L, await env.CountAsync("brew.inventory_receipt_journal_update"));

        // Authorized prepare binds alias without changing journal version
        var bound = await storeA.PrepareOrGetAsync(
            ownerA,
            new InventoryReceiptIdentity(route, 12, 20, Guid.NewGuid()),
            new InventoryReceiptArguments("Ignored", 1m, "each"),
            "acl-key-ignored"
        );
        Assert.Equal(ReceiptJournalPrepareStatus.Existing, bound.Status);
        Assert.Equal(entryId, bound.Entry!.EntryId);
        Assert.Equal(args, bound.Entry.Arguments);
        Assert.Equal(2L, await env.CountAsync("brew.inventory_receipt_journal_update"));

        // Known update with different message -> Conflict
        var diffMsg = await storeA.PrepareOrGetAsync(
            ownerA,
            new InventoryReceiptIdentity(route, 10, 99, Guid.NewGuid()),
            args,
            "acl-key-diff-msg"
        );
        Assert.Equal(ReceiptJournalPrepareStatus.Conflict, diffMsg.Status);

        // Split identity: create second entry (update 30, msg 40), then lookup/prepare (update 10, msg 40)
        var second = await storeA.PrepareOrGetAsync(
            ownerA,
            new InventoryReceiptIdentity(route, 30, 40, Guid.NewGuid()),
            args,
            "acl-key-2"
        );
        Assert.Equal(ReceiptJournalPrepareStatus.Created, second.Status);
        var splitPrep = await storeA.PrepareOrGetAsync(
            ownerA,
            new InventoryReceiptIdentity(route, 10, 40, Guid.NewGuid()),
            args,
            "acl-key-split"
        );
        Assert.Equal(ReceiptJournalPrepareStatus.Conflict, splitPrep.Status);
        var splitLookup = await storeA.TryGetByIdentityAsync(
            ownerA,
            new InventoryReceiptRecoveryLookup(route, 10, 40)
        );
        Assert.Equal(ReceiptJournalLookupStatus.Conflict, splitLookup.Status);

        // Foreign actor B: prepare/lookup AccessMismatch, claims/saves NotFound (indistinguishable from missing)
        var foreignPrep = await storeB.PrepareOrGetAsync(
            ownerB,
            new InventoryReceiptIdentity(route, 50, 20, Guid.NewGuid()),
            args,
            "foreign-key"
        );
        Assert.Equal(ReceiptJournalPrepareStatus.AccessMismatch, foreignPrep.Status);
        Assert.Null(foreignPrep.Entry);
        var foreignLookup = await storeB.TryGetByIdentityAsync(
            ownerB,
            new InventoryReceiptRecoveryLookup(route, 10, 20)
        );
        Assert.Equal(ReceiptJournalLookupStatus.AccessMismatch, foreignLookup.Status);
        Assert.Null(foreignLookup.Entry);
        Assert.Equal(
            ReceiptClaimStatus.NotFound,
            (await storeB.TryClaimExecutionAsync(entryId)).Status
        );
        Assert.Equal(
            ReceiptMutationStatus.NotFound,
            (await storeB.SaveCommitOutcomeUnknownAsync(entryId, 2)).Status
        );
        Assert.Equal(
            ReceiptClaimStatus.NotFound,
            (await storeB.TryClaimDeliveryAsync(entryId)).Status
        );

        // Revoked actor A: fails closed with no writes and no data
        actorA.CanMutateDomain = false;
        Assert.Equal(
            ReceiptJournalLookupStatus.AccessMismatch,
            (
                await storeA.TryGetByIdentityAsync(
                    ownerA,
                    new InventoryReceiptRecoveryLookup(route, 10, 20)
                )
            ).Status
        );
        Assert.Equal(
            ReceiptClaimStatus.NotFound,
            (await storeA.TryClaimExecutionAsync(entryId)).Status
        );
    }

    [Fact]
    public async Task Execution_lease_expiry_at_equality_takeover_stale_saves_unknown_recovery_and_delivery_lifecycle()
    {
        await using var env = await JournalTestEnv.CreateAsync();
        var ownerId = await env.SeedUserAsync("Owner A");
        var clock = new ManualTimeProvider(baseUtc);
        var store = env.CreateStore(new TestActorContext(ownerId, true), clock);

        var route = new InventoryReceiptRoute("bot-life", "chat-1");
        var args = new InventoryReceiptArguments(
            "Vienna Malt",
            3.250m,
            "kg",
            Guid.NewGuid(),
            "Malt",
            new DateOnly(2026, 12, 30)
        );
        var created = await store.PrepareOrGetAsync(
            ownerId,
            new InventoryReceiptIdentity(route, 1, 1, Guid.NewGuid()),
            args,
            "life-key-1"
        );
        var entryId = created.Entry!.EntryId;
        Assert.Equal(1L, created.Entry.Version);

        // Simultaneous claims: exactly one Claimed (token 2), others Busy
        var claimStart = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var claims = await Task.WhenAll(
            Enumerable
                .Range(0, 4)
                .Select(async _ =>
                {
                    await claimStart.Task;
                    return await store.TryClaimExecutionAsync(entryId);
                })
                .ToArray()
                .Select(t =>
                {
                    claimStart.TrySetResult();
                    return t;
                })
        );
        Assert.Equal(1, claims.Count(c => c.Status == ReceiptClaimStatus.Claimed));
        Assert.Equal(3, claims.Count(c => c.Status == ReceiptClaimStatus.Busy));
        var token1 = claims.Single(c => c.Status == ReceiptClaimStatus.Claimed).FencingToken;
        Assert.Equal(2L, token1);

        // Delivery not eligible while Executing
        Assert.Equal(
            ReceiptClaimStatus.NotEligible,
            (await store.TryClaimDeliveryAsync(entryId)).Status
        );

        // Advance clock to exact 2-minute expiry boundary -> expired at equality!
        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(
            ReceiptClaimStatus.RecoveryRequired,
            (
                await store.TryClaimExecutionAsync(entryId, ReceiptExecutionClaimMode.InitialOnly)
            ).Status
        );

        // Expired token cannot save
        var committedAt = new DateTimeOffset(2026, 12, 31, 10, 2, 0, TimeSpan.Zero);
        var receipt = new RecordInventoryReceiptResult(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            3.250m,
            "kg",
            committedAt,
            WasReplayed: true
        );
        Assert.Equal(
            ReceiptMutationStatus.StaleFencingToken,
            (await store.SaveExecutionSuccessAsync(entryId, token1, receipt)).Status
        );
        Assert.Equal(
            ReceiptMutationStatus.StaleFencingToken,
            (await store.SaveExecutionSuccessAsync(entryId, 0, receipt)).Status
        );

        // Takeover with AllowRecovery yields higher monotonic token 3
        var claim2 = await store.TryClaimExecutionAsync(
            entryId,
            ReceiptExecutionClaimMode.AllowRecovery
        );
        Assert.Equal(ReceiptClaimStatus.Claimed, claim2.Status);
        Assert.Equal(3L, claim2.FencingToken);

        // Save CommitOutcomeUnknown -> version 4; InitialOnly requires recovery; AllowRecovery claims token 5
        var unknown = await store.SaveCommitOutcomeUnknownAsync(entryId, claim2.FencingToken);
        Assert.Equal(ReceiptMutationStatus.Updated, unknown.Status);
        Assert.Equal(
            InventoryReceiptExecutionState.CommitOutcomeUnknown,
            unknown.Entry!.ExecutionState
        );
        Assert.Equal(4L, unknown.Entry.Version);
        Assert.Equal(
            ReceiptClaimStatus.RecoveryRequired,
            (
                await store.TryClaimExecutionAsync(entryId, ReceiptExecutionClaimMode.InitialOnly)
            ).Status
        );

        var claim3 = await store.TryClaimExecutionAsync(
            entryId,
            ReceiptExecutionClaimMode.AllowRecovery
        );
        Assert.Equal(ReceiptClaimStatus.Claimed, claim3.Status);
        Assert.Equal(5L, claim3.FencingToken);

        // Save ExecutionSuccess -> version 6, exact roundtrip; second exec claim NotEligible
        var saved = await store.SaveExecutionSuccessAsync(entryId, claim3.FencingToken, receipt);
        Assert.Equal(ReceiptMutationStatus.Updated, saved.Status);
        Assert.Equal(InventoryReceiptExecutionState.Succeeded, saved.Entry!.ExecutionState);
        Assert.Equal(InventoryReceiptDeliveryState.Pending, saved.Entry.DeliveryState);
        Assert.Equal(receipt, saved.Entry.ReceiptResult);
        Assert.Equal(6L, saved.Entry.Version);
        Assert.Equal(
            ReceiptClaimStatus.NotEligible,
            (
                await store.TryClaimExecutionAsync(entryId, ReceiptExecutionClaimMode.AllowRecovery)
            ).Status
        );

        // Delivery claim -> version 7; concurrent delivery claim -> Busy
        var dClaim1 = await store.TryClaimDeliveryAsync(entryId);
        Assert.Equal(ReceiptClaimStatus.Claimed, dClaim1.Status);
        Assert.Equal(7L, dClaim1.FencingToken);
        Assert.Equal(ReceiptClaimStatus.Busy, (await store.TryClaimDeliveryAsync(entryId)).Status);

        // Save delivery failure -> version 8; retry allowed -> version 9
        var dFail = await store.SaveDeliveryFailedAsync(
            entryId,
            dClaim1.FencingToken,
            "delivery_exception"
        );
        Assert.Equal(ReceiptMutationStatus.Updated, dFail.Status);
        Assert.Equal(InventoryReceiptDeliveryState.Failed, dFail.Entry!.DeliveryState);
        Assert.Equal(8L, dFail.Entry.Version);

        var dClaim2 = await store.TryClaimDeliveryAsync(entryId);
        Assert.Equal(ReceiptClaimStatus.Claimed, dClaim2.Status);
        Assert.Equal(9L, dClaim2.FencingToken);

        // Expire delivery lease at exact equality -> takeover -> version 10; stale dClaim2 rejected
        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(
            ReceiptMutationStatus.StaleFencingToken,
            (await store.SaveDeliverySucceededAsync(entryId, dClaim2.FencingToken)).Status
        );
        var dClaim3 = await store.TryClaimDeliveryAsync(entryId);
        Assert.Equal(ReceiptClaimStatus.Claimed, dClaim3.Status);
        Assert.Equal(10L, dClaim3.FencingToken);

        // Deliver terminal -> version 11; second delivery claim NotEligible
        var delivered = await store.SaveDeliverySucceededAsync(entryId, dClaim3.FencingToken);
        Assert.Equal(ReceiptMutationStatus.Updated, delivered.Status);
        Assert.Equal(InventoryReceiptDeliveryState.Delivered, delivered.Entry!.DeliveryState);
        Assert.Equal(11L, delivered.Entry.Version);
        Assert.Equal(
            ReceiptClaimStatus.NotEligible,
            (await store.TryClaimDeliveryAsync(entryId)).Status
        );

        // Separate entry: typed execution failure is terminal
        var failEntry = await store.PrepareOrGetAsync(
            ownerId,
            new InventoryReceiptIdentity(route, 2, 2, Guid.NewGuid()),
            args,
            "life-key-fail"
        );
        var fClaim = await store.TryClaimExecutionAsync(failEntry.Entry!.EntryId);
        var typedErr = new CommandError(CommandFailureKind.Conflict, "idempotencyKey");
        var fSaved = await store.SaveExecutionFailureAsync(
            failEntry.Entry.EntryId,
            fClaim.FencingToken,
            typedErr
        );
        Assert.Equal(ReceiptMutationStatus.Updated, fSaved.Status);
        Assert.Equal(InventoryReceiptExecutionState.Failed, fSaved.Entry!.ExecutionState);
        Assert.Equal(typedErr, fSaved.Entry.CommandError);
        Assert.Equal(
            ReceiptClaimStatus.NotEligible,
            (
                await store.TryClaimExecutionAsync(
                    failEntry.Entry.EntryId,
                    ReceiptExecutionClaimMode.AllowRecovery
                )
            ).Status
        );
    }

    [Fact]
    public async Task Coordinator_works_end_to_end_with_postgres_store_and_fakes()
    {
        await using var env = await JournalTestEnv.CreateAsync();
        var ownerId = await env.SeedUserAsync("Owner Coord");
        var actorContext = new TestActorContext(ownerId, true);
        var clock = new ManualTimeProvider(baseUtc);
        var store = env.CreateStore(actorContext, clock);
        var adapter = new FakeToolAdapter();
        var delivery = new FakeDeliveryPort();
        var coordinator = new InventoryReceiptRecoveryCoordinator(
            actorContext,
            store,
            adapter,
            delivery
        );

        var actor = new InventoryReceiptActor(ownerId, IsAllowed: true, IsActive: true);
        var route = new InventoryReceiptRoute("bot-coord", "chat-100");
        var args = new InventoryReceiptArguments("Cascade Hops", 50m, "g");
        var request = new InventoryReceiptPrepareRequest(
            actor,
            new InventoryReceiptIdentity(route, 10, 20, Guid.NewGuid()),
            args,
            "coord-key-1"
        );

        // First call executes once and fails delivery with unsafe body
        delivery.NextResult = InventoryReceiptDeliveryAttemptResult.Failed("secret token xyz");
        var first = await coordinator.ExecutePreparedAsync(request);
        Assert.Equal(InventoryReceiptRecoveryOutcome.DeliveryFailed, first.Outcome);
        Assert.True(first.ExecutedInThisCall);
        Assert.Equal(1, adapter.CallCount);
        Assert.Equal(1, delivery.CallCount);

        // Duplicate retries delivery without re-executing domain adapter
        delivery.NextResult = InventoryReceiptDeliveryAttemptResult.Delivered();
        var retry = await coordinator.ExecutePreparedAsync(request);
        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, retry.Outcome);
        Assert.False(retry.ExecutedInThisCall);
        Assert.True(retry.DeliveredInThisCall);
        Assert.Equal(1, adapter.CallCount);
        Assert.Equal(2, delivery.CallCount);

        // Third call reports already completed without re-executing or re-delivering
        var duplicate = await coordinator.ExecutePreparedAsync(request);
        Assert.Equal(InventoryReceiptRecoveryOutcome.Completed, duplicate.Outcome);
        Assert.True(duplicate.DeliveryAlreadyCompleted);
        Assert.Equal(1, adapter.CallCount);
        Assert.Equal(2, delivery.CallCount);
    }

    [Fact]
    public async Task Commit_fence_rejects_expired_claims_and_saves_after_update_before_commit_and_clock_regression_fails_closed()
    {
        var hook = new AfterUpdateClockAdvanceInterceptor();
        await using var env = await JournalTestEnv.CreateAsync(hook);
        var ownerId = await env.SeedUserAsync("Owner Fence");
        var clock = new ManualTimeProvider(baseUtc);
        var store = env.CreateStore(new TestActorContext(ownerId, true), clock);

        var route = new InventoryReceiptRoute("bot-fence", "chat-1");
        var args = new InventoryReceiptArguments("Maris Otter", 4.500m, "kg");
        var created = await store.PrepareOrGetAsync(
            ownerId,
            new InventoryReceiptIdentity(route, 1, 1, Guid.NewGuid()),
            args,
            "fence-key-1"
        );
        Assert.Equal(ReceiptJournalPrepareStatus.Created, created.Status);
        var entryId = created.Entry!.EntryId;
        var preparedSnapshot = await env.ReadRowAsync(entryId);
        Assert.Equal("Prepared", preparedSnapshot.ExecutionState);
        Assert.Equal(1L, preparedSnapshot.ConcurrencyVersion);

        // Clock regression before claim fails closed for both small (<2m) and large (>=2m) regressions.
        foreach (var delta in new[] { TimeSpan.FromSeconds(-10), TimeSpan.FromMinutes(-3) })
        {
            clock.Set(baseUtc.Add(delta));
            var regressedClaim = await store.TryClaimExecutionAsync(entryId);
            Assert.Equal(ReceiptClaimStatus.Busy, regressedClaim.Status);
            Assert.Equal(0L, regressedClaim.FencingToken);
            Assert.Null(regressedClaim.Entry);
            Assert.Equal(preparedSnapshot, await env.ReadRowAsync(entryId));
        }

        // Execution claim crosses exact lease equality AFTER UPDATE and BEFORE COMMIT -> rolled back.
        clock.Set(baseUtc);
        var execLease1 = baseUtc.Add(TimeSpan.FromMinutes(2));
        hook.Arm(() => clock.Set(execLease1));
        var rolledBackExecClaim = await store.TryClaimExecutionAsync(entryId);
        Assert.True(hook.Triggered);
        Assert.Equal(ReceiptClaimStatus.Busy, rolledBackExecClaim.Status);
        Assert.Equal(0L, rolledBackExecClaim.FencingToken);
        Assert.Null(rolledBackExecClaim.Entry);
        Assert.Equal(preparedSnapshot, await env.ReadRowAsync(entryId));

        // Valid retry succeeds with exact 2-minute lease from sampled UTC.
        clock.Set(baseUtc);
        var execClaim1 = await store.TryClaimExecutionAsync(entryId);
        Assert.Equal(ReceiptClaimStatus.Claimed, execClaim1.Status);
        Assert.Equal(2L, execClaim1.FencingToken);
        var executingSnapshot = await env.ReadRowAsync(entryId);
        Assert.Equal("Executing", executingSnapshot.ExecutionState);
        Assert.Equal(execLease1, executingSnapshot.LeaseUntil);
        Assert.Equal(2L, executingSnapshot.ConcurrencyVersion);

        var receipt = new RecordInventoryReceiptResult(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            4.500m,
            "kg",
            baseUtc.AddSeconds(30),
            WasReplayed: false
        );
        var execError = new CommandError(CommandFailureKind.Conflict, "idempotencyKey");

        // All 3 execution saves cross exact lease equality AFTER UPDATE and BEFORE COMMIT -> rolled back.
        clock.Set(baseUtc.AddSeconds(30));
        hook.Arm(() => clock.Set(execLease1));
        var staleSuccess = await store.SaveExecutionSuccessAsync(
            entryId,
            execClaim1.FencingToken,
            receipt
        );
        Assert.True(hook.Triggered);
        Assert.Equal(ReceiptMutationStatus.StaleFencingToken, staleSuccess.Status);
        Assert.Null(staleSuccess.Entry);
        Assert.Equal(executingSnapshot, await env.ReadRowAsync(entryId));

        clock.Set(baseUtc.AddSeconds(30));
        hook.Arm(() => clock.Set(execLease1));
        var staleFailure = await store.SaveExecutionFailureAsync(
            entryId,
            execClaim1.FencingToken,
            execError
        );
        Assert.True(hook.Triggered);
        Assert.Equal(ReceiptMutationStatus.StaleFencingToken, staleFailure.Status);
        Assert.Null(staleFailure.Entry);
        Assert.Equal(executingSnapshot, await env.ReadRowAsync(entryId));

        clock.Set(baseUtc.AddSeconds(30));
        hook.Arm(() => clock.Set(execLease1));
        var staleUnknown = await store.SaveCommitOutcomeUnknownAsync(
            entryId,
            execClaim1.FencingToken
        );
        Assert.True(hook.Triggered);
        Assert.Equal(ReceiptMutationStatus.StaleFencingToken, staleUnknown.Status);
        Assert.Null(staleUnknown.Entry);
        Assert.Equal(executingSnapshot, await env.ReadRowAsync(entryId));

        // Valid recovery takeover at expiry equality, then save execution success.
        clock.Set(execLease1);
        var execClaim2 = await store.TryClaimExecutionAsync(
            entryId,
            ReceiptExecutionClaimMode.AllowRecovery
        );
        Assert.Equal(ReceiptClaimStatus.Claimed, execClaim2.Status);
        Assert.Equal(3L, execClaim2.FencingToken);
        var savedExec = await store.SaveExecutionSuccessAsync(
            entryId,
            execClaim2.FencingToken,
            receipt
        );
        Assert.Equal(ReceiptMutationStatus.Updated, savedExec.Status);
        var pendingSnapshot = await env.ReadRowAsync(entryId);
        Assert.Equal("Succeeded", pendingSnapshot.ExecutionState);
        Assert.Equal("Pending", pendingSnapshot.DeliveryState);
        Assert.Null(pendingSnapshot.LeaseUntil);
        Assert.Equal(4L, pendingSnapshot.ConcurrencyVersion);

        // Clock regression before delivery claim fails closed for small and large regressions.
        foreach (var delta in new[] { TimeSpan.FromSeconds(-10), TimeSpan.FromMinutes(-3) })
        {
            clock.Set(execLease1.Add(delta));
            var regressedDelivery = await store.TryClaimDeliveryAsync(entryId);
            Assert.Equal(ReceiptClaimStatus.Busy, regressedDelivery.Status);
            Assert.Equal(0L, regressedDelivery.FencingToken);
            Assert.Null(regressedDelivery.Entry);
            Assert.Equal(pendingSnapshot, await env.ReadRowAsync(entryId));
        }

        // Delivery claim crosses exact lease equality AFTER UPDATE and BEFORE COMMIT -> rolled back.
        clock.Set(execLease1);
        var deliveryLease1 = execLease1.Add(TimeSpan.FromMinutes(2));
        hook.Arm(() => clock.Set(deliveryLease1));
        var rolledBackDeliveryClaim = await store.TryClaimDeliveryAsync(entryId);
        Assert.True(hook.Triggered);
        Assert.Equal(ReceiptClaimStatus.Busy, rolledBackDeliveryClaim.Status);
        Assert.Equal(0L, rolledBackDeliveryClaim.FencingToken);
        Assert.Null(rolledBackDeliveryClaim.Entry);
        Assert.Equal(pendingSnapshot, await env.ReadRowAsync(entryId));

        // Valid retry succeeds with exact 2-minute lease from sampled UTC.
        clock.Set(execLease1);
        var deliveryClaim1 = await store.TryClaimDeliveryAsync(entryId);
        Assert.Equal(ReceiptClaimStatus.Claimed, deliveryClaim1.Status);
        Assert.Equal(5L, deliveryClaim1.FencingToken);
        var deliveringSnapshot = await env.ReadRowAsync(entryId);
        Assert.Equal("Delivering", deliveringSnapshot.DeliveryState);
        Assert.Equal(deliveryLease1, deliveringSnapshot.LeaseUntil);
        Assert.Equal(5L, deliveringSnapshot.ConcurrencyVersion);

        // Both delivery saves cross exact lease equality AFTER UPDATE and BEFORE COMMIT -> rolled back.
        clock.Set(execLease1.AddSeconds(30));
        hook.Arm(() => clock.Set(deliveryLease1));
        var staleDelivered = await store.SaveDeliverySucceededAsync(
            entryId,
            deliveryClaim1.FencingToken
        );
        Assert.True(hook.Triggered);
        Assert.Equal(ReceiptMutationStatus.StaleFencingToken, staleDelivered.Status);
        Assert.Null(staleDelivered.Entry);
        Assert.Equal(deliveringSnapshot, await env.ReadRowAsync(entryId));

        clock.Set(execLease1.AddSeconds(30));
        hook.Arm(() => clock.Set(deliveryLease1));
        var staleDeliveryFailed = await store.SaveDeliveryFailedAsync(
            entryId,
            deliveryClaim1.FencingToken,
            InventoryReceiptRecoveryStore.DeliveryFailedCode
        );
        Assert.True(hook.Triggered);
        Assert.Equal(ReceiptMutationStatus.StaleFencingToken, staleDeliveryFailed.Status);
        Assert.Null(staleDeliveryFailed.Entry);
        Assert.Equal(deliveringSnapshot, await env.ReadRowAsync(entryId));

        // Valid retry before expiry succeeds and persists Delivered.
        clock.Set(execLease1.AddSeconds(30));
        var delivered = await store.SaveDeliverySucceededAsync(
            entryId,
            deliveryClaim1.FencingToken
        );
        Assert.Equal(ReceiptMutationStatus.Updated, delivered.Status);
        var deliveredSnapshot = await env.ReadRowAsync(entryId);
        Assert.Equal("Delivered", deliveredSnapshot.DeliveryState);
        Assert.Null(deliveredSnapshot.LeaseUntil);
        Assert.Equal(6L, deliveredSnapshot.ConcurrencyVersion);
    }

    private sealed class TestActorContext(Guid userId, bool canMutateDomain)
        : IApplicationActorContext
    {
        public Guid UserId { get; set; } = userId;
        public bool CanMutateDomain { get; set; } = canMutateDomain;
    }

    private sealed class ManualTimeProvider(DateTimeOffset nowUtc) : TimeProvider
    {
        private DateTimeOffset current = nowUtc;

        public override DateTimeOffset GetUtcNow() => this.current;

        public void Advance(TimeSpan delta) => this.current = this.current.Add(delta);

        public void Set(DateTimeOffset value) => this.current = value;
    }

    private sealed class AfterUpdateClockAdvanceInterceptor : DbCommandInterceptor
    {
        private Action? armedAction;

        public bool Triggered { get; private set; }

        public void Arm(Action onAfterJournalUpdate)
        {
            this.Triggered = false;
            Volatile.Write(ref this.armedAction, onAfterJournalUpdate);
        }

        public override ValueTask<int> NonQueryExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            int result,
            CancellationToken cancellationToken = default
        )
        {
            if (
                result == 1
                && command.CommandText.Contains(
                    "UPDATE brew.inventory_receipt_journal",
                    StringComparison.Ordinal
                )
            )
            {
                var action = Interlocked.Exchange(ref this.armedAction, null);
                if (action is not null)
                {
                    this.Triggered = true;
                    action();
                }
            }

            return ValueTask.FromResult(result);
        }
    }

    private sealed record JournalRowSnapshot(
        string ExecutionState,
        string DeliveryState,
        DateTimeOffset? LeaseUntil,
        string? ReceiptResultJson,
        string? CommandErrorJson,
        string? DeliveryFailureCode,
        DateTimeOffset UpdatedAt,
        long ConcurrencyVersion
    );

    private sealed class FakeToolAdapter : IInventoryToolAdapter
    {
        public int CallCount { get; private set; }

        public Task<QueryResult<InventoryDetailedPage>> GetDetailedAsync(
            InventoryDetailedQuery query,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<QueryResult<InventoryPackageHistoryPage>> ListPackageHistoryAsync(
            InventoryPackageHistoryQuery query,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<CommandResult<RecordInventoryReceiptResult>> RecordReceiptAsync(
            InventoryReceiptArguments arguments,
            string idempotencyKey,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            var receipt = new RecordInventoryReceiptResult(
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                arguments.Amount,
                arguments.Unit,
                baseUtc,
                WasReplayed: false
            );
            return Task.FromResult(CommandResult<RecordInventoryReceiptResult>.Success(receipt));
        }
    }

    private sealed class FakeDeliveryPort : IInventoryReceiptDeliveryPort
    {
        public int CallCount { get; private set; }
        public InventoryReceiptDeliveryAttemptResult NextResult { get; set; } =
            InventoryReceiptDeliveryAttemptResult.Delivered();

        public Task<InventoryReceiptDeliveryAttemptResult> DeliverAsync(
            InventoryReceiptDeliveryMessage message,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            return Task.FromResult(this.NextResult);
        }
    }

    private sealed class JournalTestEnv : IAsyncDisposable
    {
        private readonly OwnedDatabaseLease lease;
        private readonly ServiceProvider serviceProvider;

        private JournalTestEnv(OwnedDatabaseLease lease, ServiceProvider serviceProvider)
        {
            this.lease = lease;
            this.serviceProvider = serviceProvider;
        }

        public static async Task<JournalTestEnv> CreateAsync(
            DbCommandInterceptor? interceptor = null
        )
        {
            var settings = TestDatabaseSettings.Load();
            var runId = Environment.GetEnvironmentVariable("BREWBOT_TEST_RUN_ID");
            if (!Guid.TryParseExact(runId, "N", out _))
            {
                throw new InvalidOperationException(
                    "BREWBOT_TEST_RUN_ID must be set by the owned-database runner."
                );
            }

            var lease = await OwnedDatabaseLease.CreateAsync(settings, runId!);
            var migrationOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql(
                    lease.MigrationDataSource,
                    npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")
                )
                .Options;

            await using (
                var gate = await OwnedDatabaseMaintenanceGate.AcquireAsync(lease.ServerIdentity)
            )
            {
                await using (var ctx = new BrewBotDbContext(migrationOptions))
                {
                    await ctx.Database.MigrateAsync();
                }

                var quotedRole =
                    "\"" + lease.RoleName.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
                await using var conn = await lease.MigrationDataSource.OpenConnectionAsync();
                await using var grant = new NpgsqlCommand(
                    $"GRANT USAGE ON SCHEMA brew TO {quotedRole}; GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA brew TO {quotedRole};",
                    conn
                );
                await grant.ExecuteNonQueryAsync();
            }

            var services = new ServiceCollection();
            services.AddScoped<BrewBotDbContext>(_ =>
            {
                var builder = new DbContextOptionsBuilder<BrewBotDbContext>().UseNpgsql(
                    lease.RuntimeDataSource
                );
                if (interceptor is not null)
                {
                    builder.AddInterceptors(interceptor);
                }

                return new BrewBotDbContext(builder.Options);
            });
            services.AddScoped<IUnitOfWork>(sp => new EfUnitOfWork(
                sp.GetRequiredService<BrewBotDbContext>(),
                TimeProvider.System
            ));
            var provider = services.BuildServiceProvider();
            return new JournalTestEnv(lease, provider);
        }

        public InventoryReceiptRecoveryStore CreateStore(
            IApplicationActorContext actor,
            TimeProvider clock
        ) => new(actor, this.serviceProvider.GetRequiredService<IServiceScopeFactory>(), clock);

        public async Task<Guid> SeedUserAsync(string displayName)
        {
            var id = Guid.NewGuid();
            await using var conn = await this.lease.RuntimeDataSource.OpenConnectionAsync();
            await using var cmd = new NpgsqlCommand(
                "INSERT INTO brew.app_user (id, display_name, is_admin) VALUES (@id, @name, false)",
                conn
            );
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("name", displayName);
            await cmd.ExecuteNonQueryAsync();
            return id;
        }

        public async Task<long> CountAsync(string table)
        {
            await using var conn = await this.lease.RuntimeDataSource.OpenConnectionAsync();
            await using var cmd = new NpgsqlCommand($"SELECT count(*) FROM {table}", conn);
            return (long)(await cmd.ExecuteScalarAsync())!;
        }

        public async Task<JournalRowSnapshot> ReadRowAsync(Guid entryId)
        {
            await using var conn = await this.lease.RuntimeDataSource.OpenConnectionAsync();
            await using var cmd = new NpgsqlCommand(
                """
                SELECT execution_state,
                       delivery_state,
                       lease_until,
                       receipt_result_json::text,
                       command_error_json::text,
                       delivery_failure_code,
                       updated_at,
                       concurrency_version
                FROM brew.inventory_receipt_journal
                WHERE id = @id
                """,
                conn
            );
            cmd.Parameters.AddWithValue("id", entryId);
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            return new JournalRowSnapshot(
                ExecutionState: reader.GetString(0),
                DeliveryState: reader.GetString(1),
                LeaseUntil: reader.IsDBNull(2)
                    ? null
                    : reader.GetFieldValue<DateTimeOffset>(2).ToUniversalTime(),
                ReceiptResultJson: reader.IsDBNull(3) ? null : reader.GetString(3),
                CommandErrorJson: reader.IsDBNull(4) ? null : reader.GetString(4),
                DeliveryFailureCode: reader.IsDBNull(5) ? null : reader.GetString(5),
                UpdatedAt: reader.GetFieldValue<DateTimeOffset>(6).ToUniversalTime(),
                ConcurrencyVersion: reader.GetInt64(7)
            );
        }

        public async ValueTask DisposeAsync()
        {
            await this.serviceProvider.DisposeAsync();
            await this.lease.DisposeAsync();
        }
    }
}
