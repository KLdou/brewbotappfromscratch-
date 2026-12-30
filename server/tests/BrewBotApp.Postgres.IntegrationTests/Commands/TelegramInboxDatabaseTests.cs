using System.Text.Json;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class TelegramInboxDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private static readonly DateTimeOffset baseTime = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan barrierTimeout = TimeSpan.FromSeconds(10);

    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Competing_same_bot_and_update_inserts_hit_uq_telegram_inbox_delivery_while_other_bot_same_update_succeeds()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("bot-primary");
        var otherBotKey = TelegramInboxTestHarness.UniqueBotKey("bot-secondary");
        var updateId = TelegramInboxTestHarness.NextUpdateId();
        var senderId = TelegramInboxTestHarness.NextSenderId();

        var idA = Guid.NewGuid();
        var idB = Guid.NewGuid();
        var payloadAJson = $$"""{"update_id":{{updateId}},"worker":"A","text":"/status"}""";
        var payloadBJson = $$"""{"update_id":{{updateId}},"worker":"B","text":"/help"}""";

        using var barrier = new Barrier(2);
        using var abortCts = new CancellationTokenSource();

        async Task<(
            Guid RowId,
            string Worker,
            string PayloadJson,
            Exception? Failure
        )> RunInsertAsync(Guid rowId, string worker, string payloadJson)
        {
            await using var db = this.fixture.CreateRuntimeContext();
            using var payload = JsonDocument.Parse(payloadJson);
            try
            {
                db.Set<TelegramInboxRow>()
                    .Add(
                        TelegramInboxTestHarness.CreateReceivedInboxRow(
                            rowId,
                            botKey,
                            updateId,
                            senderId,
                            senderId,
                            TelegramInboxDatabaseTests.baseTime,
                            payload
                        )
                    );
            }
            catch
            {
                abortCts.Cancel();
                throw;
            }

            bool synced;
            try
            {
                synced = barrier.SignalAndWait(
                    TelegramInboxDatabaseTests.barrierTimeout,
                    abortCts.Token
                );
            }
            catch (OperationCanceledException)
            {
                synced = false;
            }

            if (!synced)
            {
                abortCts.Cancel();
                throw new TimeoutException(
                    $"Insert worker {worker} failed to synchronize at barrier within {TelegramInboxDatabaseTests.barrierTimeout}."
                );
            }

            try
            {
                await db.SaveChangesAsync();
                return (rowId, worker, payloadJson, null);
            }
            catch (DbUpdateException ex)
            {
                return (rowId, worker, payloadJson, ex);
            }
        }

        var taskA = Task.Run(() => RunInsertAsync(idA, "A", payloadAJson));
        var taskB = Task.Run(() => RunInsertAsync(idB, "B", payloadBJson));
        var outcomes = await Task.WhenAll(taskA, taskB);

        var winners = outcomes.Where(o => o.Failure is null).ToArray();
        var losers = outcomes.Where(o => o.Failure is not null).ToArray();

        Assert.Single(winners);
        Assert.Single(losers);

        var winner = winners[0];
        var loser = losers[0];

        Assert.IsType<DbUpdateException>(loser.Failure);
        TelegramInboxTestHarness.AssertSqlStateAndConstraint(
            loser.Failure!,
            "23505",
            "uq_telegram_inbox_delivery"
        );

        await using (var verify = this.fixture.CreateRuntimeContext())
        {
            var matching = await verify
                .Set<TelegramInboxRow>()
                .AsNoTracking()
                .Where(row => row.BotKey == botKey && row.UpdateId == updateId)
                .ToListAsync();

            try
            {
                var stored = Assert.Single(matching);
                Assert.Equal(winner.RowId, stored.Id);
                Assert.Equal(TelegramInboxLeaseTransitions.ReceivedStatus, stored.Status);
                Assert.Equal(0, stored.Attempts);
                Assert.Equal(1L, stored.ConcurrencyVersion);
                Assert.NotNull(stored.RawUpdate);
                Assert.Equal(
                    winner.Worker,
                    stored.RawUpdate!.RootElement.GetProperty("worker").GetString()
                );
                Assert.Equal(
                    updateId,
                    stored.RawUpdate.RootElement.GetProperty("update_id").GetInt64()
                );
                using var expectedDoc = JsonDocument.Parse(winner.PayloadJson);
                Assert.Equal(
                    expectedDoc.RootElement.GetProperty("text").GetString(),
                    stored.RawUpdate.RootElement.GetProperty("text").GetString()
                );
            }
            finally
            {
                foreach (var row in matching)
                {
                    row.RawUpdate?.Dispose();
                }
            }
        }

        // Same UpdateId for a different BotKey must be allowed independently.
        var otherBotPayloadJson =
            $$"""{"update_id":{{updateId}},"worker":"other-bot","text":"/ping"}""";
        var otherBotRowId = await TelegramInboxTestHarness.SeedReceivedInboxRowAsync(
            this.fixture,
            otherBotKey,
            updateId,
            senderId,
            senderId,
            TelegramInboxDatabaseTests.baseTime.AddSeconds(1),
            otherBotPayloadJson
        );

        await using (var verify = this.fixture.CreateRuntimeContext())
        {
            var rowsForUpdate = await verify
                .Set<TelegramInboxRow>()
                .AsNoTracking()
                .Where(row =>
                    row.UpdateId == updateId && (row.BotKey == botKey || row.BotKey == otherBotKey)
                )
                .OrderBy(row => row.BotKey)
                .ToListAsync();

            try
            {
                Assert.Equal(2, rowsForUpdate.Count);
                var primaryRow = Assert.Single(rowsForUpdate, r => r.BotKey == botKey);
                var secondaryRow = Assert.Single(rowsForUpdate, r => r.BotKey == otherBotKey);

                Assert.Equal(winner.RowId, primaryRow.Id);
                Assert.Equal(otherBotRowId, secondaryRow.Id);
                Assert.Equal(
                    "other-bot",
                    secondaryRow.RawUpdate!.RootElement.GetProperty("worker").GetString()
                );
            }
            finally
            {
                foreach (var row in rowsForUpdate)
                {
                    row.RawUpdate?.Dispose();
                }
            }
        }
    }

    [Fact]
    public async Task Competing_claims_bind_expiry_takeover_stale_worker_fence_and_revocation_reject_work_in_postgres()
    {
        var senderId = TelegramInboxTestHarness.NextSenderId();
        var botKey = TelegramInboxTestHarness.UniqueBotKey("bot-lease");
        var updateId = TelegramInboxTestHarness.NextUpdateId();

        var seeded = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            senderId,
            TelegramInboxDatabaseTests.baseTime
        );
        var ownerUserId = seeded.UserId!.Value;
        var ownerIdentityId = seeded.IdentityId!.Value;

        var inboxId = await TelegramInboxTestHarness.SeedReceivedInboxRowAsync(
            this.fixture,
            botKey,
            updateId,
            senderId,
            senderId,
            TelegramInboxDatabaseTests.baseTime,
            $$$"""{"update_id":{{{updateId}}},"from":{"id":{{{senderId}}}}}"""
        );

        var claimTime = TelegramInboxDatabaseTests.baseTime.AddSeconds(5);
        var firstLeaseUntil = claimTime.AddSeconds(30);
        var tokenA = Guid.NewGuid();
        var tokenB = Guid.NewGuid();

        using var loadBarrier = new Barrier(2);
        using var saveBarrier = new Barrier(2);
        using var abortCts = new CancellationTokenSource();

        async Task<(
            Guid Token,
            TelegramInboxLeaseFence Fence,
            Exception? Failure
        )> CompeteClaimAsync(Guid workerToken, string workerName)
        {
            await using var db = this.fixture.CreateRuntimeContext();
            TelegramInboxRow row;
            try
            {
                row = await db.Set<TelegramInboxRow>().SingleAsync(x => x.Id == inboxId);
            }
            catch
            {
                abortCts.Cancel();
                throw;
            }

            bool loadSynced;
            try
            {
                loadSynced = loadBarrier.SignalAndWait(
                    TelegramInboxDatabaseTests.barrierTimeout,
                    abortCts.Token
                );
            }
            catch (OperationCanceledException)
            {
                loadSynced = false;
            }

            if (!loadSynced)
            {
                abortCts.Cancel();
                throw new TimeoutException(
                    $"Claim worker {workerName} failed to synchronize after load."
                );
            }

            var claimed = TelegramInboxLeaseTransitions.TryClaim(
                row,
                workerToken,
                claimTime,
                firstLeaseUntil,
                out var fence
            );
            if (!claimed || fence is null)
            {
                abortCts.Cancel();
                throw new Xunit.Sdk.XunitException(
                    $"Expected TryClaim to succeed in memory for worker {workerName}."
                );
            }

            bool saveSynced;
            try
            {
                saveSynced = saveBarrier.SignalAndWait(
                    TelegramInboxDatabaseTests.barrierTimeout,
                    abortCts.Token
                );
            }
            catch (OperationCanceledException)
            {
                saveSynced = false;
            }

            if (!saveSynced)
            {
                abortCts.Cancel();
                throw new TimeoutException(
                    $"Claim worker {workerName} failed to synchronize before save."
                );
            }

            try
            {
                await db.SaveChangesAsync();
                return (workerToken, fence, null);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                return (workerToken, fence, ex);
            }
        }

        var claimOutcomes = await Task.WhenAll(
            Task.Run(() => CompeteClaimAsync(tokenA, "A")),
            Task.Run(() => CompeteClaimAsync(tokenB, "B"))
        );

        var claimWinners = claimOutcomes.Where(x => x.Failure is null).ToArray();
        var claimLosers = claimOutcomes.Where(x => x.Failure is not null).ToArray();

        Assert.Single(claimWinners);
        Assert.Single(claimLosers);
        Assert.IsType<DbUpdateConcurrencyException>(claimLosers[0].Failure);

        var winner = claimWinners[0];

        var afterClaim = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );
        using (afterClaim.RawUpdate)
        {
            Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, afterClaim.Status);
            Assert.Equal(winner.Token, afterClaim.LeaseOwner);
            Assert.Equal(firstLeaseUntil, afterClaim.LeaseUntil);
            Assert.Equal(1, afterClaim.Attempts);
            Assert.Equal(2L, afterClaim.ConcurrencyVersion);
            Assert.Null(afterClaim.VerifiedUserId);
            Assert.Null(afterClaim.ErrorCode);
            Assert.Equal(claimTime, afterClaim.UpdatedAt);
        }

        // Resolve via real TelegramIdentityReadRepository and bind using the winning fence.
        await using var resolverScope = TelegramInboxTestHarness.CreateIdentityResolverScope(
            this.fixture
        );
        var resolver = resolverScope.Resolver;

        var resolvedLink = await resolver.ResolveAsync(senderId);
        Assert.Equal(new TelegramIdentityLink(ownerUserId, ownerIdentityId), resolvedLink);

        var bindTime = claimTime.AddSeconds(2);
        TelegramInboxLeaseFence? boundFence;
        await using (var bindDb = this.fixture.CreateRuntimeContext())
        {
            var row = await bindDb.Set<TelegramInboxRow>().SingleAsync(x => x.Id == inboxId);
            var bound = TelegramInboxLeaseTransitions.TryBind(
                row,
                winner.Fence,
                senderId,
                resolvedLink,
                bindTime,
                out boundFence
            );
            Assert.True(bound);
            Assert.NotNull(boundFence);
            Assert.Equal(3L, boundFence!.ConcurrencyVersion);
            Assert.Equal(winner.Token, boundFence.LeaseToken);
            await bindDb.SaveChangesAsync();
        }

        var afterBind = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );
        using (afterBind.RawUpdate)
        {
            Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, afterBind.Status);
            Assert.Equal(winner.Token, afterBind.LeaseOwner);
            Assert.Equal(firstLeaseUntil, afterBind.LeaseUntil);
            Assert.Equal(ownerUserId, afterBind.VerifiedUserId);
            Assert.Equal(1, afterBind.Attempts);
            Assert.Equal(3L, afterBind.ConcurrencyVersion);
            Assert.Equal(bindTime, afterBind.UpdatedAt);
            Assert.Null(afterBind.ErrorCode);
        }

        // Load a tracked copy representing the old worker holding the bound row before expiry takeover.
        await using var staleOldWorkerDb = this.fixture.CreateRuntimeContext();
        var staleOldWorkerRow = await staleOldWorkerDb
            .Set<TelegramInboxRow>()
            .SingleAsync(x => x.Id == inboxId);

        // Take over at exact expiry boundary; original VerifiedUserId must be preserved.
        var takeoverTime = firstLeaseUntil;
        var secondLeaseUntil = takeoverTime.AddSeconds(30);
        var takeoverToken = Guid.NewGuid();
        TelegramInboxLeaseFence? takeoverFence;

        await using (var takeoverDb = this.fixture.CreateRuntimeContext())
        {
            var row = await takeoverDb.Set<TelegramInboxRow>().SingleAsync(x => x.Id == inboxId);
            var takenOver = TelegramInboxLeaseTransitions.TryClaim(
                row,
                takeoverToken,
                takeoverTime,
                secondLeaseUntil,
                out takeoverFence
            );
            Assert.True(takenOver);
            Assert.NotNull(takeoverFence);
            Assert.Equal(takeoverToken, takeoverFence!.LeaseToken);
            Assert.Equal(4L, takeoverFence.ConcurrencyVersion);
            Assert.Equal(secondLeaseUntil, takeoverFence.LeaseUntil);
            Assert.Equal(ownerUserId, row.VerifiedUserId);
            await takeoverDb.SaveChangesAsync();
        }

        // Old worker cannot replace the new state either against fresh state or via its stale tracked copy.
        var freshAfterTakeover = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );
        using (freshAfterTakeover.RawUpdate)
        {
            Assert.False(
                TelegramInboxLeaseTransitions.TryReject(
                    freshAfterTakeover,
                    boundFence,
                    takeoverTime.AddSeconds(1)
                )
            );
            Assert.False(
                TelegramInboxLeaseTransitions.TryBind(
                    freshAfterTakeover,
                    boundFence,
                    senderId,
                    resolvedLink,
                    takeoverTime.AddSeconds(1),
                    out _
                )
            );
        }

        Assert.True(
            TelegramInboxLeaseTransitions.TryReject(
                staleOldWorkerRow,
                boundFence,
                bindTime.AddSeconds(1)
            )
        );
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            staleOldWorkerDb.SaveChangesAsync()
        );

        var verifiedAfterStaleAttempt = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );
        using (verifiedAfterStaleAttempt.RawUpdate)
        {
            Assert.Equal(
                TelegramInboxLeaseTransitions.ClaimedStatus,
                verifiedAfterStaleAttempt.Status
            );
            Assert.Equal(takeoverToken, verifiedAfterStaleAttempt.LeaseOwner);
            Assert.Equal(secondLeaseUntil, verifiedAfterStaleAttempt.LeaseUntil);
            Assert.Equal(ownerUserId, verifiedAfterStaleAttempt.VerifiedUserId);
            Assert.Equal(2, verifiedAfterStaleAttempt.Attempts);
            Assert.Equal(4L, verifiedAfterStaleAttempt.ConcurrencyVersion);
            Assert.Null(verifiedAfterStaleAttempt.ErrorCode);
        }

        // Revoke allowance in a separate scope; the same resolver instance must now deny.
        var revokeTime = takeoverTime.AddSeconds(3);
        await using (var revokeDb = this.fixture.CreateRuntimeContext())
        {
            var access = await revokeDb
                .Set<TelegramAccessRow>()
                .SingleAsync(x => x.TelegramUserId == senderId);
            access.Allowed = false;
            access.UpdatedAt = revokeTime;
            access.ConcurrencyVersion += 1L;
            await revokeDb.SaveChangesAsync();
        }

        Assert.Null(await resolver.ResolveAsync(senderId));

        // Reject with the current winning fence and verify terminal state + no further claims.
        var rejectTime = takeoverTime.AddSeconds(4);
        await using (var rejectDb = this.fixture.CreateRuntimeContext())
        {
            var row = await rejectDb.Set<TelegramInboxRow>().SingleAsync(x => x.Id == inboxId);
            Assert.True(TelegramInboxLeaseTransitions.TryReject(row, takeoverFence, rejectTime));
            await rejectDb.SaveChangesAsync();
        }

        var afterReject = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );
        using (afterReject.RawUpdate)
        {
            Assert.Equal(TelegramInboxLeaseTransitions.RejectedStatus, afterReject.Status);
            Assert.Null(afterReject.LeaseOwner);
            Assert.Null(afterReject.LeaseUntil);
            Assert.Equal(
                TelegramInboxLeaseTransitions.AccessDeniedErrorCode,
                afterReject.ErrorCode
            );
            Assert.Equal(ownerUserId, afterReject.VerifiedUserId);
            Assert.Equal(2, afterReject.Attempts);
            Assert.Equal(5L, afterReject.ConcurrencyVersion);
            Assert.Equal(rejectTime, afterReject.UpdatedAt);

            Assert.False(
                TelegramInboxLeaseTransitions.TryClaim(
                    afterReject,
                    Guid.NewGuid(),
                    secondLeaseUntil.AddSeconds(10),
                    secondLeaseUntil.AddSeconds(40),
                    out var postRejectFence
                )
            );
            Assert.Null(postRejectFence);
        }
    }

    [Fact]
    public async Task Unlinked_and_archived_senders_are_denied_by_resolver_and_rejected_terminally()
    {
        var t0 = TelegramInboxDatabaseTests.baseTime;

        // 1. Allowed sender with no UserIdentityRow (unlinked).
        var unlinkedAllowedSender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            t0,
            createUser: false,
            createIdentity: false,
            createAccess: true,
            allowed: true
        );

        // 2. Linked active sender with no TelegramAccessRow.
        var missingAllowlistSender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            t0,
            createUser: true,
            createIdentity: true,
            createAccess: false
        );

        // 3. Linked sender with archived UserIdentityRow.
        var archivedIdentitySender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            t0,
            createUser: true,
            createIdentity: true,
            createAccess: true,
            allowed: true,
            identityArchivedAt: t0.AddMinutes(-5)
        );

        // 4. Linked sender with archived AppUserRow.
        var archivedUserSender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            t0,
            createUser: true,
            createIdentity: true,
            createAccess: true,
            allowed: true,
            userArchivedAt: t0.AddMinutes(-5)
        );

        var unknownSenderId = TelegramInboxTestHarness.NextSenderId();

        var deniedSenderIds = new[]
        {
            unlinkedAllowedSender.TelegramUserId,
            missingAllowlistSender.TelegramUserId,
            archivedIdentitySender.TelegramUserId,
            archivedUserSender.TelegramUserId,
            unknownSenderId,
        };

        await using var resolverScope = TelegramInboxTestHarness.CreateIdentityResolverScope(
            this.fixture
        );
        var resolver = resolverScope.Resolver;

        foreach (var deniedSenderId in deniedSenderIds)
        {
            Assert.Null(await resolver.ResolveAsync(deniedSenderId));

            var botKey = TelegramInboxTestHarness.UniqueBotKey("bot-deny");
            var updateId = TelegramInboxTestHarness.NextUpdateId();
            var inboxId = await TelegramInboxTestHarness.SeedReceivedInboxRowAsync(
                this.fixture,
                botKey,
                updateId,
                deniedSenderId,
                deniedSenderId,
                t0
            );

            var claimTime = t0.AddSeconds(5);
            var leaseUntil = claimTime.AddSeconds(30);
            TelegramInboxLeaseFence? claimFence;

            await using (var claimDb = this.fixture.CreateRuntimeContext())
            {
                var row = await claimDb.Set<TelegramInboxRow>().SingleAsync(x => x.Id == inboxId);
                Assert.True(
                    TelegramInboxLeaseTransitions.TryClaim(
                        row,
                        Guid.NewGuid(),
                        claimTime,
                        leaseUntil,
                        out claimFence
                    )
                );
                await claimDb.SaveChangesAsync();
            }

            var rejectTime = claimTime.AddSeconds(1);
            await using (var rejectDb = this.fixture.CreateRuntimeContext())
            {
                var row = await rejectDb.Set<TelegramInboxRow>().SingleAsync(x => x.Id == inboxId);
                Assert.False(
                    TelegramInboxLeaseTransitions.TryBind(
                        row,
                        claimFence,
                        deniedSenderId,
                        identityLink: null,
                        rejectTime,
                        out _
                    )
                );
                Assert.True(TelegramInboxLeaseTransitions.TryReject(row, claimFence, rejectTime));
                await rejectDb.SaveChangesAsync();
            }

            var persisted = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
                this.fixture,
                inboxId
            );
            using (persisted.RawUpdate)
            {
                Assert.Equal(TelegramInboxLeaseTransitions.RejectedStatus, persisted.Status);
                Assert.Equal(
                    TelegramInboxLeaseTransitions.AccessDeniedErrorCode,
                    persisted.ErrorCode
                );
                Assert.Null(persisted.VerifiedUserId);
                Assert.Null(persisted.LeaseOwner);
                Assert.Null(persisted.LeaseUntil);
                Assert.Equal(1, persisted.Attempts);
                Assert.Equal(3L, persisted.ConcurrencyVersion);

                Assert.False(
                    TelegramInboxLeaseTransitions.TryClaim(
                        persisted,
                        Guid.NewGuid(),
                        leaseUntil.AddSeconds(10),
                        leaseUntil.AddSeconds(40),
                        out _
                    )
                );
            }
        }
    }
}
