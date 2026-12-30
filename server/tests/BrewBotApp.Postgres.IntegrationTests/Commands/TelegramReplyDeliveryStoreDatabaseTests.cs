using System.Data.Common;
using System.Diagnostics;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Infrastructure.Telegram;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class TelegramReplyDeliveryStoreDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private static readonly DateTimeOffset baseTime = new(2026, 12, 31, 1, 0, 0, TimeSpan.Zero);

    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Staging_to_real_worker_delivery_succeeds_without_holding_locks_and_writes_single_assistant_message()
    {
        var clock = new AdjustableTimeProvider(TelegramReplyDeliveryStoreDatabaseTests.baseTime);
        await using var seedProvider = this.BuildSlashProvider(clock);
        var staged = await this.StageSampleReplyAsync(seedProvider, clock, "deliv-ok", "/status");

        var pidTracker = new OpenedBackendPidInterceptor();
        await using var provider = this.BuildSlashProvider(clock, interceptor: pidTracker);

        var sentRequests = new List<TelegramPlainTextSendRequest>();
        var heldLocksDuringSend = -1L;
        var observedPidCount = 0;
        var sender = new DelegatePlainTextSender(
            async (request, ct) =>
            {
                sentRequests.Add(request);
                var trackedPids = pidTracker.Snapshot();
                observedPidCount = trackedPids.Length;
                Assert.NotEmpty(trackedPids);
                Assert.All(trackedPids, pid => Assert.True(pid > 0));
                await using var observer =
                    await this.fixture.Lease.RuntimeDataSource.OpenConnectionAsync(ct);
                await using var cmd = new NpgsqlCommand(
                    """
                    SELECT COUNT(*)
                    FROM pg_locks AS l
                    JOIN pg_class AS c ON c.oid = l.relation
                    JOIN pg_namespace AS n ON n.oid = c.relnamespace
                    WHERE n.nspname = 'brew'
                      AND c.relname IN ('telegram_inbox', 'telegram_reply_outbox')
                      AND l.pid = ANY(@pids)
                      AND l.mode IN ('RowExclusiveLock', 'RowShareLock', 'ShareLock', 'ExclusiveLock', 'AccessExclusiveLock')
                    """,
                    observer
                );
                cmd.Parameters.AddWithValue("pids", trackedPids);
                heldLocksDuringSend = (long)(await cmd.ExecuteScalarAsync(ct))!;
                clock.Set(clock.GetUtcNow().AddSeconds(1));
                return new TelegramPlainTextSendResult(TelegramPlainTextSendStatus.Sent, 777_001L);
            }
        );

        var worker = new TelegramReplyDeliveryWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            sender,
            clock
        );

        var sendAt = clock.GetUtcNow().AddSeconds(5).AddTicks(7L);
        var expectedSentMicros = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
            sendAt.AddSeconds(1)
        );
        clock.Set(sendAt);

        var outcome = await worker.TryDeliverAsync(
            staged.BotKey,
            staged.UserMessageId,
            TimeSpan.FromMinutes(2)
        );

        Assert.Equal(TelegramReplyDeliveryOutcome.Sent, outcome);
        Assert.True(observedPidCount > 0);
        Assert.Equal(0L, heldLocksDuringSend);

        var request = Assert.Single(sentRequests);
        Assert.Equal(staged.BotKey, request.BotKey);
        Assert.Equal(staged.TelegramUserId, request.ChatId);
        Assert.Equal(staged.ExpectedReply, request.PlainText);
        Assert.Equal(staged.InboxId, request.CorrelationId);
        Assert.Null(request.ParseMode);
        Assert.True(request.DisableLinkPreviews);

        var outbox = await this.LoadOutboxByMessageAsync(staged.UserMessageId);
        Assert.Equal(nameof(TelegramReplyDeliveryStatus.Sent), outbox.Status);
        Assert.Equal(1, outbox.Attempts);
        Assert.Equal(3L, outbox.ConcurrencyVersion);
        Assert.Null(outbox.LeaseToken);
        Assert.Null(outbox.LeaseUntil);
        Assert.Equal(777_001L, outbox.SentTelegramMessageId);
        Assert.Equal(expectedSentMicros, outbox.UpdatedAt);
        Assert.Equal(staged.ExpectedReply, outbox.PlainText);

        var messages = await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
            this.fixture,
            staged.BotKey
        );
        Assert.Equal(2, messages.Count);
        var assistant = Assert.Single(messages, m => m.Role == "Assistant");
        Assert.NotEqual(staged.UserMessageId, assistant.Id);
        Assert.NotEqual(Guid.Empty, assistant.Id);
        Assert.Equal(staged.OwnerUserId, assistant.UserId);
        Assert.Equal(staged.ConversationId, assistant.ConversationId);
        Assert.Null(assistant.InboxId);
        Assert.Equal("Text", assistant.Kind);
        Assert.Equal(staged.ExpectedReply, assistant.Text);
        Assert.Null(assistant.RawTranscript);
        Assert.Null(assistant.RawTranscriptExpiresAt);
        Assert.Equal(staged.BotKey, assistant.BotKey);
        Assert.Equal(staged.TelegramUserId, assistant.ChatId);
        Assert.Equal(777_001L, assistant.TelegramMessageId);
        Assert.Equal(expectedSentMicros, assistant.CreatedAt);

        // Second delivery attempt sees Sent and does not invoke sender again.
        var replayOutcome = await worker.TryDeliverAsync(
            staged.BotKey,
            staged.UserMessageId,
            TimeSpan.FromMinutes(2)
        );
        Assert.Equal(TelegramReplyDeliveryOutcome.Unavailable, replayOutcome);
        Assert.Single(sentRequests);
    }

    [Fact]
    public async Task Claim_contention_allows_exactly_one_winner_and_reclaim_works_only_at_exact_expiry_boundary()
    {
        var clock = new AdjustableTimeProvider(TelegramReplyDeliveryStoreDatabaseTests.baseTime);
        await using var provider = this.BuildSlashProvider(clock);
        var staged = await this.StageSampleReplyAsync(provider, clock, "deliv-claim", "/status");

        var claimAt = clock.GetUtcNow().AddSeconds(10).AddTicks(3L);
        var expectedClaimMicros = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(claimAt);
        clock.Set(claimAt);

        var barrier = new Barrier(2);
        var tasks = Enumerable
            .Range(0, 2)
            .Select(_ =>
                Task.Run(async () =>
                {
                    await using var scope = provider.CreateAsyncScope();
                    var db = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
                    var store =
                        scope.ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>();
                    Assert.True(
                        barrier.SignalAndWait(TelegramConversationPrivateTestSupport.SyncTimeout)
                    );
                    var fence = await store.TryClaimAsync(
                        staged.BotKey,
                        staged.UserMessageId,
                        TimeSpan.FromMinutes(1)
                    );
                    Assert.Empty(db.ChangeTracker.Entries());
                    return fence;
                })
            )
            .ToArray();

        var results = await Task.WhenAll(tasks);
        var winners = results.Where(f => f is not null).ToArray();
        var winningFence = Assert.Single(winners)!;
        Assert.Equal(staged.UserMessageId, winningFence.MessageId);
        Assert.Equal(2L, winningFence.Version);
        Assert.Equal(expectedClaimMicros.AddMinutes(1), winningFence.LeaseUntil);

        // One microsecond before deadline => cannot reclaim.
        clock.Set(
            winningFence.LeaseUntil.AddTicks(-TelegramInboxLockedRow.PostgresMicrosecondTicks)
        );
        await using (var beforeBoundaryScope = provider.CreateAsyncScope())
        {
            Assert.Null(
                await beforeBoundaryScope
                    .ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>()
                    .TryClaimAsync(staged.BotKey, staged.UserMessageId, TimeSpan.FromMinutes(1))
            );
        }

        // Exact deadline => reclaim succeeds with fresh token and bumped version/attempts.
        clock.Set(winningFence.LeaseUntil);
        TelegramReplyDeliveryLeaseFence? reclaimed;
        await using (var reclaimScope = provider.CreateAsyncScope())
        {
            reclaimed = await reclaimScope
                .ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>()
                .TryClaimAsync(staged.BotKey, staged.UserMessageId, TimeSpan.FromMinutes(1));
            Assert.Empty(
                reclaimScope
                    .ServiceProvider.GetRequiredService<BrewBotDbContext>()
                    .ChangeTracker.Entries()
            );
        }

        Assert.NotNull(reclaimed);
        Assert.NotEqual(winningFence.LeaseToken, reclaimed!.LeaseToken);
        Assert.Equal(3L, reclaimed.Version);

        var outbox = await this.LoadOutboxByMessageAsync(staged.UserMessageId);
        Assert.Equal(2, outbox.Attempts);
        Assert.Equal(3L, outbox.ConcurrencyVersion);
        Assert.Equal(reclaimed.LeaseToken, outbox.LeaseToken);

        // Stale fence from first claim cannot read, suppress, release, or mark sent.
        await using (var staleScope = provider.CreateAsyncScope())
        {
            var store =
                staleScope.ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>();
            var staleRead = await store.ReadForSendAsync(staged.BotKey, winningFence);
            Assert.Equal(TelegramReplyDeliveryReadStatus.Unavailable, staleRead.Status);
            Assert.Null(staleRead.Snapshot);
            Assert.False(await store.TrySuppressAsync(staged.BotKey, winningFence));
            Assert.False(await store.TryReleaseForRetryAsync(staged.BotKey, winningFence));
            Assert.False(await store.TryMarkSentAsync(staged.BotKey, winningFence, 999L));
        }

        // Current reclaimed fence can finalize.
        clock.Set(winningFence.LeaseUntil.AddSeconds(1));
        await using (var currentScope = provider.CreateAsyncScope())
        {
            var store =
                currentScope.ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>();
            Assert.True(await store.TryMarkSentAsync(staged.BotKey, reclaimed, 777_002L));
        }

        var finalOutbox = await this.LoadOutboxByMessageAsync(staged.UserMessageId);
        Assert.Equal(nameof(TelegramReplyDeliveryStatus.Sent), finalOutbox.Status);
        Assert.Equal(4L, finalOutbox.ConcurrencyVersion);
        Assert.Equal(777_002L, finalOutbox.SentTelegramMessageId);
        Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                this.fixture,
                staged.BotKey
            ),
            m => m.Role == "Assistant"
        );
    }

    [Fact]
    public async Task Waiting_across_fence_expiry_fails_closed_without_mutation_or_history()
    {
        var clock = new AdjustableTimeProvider(TelegramReplyDeliveryStoreDatabaseTests.baseTime);
        var interceptor = new SignalOnOutboxForUpdateInterceptor();
        await using var provider = this.BuildSlashProvider(clock, interceptor: interceptor);
        var staged = await this.StageSampleReplyAsync(provider, clock, "deliv-expire", "/status");

        var claimAt = clock.GetUtcNow().AddSeconds(5);
        clock.Set(claimAt);
        TelegramReplyDeliveryLeaseFence fence;
        await using (var claimScope = provider.CreateAsyncScope())
        {
            fence = (
                await claimScope
                    .ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>()
                    .TryClaimAsync(staged.BotKey, staged.UserMessageId, TimeSpan.FromSeconds(30))
            )!;
        }

        var timeout = TelegramConversationPrivateTestSupport.SyncTimeout;
        using var cts = new CancellationTokenSource(timeout * 3);
        using var workerCts = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
        await using var blockerDb = this.fixture.CreateRuntimeContext();
        await using var blockerTx = await blockerDb.Database.BeginTransactionAsync(cts.Token);

        var released = false;
        var completed = false;
        Task<bool>? markSentTask = null;
        try
        {
            var blockerPid = await TelegramReplyDeliveryStoreDatabaseTests.ReadBackendPidAsync(
                blockerDb,
                cts.Token
            );
            _ = await blockerDb.Database.ExecuteSqlInterpolatedAsync(
                $"""
                SELECT id
                FROM brew.telegram_reply_outbox
                WHERE message_id = {staged.UserMessageId}
                FOR UPDATE
                """,
                cts.Token
            );

            var lockReached = interceptor.Arm();
            var workerPidReady = new TaskCompletionSource<int>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            markSentTask = Task.Run(async () =>
            {
                try
                {
                    await using var scope = provider.CreateAsyncScope();
                    var db = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
                    await db.Database.OpenConnectionAsync(workerCts.Token);
                    workerPidReady.TrySetResult(
                        await TelegramReplyDeliveryStoreDatabaseTests.ReadBackendPidAsync(
                            db,
                            workerCts.Token
                        )
                    );
                    var ok = await scope
                        .ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>()
                        .TryMarkSentAsync(staged.BotKey, fence, 777_003L, workerCts.Token);
                    Assert.Empty(db.ChangeTracker.Entries());
                    return ok;
                }
                catch (Exception ex)
                {
                    workerPidReady.TrySetException(ex);
                    lockReached.TrySetException(ex);
                    throw;
                }
            });

            var workerPid = await workerPidReady.Task.WaitAsync(timeout, cts.Token);
            var interceptedPid = await lockReached.Task.WaitAsync(timeout, cts.Token);
            Assert.Equal(workerPid, interceptedPid);

            await TelegramReplyDeliveryStoreDatabaseTests.WaitUntilBlockedByAsync(
                this.fixture.Lease.RuntimeDataSource,
                blockerPid,
                workerPid,
                markSentTask,
                timeout,
                cts.Token
            );

            clock.Set(fence.LeaseUntil);
            await blockerTx.RollbackAsync(cts.Token);
            released = true;

            Assert.False(await markSentTask.WaitAsync(timeout, cts.Token));
            completed = true;
        }
        finally
        {
            interceptor.Clear();
            if (!released)
            {
                await blockerTx.RollbackAsync(CancellationToken.None);
            }

            if (markSentTask is not null && !markSentTask.IsCompleted)
            {
                if (!completed)
                {
                    workerCts.Cancel();
                }

                await markSentTask.WaitAsync(timeout);
            }
        }

        var outboxAfter = await this.LoadOutboxByMessageAsync(staged.UserMessageId);
        Assert.Equal(nameof(TelegramReplyDeliveryStatus.Claimed), outboxAfter.Status);
        Assert.Equal(fence.Version, outboxAfter.ConcurrencyVersion);
        Assert.Null(outboxAfter.SentTelegramMessageId);
        Assert.DoesNotContain(
            await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                this.fixture,
                staged.BotKey
            ),
            m => m.Role == "Assistant"
        );
    }

    [Fact]
    public async Task Forged_fences_wrong_bot_and_non_positive_ids_are_refused_without_body_or_mutation()
    {
        var clock = new AdjustableTimeProvider(TelegramReplyDeliveryStoreDatabaseTests.baseTime);
        await using var provider = this.BuildSlashProvider(clock);
        var staged = await this.StageSampleReplyAsync(provider, clock, "deliv-forged", "/status");

        clock.Set(clock.GetUtcNow().AddSeconds(5));
        TelegramReplyDeliveryLeaseFence fence;
        await using (var claimScope = provider.CreateAsyncScope())
        {
            var store =
                claimScope.ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>();
            Assert.Null(
                await store.TryClaimAsync(
                    "other-bot",
                    staged.UserMessageId,
                    TimeSpan.FromMinutes(1)
                )
            );
            fence = (
                await store.TryClaimAsync(
                    staged.BotKey,
                    staged.UserMessageId,
                    TimeSpan.FromMinutes(1)
                )
            )!;
        }

        var forgedFences = new[]
        {
            fence with
            {
                Version = fence.Version + 1L,
            },
            fence with
            {
                LeaseToken = Guid.NewGuid(),
            },
            fence with
            {
                LeaseUntil = fence.LeaseUntil.AddTicks(1L),
            },
            fence with
            {
                LeaseUntil = fence.LeaseUntil.AddTicks(9L),
            },
            fence with
            {
                LeaseUntil = fence.LeaseUntil.AddTicks(10L),
            },
            fence with
            {
                MessageId = Guid.NewGuid(),
            },
        };

        foreach (var bad in forgedFences)
        {
            await using var scope = provider.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>();
            var read = await store.ReadForSendAsync(staged.BotKey, bad);
            Assert.Equal(TelegramReplyDeliveryReadStatus.Unavailable, read.Status);
            Assert.Null(read.Snapshot);
            Assert.False(await store.TrySuppressAsync(staged.BotKey, bad));
            Assert.False(await store.TryReleaseForRetryAsync(staged.BotKey, bad));
            Assert.False(await store.TryMarkSentAsync(staged.BotKey, bad, 777_010L));
        }

        await using (var wrongBotScope = provider.CreateAsyncScope())
        {
            var store =
                wrongBotScope.ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>();
            var read = await store.ReadForSendAsync("other-bot", fence);
            Assert.Equal(TelegramReplyDeliveryReadStatus.Unavailable, read.Status);
            Assert.Null(read.Snapshot);
            Assert.False(await store.TrySuppressAsync("other-bot", fence));
            Assert.False(await store.TryReleaseForRetryAsync("other-bot", fence));
            Assert.False(await store.TryMarkSentAsync("other-bot", fence, 777_011L));
        }

        await using (var badIdScope = provider.CreateAsyncScope())
        {
            var store =
                badIdScope.ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>();
            Assert.False(await store.TryMarkSentAsync(staged.BotKey, fence, 0L));
            Assert.False(await store.TryMarkSentAsync(staged.BotKey, fence, -1L));
        }

        var outboxAfter = await this.LoadOutboxByMessageAsync(staged.UserMessageId);
        Assert.Equal(nameof(TelegramReplyDeliveryStatus.Claimed), outboxAfter.Status);
        Assert.Equal(fence.Version, outboxAfter.ConcurrencyVersion);
        Assert.DoesNotContain(
            await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                this.fixture,
                staged.BotKey
            ),
            m => m.Role == "Assistant"
        );
    }

    [Fact]
    public async Task Revoked_access_returns_AccessLost_and_suppresses_only_when_denial_persists_while_null_resolver_or_ambiguity_is_Unavailable()
    {
        var clock = new AdjustableTimeProvider(TelegramReplyDeliveryStoreDatabaseTests.baseTime);
        await using var provider = this.BuildSlashProvider(clock);
        var staged = await this.StageSampleReplyAsync(provider, clock, "deliv-access", "/status");

        clock.Set(clock.GetUtcNow().AddSeconds(5));
        TelegramReplyDeliveryLeaseFence fence;
        await using (var claimScope = provider.CreateAsyncScope())
        {
            fence = (
                await claimScope
                    .ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>()
                    .TryClaimAsync(staged.BotKey, staged.UserMessageId, TimeSpan.FromMinutes(2))
            )!;
        }

        // Null resolver result alone must NOT be treated as permanent denial.
        await using (
            var nullResolverProvider = this.BuildSlashProvider(
                clock,
                services =>
                    services.Replace(
                        ServiceDescriptor.Scoped<ITelegramIdentityResolver>(
                            _ => new NullIdentityResolver()
                        )
                    )
            )
        )
        await using (var nullScope = nullResolverProvider.CreateAsyncScope())
        {
            var store = nullScope.ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>();
            var read = await store.ReadForSendAsync(staged.BotKey, fence);
            Assert.Equal(TelegramReplyDeliveryReadStatus.Unavailable, read.Status);
            Assert.Null(read.Snapshot);
            Assert.False(await store.TrySuppressAsync(staged.BotKey, fence));
        }

        // Missing allowlist row is NOT proven permanent denial => Unavailable, never AccessLost.
        await using (var db = this.fixture.CreateRuntimeContext())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                DELETE FROM brew.telegram_access WHERE telegram_user_id = {staged.TelegramUserId}
                """
            );
        }

        await using (var missingScope = provider.CreateAsyncScope())
        {
            var store =
                missingScope.ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>();
            var read = await store.ReadForSendAsync(staged.BotKey, fence);
            Assert.Equal(TelegramReplyDeliveryReadStatus.Unavailable, read.Status);
            Assert.Null(read.Snapshot);
            Assert.False(await store.TrySuppressAsync(staged.BotKey, fence));
        }

        // Insert explicitly revoked single allowlist row => AccessLost.
        await using (var db = this.fixture.CreateRuntimeContext())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO brew.telegram_access (id, telegram_user_id, allowed, created_at, updated_at, concurrency_version)
                VALUES ({Guid.NewGuid()}, {staged.TelegramUserId}, FALSE, {clock.GetUtcNow()}, {clock.GetUtcNow()}, 1)
                """
            );
        }

        await using (var revokedScope = provider.CreateAsyncScope())
        {
            var store =
                revokedScope.ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>();
            var read = await store.ReadForSendAsync(staged.BotKey, fence);
            Assert.Equal(TelegramReplyDeliveryReadStatus.AccessLost, read.Status);
            Assert.Null(read.Snapshot);
            Assert.DoesNotContain(staged.ExpectedReply, read.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain(staged.BotKey, read.ToString(), StringComparison.Ordinal);
        }

        // Race: if allowance is restored before TrySuppressAsync rechecks, suppression must refuse.
        await using (var db = this.fixture.CreateRuntimeContext())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE brew.telegram_access
                SET allowed = TRUE
                WHERE telegram_user_id = {staged.TelegramUserId}
                """
            );
        }

        await using (var raceScope = provider.CreateAsyncScope())
        {
            Assert.False(
                await raceScope
                    .ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>()
                    .TrySuppressAsync(staged.BotKey, fence)
            );
        }

        // Revoke again and confirm TrySuppressAsync transitions to Suppressed.
        await using (var db = this.fixture.CreateRuntimeContext())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE brew.telegram_access
                SET allowed = FALSE
                WHERE telegram_user_id = {staged.TelegramUserId}
                """
            );
        }

        clock.Set(clock.GetUtcNow().AddSeconds(1));
        await using (var suppressScope = provider.CreateAsyncScope())
        {
            var store =
                suppressScope.ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>();
            Assert.True(await store.TrySuppressAsync(staged.BotKey, fence));
            Assert.Empty(
                suppressScope
                    .ServiceProvider.GetRequiredService<BrewBotDbContext>()
                    .ChangeTracker.Entries()
            );
        }

        var suppressed = await this.LoadOutboxByMessageAsync(staged.UserMessageId);
        Assert.Equal(nameof(TelegramReplyDeliveryStatus.Suppressed), suppressed.Status);
        Assert.Equal(3L, suppressed.ConcurrencyVersion);
        Assert.Equal(1, suppressed.Attempts);
        Assert.Null(suppressed.LeaseToken);
        Assert.Null(suppressed.LeaseUntil);
        Assert.Null(suppressed.SentTelegramMessageId);
        Assert.DoesNotContain(
            await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                this.fixture,
                staged.BotKey
            ),
            m => m.Role == "Assistant"
        );
    }

    [Fact]
    public async Task Reassignment_returns_AccessLost_and_Sent_acknowledgement_succeeds_even_after_revocation()
    {
        var clock = new AdjustableTimeProvider(TelegramReplyDeliveryStoreDatabaseTests.baseTime);
        await using var provider = this.BuildSlashProvider(clock);

        // Case 1: Definitive identity reassignment => AccessLost (archive/rekey old identity, link external id to fresh user).
        var reassigned = await this.StageSampleReplyAsync(
            provider,
            clock,
            "deliv-reassign",
            "/status"
        );
        clock.Set(clock.GetUtcNow().AddSeconds(5));
        TelegramReplyDeliveryLeaseFence reassignedFence;
        await using (var claimScope = provider.CreateAsyncScope())
        {
            reassignedFence = (
                await claimScope
                    .ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>()
                    .TryClaimAsync(
                        reassigned.BotKey,
                        reassigned.UserMessageId,
                        TimeSpan.FromMinutes(2)
                    )
            )!;
        }

        var externalUserId = reassigned.TelegramUserId.ToString(
            System.Globalization.CultureInfo.InvariantCulture
        );
        var reassignedUserId = Guid.NewGuid();
        var nowUtc = clock.GetUtcNow();
        await using (var db = this.fixture.CreateRuntimeContext())
        {
            db.Set<AppUserRow>()
                .Add(
                    new AppUserRow
                    {
                        Id = reassignedUserId,
                        CreatedAt = nowUtc,
                        UpdatedAt = nowUtc,
                        ConcurrencyVersion = 1L,
                    }
                );
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE brew.user_identity
                SET external_user_id = {$"archived-{externalUserId}"}, archived_at = {nowUtc}
                WHERE id = {reassigned.IdentityId}
                """
            );
            db.Set<UserIdentityRow>()
                .Add(
                    new UserIdentityRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = reassignedUserId,
                        Provider = TelegramIdentityReadRepository.TelegramProvider,
                        ExternalUserId = externalUserId,
                        TelegramChatId = reassigned.TelegramUserId,
                        CreatedAt = nowUtc,
                        UpdatedAt = nowUtc,
                        ConcurrencyVersion = 1L,
                    }
                );
            await db.SaveChangesAsync();
        }

        await using (var checkScope = provider.CreateAsyncScope())
        {
            var read = await checkScope
                .ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>()
                .ReadForSendAsync(reassigned.BotKey, reassignedFence);
            Assert.Equal(TelegramReplyDeliveryReadStatus.AccessLost, read.Status);
            Assert.Null(read.Snapshot);
        }

        // Case 2: Subsequent revocation must NOT undo acknowledging an actual send.
        var sentAfterRevoke = await this.StageSampleReplyAsync(
            provider,
            clock,
            "deliv-ack-rev",
            "/status"
        );
        clock.Set(clock.GetUtcNow().AddSeconds(5));
        TelegramReplyDeliveryLeaseFence ackFence;
        await using (var claimScope = provider.CreateAsyncScope())
        {
            ackFence = (
                await claimScope
                    .ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>()
                    .TryClaimAsync(
                        sentAfterRevoke.BotKey,
                        sentAfterRevoke.UserMessageId,
                        TimeSpan.FromMinutes(2)
                    )
            )!;
        }

        await using (var db = this.fixture.CreateRuntimeContext())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE brew.telegram_access
                SET allowed = FALSE
                WHERE telegram_user_id = {sentAfterRevoke.TelegramUserId}
                """
            );
        }

        await using (var ackScope = provider.CreateAsyncScope())
        {
            Assert.True(
                await ackScope
                    .ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>()
                    .TryMarkSentAsync(sentAfterRevoke.BotKey, ackFence, 777_020L)
            );
        }

        var ackOutbox = await this.LoadOutboxByMessageAsync(sentAfterRevoke.UserMessageId);
        Assert.Equal(nameof(TelegramReplyDeliveryStatus.Sent), ackOutbox.Status);
        Assert.Equal(777_020L, ackOutbox.SentTelegramMessageId);
        Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                this.fixture,
                sentAfterRevoke.BotKey
            ),
            m => m.Role == "Assistant"
        );
    }

    [Fact]
    public async Task Release_for_retry_and_concurrent_or_repeated_acknowledgement_preserve_single_assistant_history()
    {
        var clock = new AdjustableTimeProvider(TelegramReplyDeliveryStoreDatabaseTests.baseTime);
        await using var provider = this.BuildSlashProvider(clock);
        var staged = await this.StageSampleReplyAsync(
            provider,
            clock,
            "deliv-retry-ack",
            "/status"
        );

        // Attempt 1: claim and release for retry.
        clock.Set(clock.GetUtcNow().AddSeconds(5));
        TelegramReplyDeliveryLeaseFence fence1;
        await using (var s1 = provider.CreateAsyncScope())
        {
            fence1 = (
                await s1
                    .ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>()
                    .TryClaimAsync(staged.BotKey, staged.UserMessageId, TimeSpan.FromMinutes(2))
            )!;
        }

        clock.Set(clock.GetUtcNow().AddSeconds(1));
        await using (var relScope = provider.CreateAsyncScope())
        {
            Assert.True(
                await relScope
                    .ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>()
                    .TryReleaseForRetryAsync(staged.BotKey, fence1)
            );
        }

        var afterRelease = await this.LoadOutboxByMessageAsync(staged.UserMessageId);
        Assert.Equal(nameof(TelegramReplyDeliveryStatus.Pending), afterRelease.Status);
        Assert.Equal(1, afterRelease.Attempts);
        Assert.Equal(3L, afterRelease.ConcurrencyVersion);
        Assert.Null(afterRelease.LeaseToken);
        Assert.Null(afterRelease.LeaseUntil);
        Assert.DoesNotContain(
            await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                this.fixture,
                staged.BotKey
            ),
            m => m.Role == "Assistant"
        );

        // Attempt 2: reclaim and run concurrent TryMarkSentAsync calls with the same live fence.
        clock.Set(clock.GetUtcNow().AddSeconds(1));
        TelegramReplyDeliveryLeaseFence fence2;
        await using (var s2 = provider.CreateAsyncScope())
        {
            fence2 = (
                await s2
                    .ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>()
                    .TryClaimAsync(staged.BotKey, staged.UserMessageId, TimeSpan.FromMinutes(2))
            )!;
        }

        var barrier = new Barrier(2);
        var ackResults = await Task.WhenAll(
            Enumerable
                .Range(0, 2)
                .Select(_ =>
                    Task.Run(async () =>
                    {
                        await using var scope = provider.CreateAsyncScope();
                        var db = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
                        var store =
                            scope.ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>();
                        Assert.True(
                            barrier.SignalAndWait(
                                TelegramConversationPrivateTestSupport.SyncTimeout
                            )
                        );
                        var ok = await store.TryMarkSentAsync(staged.BotKey, fence2, 777_030L);
                        Assert.Empty(db.ChangeTracker.Entries());
                        return ok;
                    })
                )
        );

        Assert.Single(ackResults, ok => ok);
        Assert.Single(ackResults, ok => !ok);

        // Repeated acknowledgement returns false.
        await using (var repeatScope = provider.CreateAsyncScope())
        {
            Assert.False(
                await repeatScope
                    .ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>()
                    .TryMarkSentAsync(staged.BotKey, fence2, 777_030L)
            );
        }

        var finalOutbox = await this.LoadOutboxByMessageAsync(staged.UserMessageId);
        Assert.Equal(nameof(TelegramReplyDeliveryStatus.Sent), finalOutbox.Status);
        Assert.Equal(2, finalOutbox.Attempts);
        Assert.Equal(5L, finalOutbox.ConcurrencyVersion);
        Assert.Equal(777_030L, finalOutbox.SentTelegramMessageId);
        Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                this.fixture,
                staged.BotKey
            ),
            m => m.Role == "Assistant"
        );
    }

    [Fact]
    public async Task Snapshot_redacts_sensitive_fields_and_cancellation_rolls_back_without_history()
    {
        var clock = new AdjustableTimeProvider(TelegramReplyDeliveryStoreDatabaseTests.baseTime);
        await using var provider = this.BuildSlashProvider(clock);
        var staged = await this.StageSampleReplyAsync(provider, clock, "deliv-cancel", "/status");

        clock.Set(clock.GetUtcNow().AddSeconds(5));
        TelegramReplyDeliveryLeaseFence fence;
        await using (var claimScope = provider.CreateAsyncScope())
        {
            fence = (
                await claimScope
                    .ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>()
                    .TryClaimAsync(staged.BotKey, staged.UserMessageId, TimeSpan.FromMinutes(2))
            )!;
        }

        await using (var readScope = provider.CreateAsyncScope())
        {
            var read = await readScope
                .ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>()
                .ReadForSendAsync(staged.BotKey, fence);
            Assert.Equal(TelegramReplyDeliveryReadStatus.Ready, read.Status);
            Assert.NotNull(read.Snapshot);
            var formatted = read.ToString();
            Assert.DoesNotContain(staged.BotKey, formatted, StringComparison.Ordinal);
            Assert.DoesNotContain(staged.ExpectedReply, formatted, StringComparison.Ordinal);
            Assert.DoesNotContain(fence.LeaseToken.ToString(), formatted, StringComparison.Ordinal);
            Assert.DoesNotContain(
                staged.TelegramUserId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                formatted,
                StringComparison.Ordinal
            );
        }

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await using (var cancelScope = provider.CreateAsyncScope())
        {
            var db = cancelScope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
            var store =
                cancelScope.ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                store.TryMarkSentAsync(staged.BotKey, fence, 777_040L, cts.Token)
            );
            Assert.Empty(db.ChangeTracker.Entries());
        }

        var outboxAfter = await this.LoadOutboxByMessageAsync(staged.UserMessageId);
        Assert.Equal(nameof(TelegramReplyDeliveryStatus.Claimed), outboxAfter.Status);
        Assert.Equal(fence.Version, outboxAfter.ConcurrencyVersion);
        Assert.DoesNotContain(
            await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                this.fixture,
                staged.BotKey
            ),
            m => m.Role == "Assistant"
        );
    }

    private async Task<StagedFixture> StageSampleReplyAsync(
        ServiceProvider provider,
        AdjustableTimeProvider clock,
        string prefix,
        string text
    )
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey(prefix);
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            clock.GetUtcNow()
        );
        var updateId = TelegramInboxTestHarness.NextUpdateId();
        var tgMessageId = TelegramInboxTestHarness.NextUpdateId();

        TelegramInboxReceiveReceipt received;
        await using (var receiveScope = provider.CreateAsyncScope())
        {
            received = await receiveScope
                .ServiceProvider.GetRequiredService<ITelegramInboxReceiver>()
                .ReceiveAsync(
                    new TelegramInboxReceiveRequest(
                        botKey,
                        updateId,
                        sender.TelegramUserId,
                        sender.TelegramUserId,
                        tgMessageId,
                        text
                    )
                );
        }

        clock.Set(clock.GetUtcNow().AddSeconds(1));
        var processor = provider.GetRequiredService<TelegramPrivateSlashProcessor>();
        Assert.True(
            await processor.TryProcessAndStageAsync(
                botKey,
                received.InboxId,
                TimeSpan.FromMinutes(2),
                target: null,
                inventoryGroupEnabled: true
            )
        );

        var userMessage = Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                this.fixture,
                botKey
            )
        );
        var outbox = await this.LoadOutboxByMessageAsync(userMessage.Id);
        return new StagedFixture(
            botKey,
            sender.TelegramUserId,
            sender.UserId!.Value,
            sender.IdentityId!.Value,
            received.InboxId,
            userMessage.ConversationId,
            userMessage.Id,
            outbox.PlainText
        );
    }

    private async Task<TelegramReplyOutboxRow> LoadOutboxByMessageAsync(Guid messageId)
    {
        await using var db = this.fixture.CreateRuntimeContext();
        return await db.Set<TelegramReplyOutboxRow>()
            .AsNoTracking()
            .SingleAsync(row => row.MessageId == messageId);
    }

    private ServiceProvider BuildSlashProvider(
        TimeProvider clock,
        Action<IServiceCollection>? configure = null,
        IInterceptor? interceptor = null
    )
    {
        var services = new ServiceCollection();
        services.AddSingleton(clock);
        services.AddBrewBotApplication();
        services.AddBrewBotPersistence(
            "Host=unused.invalid;Database=unused_override;Username=unused"
        );
        var optionsBuilder = new DbContextOptionsBuilder<BrewBotDbContext>().UseNpgsql(
            this.fixture.Lease.RuntimeDataSource
        );
        if (interceptor is not null)
        {
            optionsBuilder.AddInterceptors(interceptor);
        }

        var options = optionsBuilder.Options;
        services.RemoveAll<DbContextOptions<BrewBotDbContext>>();
        services.RemoveAll<DbContextOptions>();
        services.RemoveAll<BrewBotDbContext>();
        services.AddScoped(sp => new BrewBotDbContext(
            options,
            sp.GetRequiredService<TimeProvider>()
        ));
        services.AddTelegramSlashReads();
        configure?.Invoke(services);
        return services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
    }

    private static async Task<int> ReadBackendPidAsync(
        BrewBotDbContext context,
        CancellationToken cancellationToken
    )
    {
        await using var command = new NpgsqlCommand(
            "SELECT pg_backend_pid()",
            (NpgsqlConnection)context.Database.GetDbConnection()
        );
        return (int)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task WaitUntilBlockedByAsync(
        NpgsqlDataSource runtimeDataSource,
        int blockerPid,
        int blockedPid,
        Task blockedTask,
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        var timer = Stopwatch.StartNew();
        await using var observer = await runtimeDataSource.OpenConnectionAsync(cancellationToken);
        while (timer.Elapsed < timeout)
        {
            await using var command = new NpgsqlCommand(
                "SELECT @blocker_pid = ANY(pg_blocking_pids(@blocked_pid))",
                observer
            );
            command.Parameters.AddWithValue("blocker_pid", blockerPid);
            command.Parameters.AddWithValue("blocked_pid", blockedPid);
            if ((bool)(await command.ExecuteScalarAsync(cancellationToken))!)
            {
                return;
            }

            if (blockedTask.IsCompleted)
            {
                await blockedTask;
                throw new InvalidOperationException(
                    $"Delivery worker backend {blockedPid} completed without blocking on backend {blockerPid}."
                );
            }

            await Task.Delay(TimeSpan.FromMilliseconds(25), cancellationToken);
        }

        throw new TimeoutException(
            $"PostgreSQL did not report backend {blockedPid} blocked by backend {blockerPid} within {timeout}."
        );
    }

    private sealed record StagedFixture(
        string BotKey,
        long TelegramUserId,
        Guid OwnerUserId,
        Guid IdentityId,
        Guid InboxId,
        Guid ConversationId,
        Guid UserMessageId,
        string ExpectedReply
    );

    private sealed class AdjustableTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        private long utcTicks = initialUtcNow.UtcTicks;

        public void Set(DateTimeOffset value) =>
            Interlocked.Exchange(ref this.utcTicks, value.UtcTicks);

        public override DateTimeOffset GetUtcNow() =>
            new(Interlocked.Read(ref this.utcTicks), TimeSpan.Zero);
    }

    private sealed class DelegatePlainTextSender(
        Func<
            TelegramPlainTextSendRequest,
            CancellationToken,
            Task<TelegramPlainTextSendResult>
        > handler
    ) : ITelegramPlainTextSender
    {
        public Task<TelegramPlainTextSendResult> SendPlainTextAsync(
            TelegramPlainTextSendRequest request,
            CancellationToken cancellationToken = default
        ) => handler(request, cancellationToken);
    }

    private sealed class NullIdentityResolver : ITelegramIdentityResolver
    {
        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult<TelegramIdentityLink?>(null);
    }

    private sealed class OpenedBackendPidInterceptor : DbConnectionInterceptor
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<int, byte> pids = new();

        public int[] Snapshot() => [.. this.pids.Keys];

        public override Task ConnectionOpenedAsync(
            DbConnection connection,
            ConnectionEndEventData eventData,
            CancellationToken cancellationToken = default
        )
        {
            if (connection is NpgsqlConnection npgsql && npgsql.ProcessID > 0)
            {
                this.pids.TryAdd(npgsql.ProcessID, 0);
            }

            return Task.CompletedTask;
        }
    }

    private sealed class SignalOnOutboxForUpdateInterceptor : DbCommandInterceptor
    {
        private TaskCompletionSource<int>? pendingSignal;

        public TaskCompletionSource<int> Arm()
        {
            var signal = new TaskCompletionSource<int>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            Interlocked.Exchange(ref this.pendingSignal, signal);
            return signal;
        }

        public void Clear() => Interlocked.Exchange(ref this.pendingSignal, null);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            if (
                command.CommandText.Contains(
                    "FROM brew.telegram_reply_outbox",
                    StringComparison.OrdinalIgnoreCase
                ) && command.CommandText.Contains("FOR UPDATE", StringComparison.OrdinalIgnoreCase)
            )
            {
                var signal = Interlocked.Exchange(ref this.pendingSignal, null);
                if (signal is not null)
                {
                    var pid = command.Connection is NpgsqlConnection npgsql ? npgsql.ProcessID : 0;
                    signal.TrySetResult(pid);
                }
            }

            return ValueTask.FromResult(result);
        }
    }
}
