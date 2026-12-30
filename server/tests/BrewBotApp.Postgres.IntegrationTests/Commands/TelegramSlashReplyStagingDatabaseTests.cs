using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Communication.BrewDay;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Communication.Turns;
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

public sealed class TelegramSlashReplyStagingDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private static readonly DateTimeOffset baseTime = new(2026, 12, 30, 19, 0, 0, TimeSpan.Zero);

    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task TryProcessAndStageAsync_stages_one_exact_pending_reply_marks_inbox_processed_and_blocks_re_stage()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("stage-ok");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramSlashReplyStagingDatabaseTests.baseTime
        );
        var updateId = TelegramInboxTestHarness.NextUpdateId();
        var clock = new AdjustableTimeProvider(TelegramSlashReplyStagingDatabaseTests.baseTime);
        var modelResolved = false;

        await using var provider = this.BuildSlashProvider(
            clock,
            services =>
                services.AddScoped<IInventoryTextTurnModel>(_ =>
                {
                    modelResolved = true;
                    throw new InvalidOperationException("DI model must never be resolved.");
                })
        );

        Assert.Null(provider.GetService<ITelegramPlainTextSender>());

        clock.Set(TelegramSlashReplyStagingDatabaseTests.baseTime.AddSeconds(1));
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
                        TelegramMessageId: 810_001L,
                        Text: "/status"
                    )
                );
        }

        var stageAt = TelegramSlashReplyStagingDatabaseTests.baseTime.AddSeconds(5).AddTicks(7L);
        var expectedMicros = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(stageAt);
        clock.Set(stageAt);

        var processor = provider.GetRequiredService<TelegramPrivateSlashProcessor>();
        var staged = await processor.TryProcessAndStageAsync(
            botKey,
            received.InboxId,
            TimeSpan.FromMinutes(2),
            target: null,
            inventoryGroupEnabled: true
        );

        Assert.True(staged);
        Assert.False(modelResolved);

        var messages = await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
            this.fixture,
            botKey
        );
        var userMessage = Assert.Single(messages);
        Assert.Equal("User", userMessage.Role);
        Assert.Equal("Text", userMessage.Kind);
        Assert.DoesNotContain(messages, m => m.Role == "Assistant");

        var expectedReply = TelegramSlashReplyFormatter.TryFormat(
            received.InboxId,
            BrewDaySlashRouteResult.FromBrewDayRead(
                new BrewDayReadResult(BrewDayReadOutcome.SessionSelectionRequired, received.InboxId)
            )
        );
        Assert.NotNull(expectedReply);

        var outboxRow = Assert.Single(await this.LoadOutboxByUserAsync(sender.UserId!.Value));
        Assert.NotEqual(Guid.Empty, outboxRow.Id);
        Assert.Equal(sender.UserId.Value, outboxRow.UserId);
        Assert.Equal(userMessage.Id, outboxRow.MessageId);
        Assert.Equal(expectedReply, outboxRow.PlainText);
        Assert.Equal(nameof(TelegramReplyDeliveryStatus.Pending), outboxRow.Status);
        Assert.Equal(0, outboxRow.Attempts);
        Assert.Null(outboxRow.LeaseToken);
        Assert.Null(outboxRow.LeaseUntil);
        Assert.Null(outboxRow.SentTelegramMessageId);
        Assert.Equal(expectedMicros, outboxRow.CreatedAt);
        Assert.Equal(expectedMicros, outboxRow.UpdatedAt);
        Assert.Equal(1L, outboxRow.ConcurrencyVersion);

        var inboxAfter = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            received.InboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ProcessedStatus, inboxAfter.Status);
        Assert.Equal(sender.UserId.Value, inboxAfter.VerifiedUserId);
        Assert.Null(inboxAfter.LeaseOwner);
        Assert.Null(inboxAfter.LeaseUntil);
        Assert.Null(inboxAfter.ErrorCode);
        Assert.Equal(1, inboxAfter.Attempts);
        Assert.Equal(4L, inboxAfter.ConcurrencyVersion);
        Assert.Equal(expectedMicros, inboxAfter.UpdatedAt);

        // Retry after processed cannot re-stage or replace.
        clock.Set(expectedMicros.AddMinutes(5));
        Assert.False(
            await processor.TryProcessAndStageAsync(
                botKey,
                received.InboxId,
                TimeSpan.FromMinutes(2),
                target: null,
                inventoryGroupEnabled: true
            )
        );
        var outboxAfterRetry = Assert.Single(await this.LoadOutboxByUserAsync(sender.UserId.Value));
        Assert.Equal(outboxRow.Id, outboxAfterRetry.Id);
        Assert.Equal(outboxRow.PlainText, outboxAfterRetry.PlainText);
        Assert.Equal(1L, outboxAfterRetry.ConcurrencyVersion);
    }

    [Theory]
    [InlineData(nameof(TelegramReplyDeliveryStatus.Pending))]
    [InlineData(nameof(TelegramReplyDeliveryStatus.Sent))]
    [InlineData(nameof(TelegramReplyDeliveryStatus.Suppressed))]
    public async Task Duplicate_waits_for_original_outcome_then_completes_without_restaging_or_resurrecting(
        string outboxStatus
    )
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey($"dup-{outboxStatus}");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramSlashReplyStagingDatabaseTests.baseTime
        );
        const long tgMessageId = 810_101L;
        var clock = new AdjustableTimeProvider(TelegramSlashReplyStagingDatabaseTests.baseTime);
        await using var provider = this.BuildSlashProvider(clock);

        var (origInboxId, _, origBind, _) = await this.ReceiveClaimAndBindAsync(
            provider,
            clock,
            botKey,
            sender.TelegramUserId,
            tgMessageId,
            "/status"
        );
        var (dupInboxId, _, dupBind, _) = await this.ReceiveClaimAndBindAsync(
            provider,
            clock,
            botKey,
            sender.TelegramUserId,
            tgMessageId,
            "/status"
        );

        TelegramConversationAppendReceipt? origAppend;
        await using (var origAppendScope = provider.CreateAsyncScope())
        {
            origAppend = await origAppendScope
                .ServiceProvider.GetRequiredService<ITelegramConversationAppendRepository>()
                .TryAppendPrivateAsync(botKey, origBind);
        }

        TelegramConversationAppendReceipt? dupAppend;
        await using (var dupAppendScope = provider.CreateAsyncScope())
        {
            dupAppend = await dupAppendScope
                .ServiceProvider.GetRequiredService<ITelegramConversationAppendRepository>()
                .TryAppendPrivateAsync(botKey, dupBind);
        }

        Assert.NotNull(origAppend);
        Assert.NotNull(dupAppend);
        Assert.Equal(TelegramConversationAppendDisposition.Inserted, origAppend!.Disposition);
        Assert.Equal(TelegramConversationAppendDisposition.DuplicateUpdate, dupAppend!.Disposition);

        // Before original outcome exists => false, duplicate stays Claimed and retryable.
        await using (var earlyDupScope = provider.CreateAsyncScope())
        {
            var store =
                earlyDupScope.ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>();
            Assert.False(await store.TryCompleteDuplicateAsync(botKey, dupBind, dupAppend));
            Assert.Empty(
                earlyDupScope
                    .ServiceProvider.GetRequiredService<BrewBotDbContext>()
                    .ChangeTracker.Entries()
            );
        }

        var dupBeforeOutcome = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            dupInboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, dupBeforeOutcome.Status);

        // Stage original reply.
        await using (var stageScope = provider.CreateAsyncScope())
        {
            var store =
                stageScope.ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>();
            Assert.True(
                await store.TryStageAsync(botKey, origBind, origAppend, "Original reply text")
            );
        }

        // Optionally advance original outbox to Sent or Suppressed.
        if (outboxStatus != nameof(TelegramReplyDeliveryStatus.Pending))
        {
            await using var db = this.fixture.CreateRuntimeContext();
            var outbox = await db.Set<TelegramReplyOutboxRow>()
                .SingleAsync(row => row.MessageId == origAppend.MessageId);
            outbox.Status = outboxStatus;
            outbox.Attempts = 1;
            outbox.LeaseToken = null;
            outbox.LeaseUntil = null;
            outbox.SentTelegramMessageId =
                outboxStatus == nameof(TelegramReplyDeliveryStatus.Sent) ? 9001L : null;
            outbox.UpdatedAt = TelegramSlashReplyStagingDatabaseTests.baseTime.AddSeconds(20);
            outbox.ConcurrencyVersion += 1L;
            await db.SaveChangesAsync();
        }

        // Complete duplicate after original outcome.
        await using (var dupScope = provider.CreateAsyncScope())
        {
            var store =
                dupScope.ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>();
            Assert.True(await store.TryCompleteDuplicateAsync(botKey, dupBind, dupAppend));
            Assert.Empty(
                dupScope
                    .ServiceProvider.GetRequiredService<BrewBotDbContext>()
                    .ChangeTracker.Entries()
            );
        }

        var dupAfter = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            dupInboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ProcessedStatus, dupAfter.Status);
        Assert.Null(dupAfter.LeaseOwner);
        Assert.Null(dupAfter.LeaseUntil);
        Assert.Null(dupAfter.ErrorCode);
        Assert.Equal(4L, dupAfter.ConcurrencyVersion);

        var origAfter = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            origInboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ProcessedStatus, origAfter.Status);

        var outboxAfter = Assert.Single(await this.LoadOutboxByUserAsync(sender.UserId!.Value));
        Assert.Equal(outboxStatus, outboxAfter.Status);
        Assert.Equal("Original reply text", outboxAfter.PlainText);
        Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                this.fixture,
                botKey
            )
        );
    }

    [Fact]
    public async Task Concurrent_TryProcessAndStageAsync_contenders_stage_one_exact_reply_and_finish_without_double_dispatch()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("stage-race");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramSlashReplyStagingDatabaseTests.baseTime
        );
        const long sharedMessageId = 810_201L;
        var clock = new AdjustableTimeProvider(TelegramSlashReplyStagingDatabaseTests.baseTime);
        using var appendBarrier = new Barrier(2);
        var dispatched = new ConcurrentBag<Guid>();

        await using var provider = this.BuildSlashProvider(
            clock,
            services =>
            {
                services.Replace(
                    ServiceDescriptor.Scoped<ITelegramConversationAppendRepository>(
                        sp => new BarrierAppendRepository(
                            ActivatorUtilities.CreateInstance<TelegramConversationAppendRepository>(
                                sp
                            ),
                            appendBarrier
                        )
                    )
                );
                services.Replace(
                    ServiceDescriptor.Scoped<ITelegramSlashDispatcher>(
                        sp => new RecordingSlashDispatcher(
                            new TelegramSlashDispatcher(
                                sp.GetRequiredService<ITelegramIdentityResolver>(),
                                sp.GetRequiredService<IApplicationActorContext>(),
                                sp.GetRequiredService<IBrewDaySlashRouter>()
                            ),
                            dispatched
                        )
                    )
                );
            }
        );

        clock.Set(TelegramSlashReplyStagingDatabaseTests.baseTime.AddSeconds(1));
        TelegramInboxReceiveReceipt rxA;
        TelegramInboxReceiveReceipt rxB;
        await using (var receiveScope = provider.CreateAsyncScope())
        {
            var receiver =
                receiveScope.ServiceProvider.GetRequiredService<ITelegramInboxReceiver>();
            rxA = await receiver.ReceiveAsync(
                new TelegramInboxReceiveRequest(
                    botKey,
                    TelegramInboxTestHarness.NextUpdateId(),
                    sender.TelegramUserId,
                    sender.TelegramUserId,
                    sharedMessageId,
                    Text: "/status"
                )
            );
            rxB = await receiver.ReceiveAsync(
                new TelegramInboxReceiveRequest(
                    botKey,
                    TelegramInboxTestHarness.NextUpdateId(),
                    sender.TelegramUserId,
                    sender.TelegramUserId,
                    sharedMessageId,
                    Text: "/status"
                )
            );
        }

        clock.Set(TelegramSlashReplyStagingDatabaseTests.baseTime.AddSeconds(5));
        var processor = provider.GetRequiredService<TelegramPrivateSlashProcessor>();
        var results = await Task.WhenAll(
            Task.Run(() =>
                processor.TryProcessAndStageAsync(
                    botKey,
                    rxA.InboxId,
                    TimeSpan.FromMinutes(2),
                    null,
                    true
                )
            ),
            Task.Run(() =>
                processor.TryProcessAndStageAsync(
                    botKey,
                    rxB.InboxId,
                    TimeSpan.FromMinutes(2),
                    null,
                    true
                )
            )
        );

        Assert.Contains(true, results);
        Assert.Single(dispatched);
        var outbox = Assert.Single(await this.LoadOutboxByUserAsync(sender.UserId!.Value));
        Assert.Equal(nameof(TelegramReplyDeliveryStatus.Pending), outbox.Status);
        Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                this.fixture,
                botKey
            )
        );
    }

    [Fact]
    public async Task TryStageAsync_rolls_back_on_exact_expiry_cutoff_and_on_cancellation_and_preserves_headroom_once()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("stage-cutoff");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramSlashReplyStagingDatabaseTests.baseTime
        );
        var clock = new AdjustableTimeProvider(TelegramSlashReplyStagingDatabaseTests.baseTime);
        var expiryInterceptor = new AdvanceClockBeforeOutboxInsertInterceptor(clock);

        await using var provider = this.BuildSlashProvider(clock, interceptor: expiryInterceptor);
        var (inboxId, _, bindReceipt, _) = await this.ReceiveClaimAndBindAsync(
            provider,
            clock,
            botKey,
            sender.TelegramUserId,
            810_301L,
            "/status"
        );

        TelegramConversationAppendReceipt? appendReceipt;
        await using (var appendScope = provider.CreateAsyncScope())
        {
            appendReceipt = await appendScope
                .ServiceProvider.GetRequiredService<ITelegramConversationAppendRepository>()
                .TryAppendPrivateAsync(botKey, bindReceipt);
        }

        Assert.NotNull(appendReceipt);

        // Advance clock to exact LeaseUntil right before outbox INSERT hits PostgreSQL.
        expiryInterceptor.AdvanceTo(bindReceipt.Fence.LeaseUntil);
        await using (var expireScope = provider.CreateAsyncScope())
        {
            var store =
                expireScope.ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>();
            Assert.False(await store.TryStageAsync(botKey, bindReceipt, appendReceipt!, "Reply"));
            Assert.Empty(
                expireScope
                    .ServiceProvider.GetRequiredService<BrewBotDbContext>()
                    .ChangeTracker.Entries()
            );
        }

        Assert.Empty(await this.LoadOutboxByUserAsync(sender.UserId!.Value));
        var stillClaimed = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, stillClaimed.Status);

        // Cancellation propagates without persisting.
        expiryInterceptor.Clear();
        clock.Set(bindReceipt.Fence.LeaseUntil.AddSeconds(-10));
        using (var cts = new CancellationTokenSource())
        {
            cts.Cancel();
            await using var cancelScope = provider.CreateAsyncScope();
            var store =
                cancelScope.ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                store.TryStageAsync(botKey, bindReceipt, appendReceipt!, "Reply", cts.Token)
            );
        }

        Assert.Empty(await this.LoadOutboxByUserAsync(sender.UserId.Value));

        // Exact concurrency headroom (long.MaxValue - 1 -> long.MaxValue) without double bump.
        await using (var db = this.fixture.CreateRuntimeContext())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE brew.telegram_inbox
                SET concurrency_version = {long.MaxValue - 1L}
                WHERE id = {inboxId}
                """
            );
        }

        var headroomBind = bindReceipt with
        {
            Fence = bindReceipt.Fence with { ConcurrencyVersion = long.MaxValue - 1L },
        };
        await using (var headroomScope = provider.CreateAsyncScope())
        {
            var store =
                headroomScope.ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>();
            Assert.True(
                await store.TryStageAsync(botKey, headroomBind, appendReceipt!, "Headroom reply")
            );
        }

        var afterHeadroom = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ProcessedStatus, afterHeadroom.Status);
        Assert.Equal(long.MaxValue, afterHeadroom.ConcurrencyVersion);
    }

    [Fact]
    public async Task Revocation_while_waiting_on_access_lock_and_forged_swapped_duplicate_receipts_are_denied_without_deadlock()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("stage-authz");
        var senderA = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramSlashReplyStagingDatabaseTests.baseTime
        );
        var senderB = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramSlashReplyStagingDatabaseTests.baseTime
        );
        var clock = new AdjustableTimeProvider(TelegramSlashReplyStagingDatabaseTests.baseTime);
        var accessLockInterceptor = new SignalOnAccessLockQueryInterceptor();
        await using var provider = this.BuildSlashProvider(
            clock,
            interceptor: accessLockInterceptor
        );

        var (inboxA, _, bindA, _) = await this.ReceiveClaimAndBindAsync(
            provider,
            clock,
            botKey,
            senderA.TelegramUserId,
            810_401L,
            "/status"
        );
        var (inboxB, _, bindB, _) = await this.ReceiveClaimAndBindAsync(
            provider,
            clock,
            botKey,
            senderB.TelegramUserId,
            810_402L,
            "/status"
        );

        TelegramConversationAppendReceipt? appendA;
        await using (var appendAScope = provider.CreateAsyncScope())
        {
            appendA = await appendAScope
                .ServiceProvider.GetRequiredService<ITelegramConversationAppendRepository>()
                .TryAppendPrivateAsync(botKey, bindA);
        }

        TelegramConversationAppendReceipt? appendB;
        await using (var appendBScope = provider.CreateAsyncScope())
        {
            appendB = await appendBScope
                .ServiceProvider.GetRequiredService<ITelegramConversationAppendRepository>()
                .TryAppendPrivateAsync(botKey, bindB);
        }

        Assert.NotNull(appendA);
        Assert.NotNull(appendB);

        // Forged swapped duplicate receipts concurrently must fail cleanly with zero deadlock.
        var swappedResults = await Task.WhenAll(
            Task.Run(async () =>
            {
                await using var scope = provider.CreateAsyncScope();
                return await scope
                    .ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>()
                    .TryCompleteDuplicateAsync(
                        botKey,
                        bindA,
                        appendB! with
                        {
                            Disposition = TelegramConversationAppendDisposition.DuplicateUpdate,
                        }
                    );
            }),
            Task.Run(async () =>
            {
                await using var scope = provider.CreateAsyncScope();
                return await scope
                    .ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>()
                    .TryCompleteDuplicateAsync(
                        botKey,
                        bindB,
                        appendA! with
                        {
                            Disposition = TelegramConversationAppendDisposition.DuplicateUpdate,
                        }
                    );
            })
        );
        Assert.All(swappedResults, r => Assert.False(r));

        var inboxABefore = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxA
        );
        var inboxBBefore = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxB
        );

        // Revocation holding telegram_access lock serializes against TryStageAsync and denies after commit.
        var staged = await this.ExecuteWhileBlockedOnAccessLockAsync(
            provider,
            accessLockInterceptor,
            botKey,
            bindA,
            appendA!,
            "Should be denied",
            acquireAccessLockAsync: async (blockerDb, token) =>
            {
                var updated = await blockerDb.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    UPDATE brew.telegram_access
                    SET allowed = FALSE, updated_at = {TelegramSlashReplyStagingDatabaseTests.baseTime.AddSeconds(
                        15
                    )}, concurrency_version = concurrency_version + 1
                    WHERE id = {senderA.AccessId!.Value}
                    """,
                    token
                );
                Assert.Equal(1, updated);
            },
            whileBlockedAsync: static _ => Task.CompletedTask,
            commitBlocker: true
        );
        Assert.False(staged);

        Assert.Empty(await this.LoadOutboxByUserAsync(senderA.UserId!.Value));
        TelegramSlashReplyStagingDatabaseTests.AssertInboxUnchanged(
            inboxABefore,
            await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(this.fixture, inboxA)
        );
        TelegramSlashReplyStagingDatabaseTests.AssertInboxUnchanged(
            inboxBBefore,
            await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(this.fixture, inboxB)
        );
    }

    [Fact]
    public async Task TryStageAsync_waiting_on_access_lock_across_expiry_rolls_back_without_mutations()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("stage-wait-expiry");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramSlashReplyStagingDatabaseTests.baseTime
        );
        var clock = new AdjustableTimeProvider(TelegramSlashReplyStagingDatabaseTests.baseTime);
        var accessLockInterceptor = new SignalOnAccessLockQueryInterceptor();
        await using var provider = this.BuildSlashProvider(
            clock,
            interceptor: accessLockInterceptor
        );

        var (inboxId, _, bindReceipt, _) = await this.ReceiveClaimAndBindAsync(
            provider,
            clock,
            botKey,
            sender.TelegramUserId,
            810_451L,
            "/status"
        );

        TelegramConversationAppendReceipt? appendReceipt;
        await using (var appendScope = provider.CreateAsyncScope())
        {
            appendReceipt = await appendScope
                .ServiceProvider.GetRequiredService<ITelegramConversationAppendRepository>()
                .TryAppendPrivateAsync(botKey, bindReceipt);
        }

        Assert.NotNull(appendReceipt);
        Assert.True(clock.GetUtcNow() < bindReceipt.Fence.LeaseUntil);

        var inboxBefore = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );

        // Hold telegram_access row lock without changing allowed, wait until staging blocks on it,
        // then advance the synchronized clock to the exact fence deadline before releasing.
        var staged = await this.ExecuteWhileBlockedOnAccessLockAsync(
            provider,
            accessLockInterceptor,
            botKey,
            bindReceipt,
            appendReceipt!,
            "Should expire while waiting",
            acquireAccessLockAsync: async (blockerDb, token) =>
            {
                var lockedIds = await blockerDb
                    .Database.SqlQuery<Guid>(
                        $"""
                        SELECT id AS "Value"
                        FROM brew.telegram_access
                        WHERE id = {sender.AccessId!.Value}
                        FOR UPDATE
                        """
                    )
                    .ToListAsync(token);
                var lockedId = Assert.Single(lockedIds);
                Assert.Equal(sender.AccessId.Value, lockedId);
            },
            whileBlockedAsync: _ =>
            {
                clock.Set(bindReceipt.Fence.LeaseUntil);
                return Task.CompletedTask;
            },
            commitBlocker: false
        );
        Assert.False(staged);

        Assert.Empty(await this.LoadOutboxByUserAsync(sender.UserId!.Value));
        TelegramSlashReplyStagingDatabaseTests.AssertInboxUnchanged(
            inboxBefore,
            await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(this.fixture, inboxId)
        );

        await using var verifyAccessDb = this.fixture.CreateRuntimeContext();
        var stillAllowed = await verifyAccessDb
            .Database.SqlQuery<bool>(
                $"""
                SELECT allowed AS "Value"
                FROM brew.telegram_access
                WHERE id = {sender.AccessId!.Value}
                """
            )
            .SingleAsync();
        Assert.True(stillAllowed);
    }

    [Fact]
    public async Task TryStageAsync_rejects_archived_non_private_altered_and_invalid_text_without_mutations()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("stage-neg");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramSlashReplyStagingDatabaseTests.baseTime
        );
        var clock = new AdjustableTimeProvider(TelegramSlashReplyStagingDatabaseTests.baseTime);
        await using var provider = this.BuildSlashProvider(clock);

        var (inboxId, _, bindReceipt, _) = await this.ReceiveClaimAndBindAsync(
            provider,
            clock,
            botKey,
            sender.TelegramUserId,
            810_501L,
            "/status"
        );

        TelegramConversationAppendReceipt? appendReceipt;
        await using (var appendScope = provider.CreateAsyncScope())
        {
            appendReceipt = await appendScope
                .ServiceProvider.GetRequiredService<ITelegramConversationAppendRepository>()
                .TryAppendPrivateAsync(botKey, bindReceipt);
        }

        Assert.NotNull(appendReceipt);

        // Invalid plain text (NUL, lone surrogate, blank, oversized).
        foreach (
            var badText in new[]
            {
                "",
                "bad\0text",
                "bad\uD800surrogate",
                new string('x', TelegramSlashReplyFormatter.MaxMessageUtf16Length + 1),
            }
        )
        {
            await using var scope = provider.CreateAsyncScope();
            Assert.False(
                await scope
                    .ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>()
                    .TryStageAsync(botKey, bindReceipt, appendReceipt!, badText)
            );
        }

        // Altered source message text in DB.
        await using (var db = this.fixture.CreateRuntimeContext())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE brew.conversation_message
                SET text = '/status altered'
                WHERE id = {appendReceipt!.MessageId}
                """
            );
        }

        await using (var alteredScope = provider.CreateAsyncScope())
        {
            Assert.False(
                await alteredScope
                    .ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>()
                    .TryStageAsync(botKey, bindReceipt, appendReceipt!, "Valid reply")
            );
        }

        // Restore text, add foreign User message to make conversation non-private.
        await using (var db = this.fixture.CreateRuntimeContext())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE brew.conversation_message
                SET text = '/status'
                WHERE id = {appendReceipt!.MessageId}
                """
            );
        }

        await TelegramConversationPrivateTestSupport.SeedMessageAsync(
            this.fixture,
            sender.UserId!.Value,
            appendReceipt!.ConversationId,
            inboxId: null,
            role: "User",
            kind: "Text",
            text: "web message",
            botKey: null,
            chatId: null,
            telegramMessageId: null,
            createdAt: TelegramSlashReplyStagingDatabaseTests.baseTime.AddSeconds(2)
        );

        await using (var nonPrivateScope = provider.CreateAsyncScope())
        {
            Assert.False(
                await nonPrivateScope
                    .ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>()
                    .TryStageAsync(botKey, bindReceipt, appendReceipt, "Valid reply")
            );
        }

        // Clean out foreign history, archive conversation.
        await using (var db = this.fixture.CreateRuntimeContext())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                DELETE FROM brew.conversation_message
                WHERE conversation_id = {appendReceipt.ConversationId} AND id <> {appendReceipt.MessageId}
                """
            );
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE brew.conversation
                SET archived_at = {TelegramSlashReplyStagingDatabaseTests.baseTime.AddSeconds(10)}
                WHERE id = {appendReceipt.ConversationId}
                """
            );
        }

        await using (var archivedConvScope = provider.CreateAsyncScope())
        {
            Assert.False(
                await archivedConvScope
                    .ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>()
                    .TryStageAsync(botKey, bindReceipt, appendReceipt, "Valid reply")
            );
        }

        // Unarchive conversation, archive user_identity.
        await using (var db = this.fixture.CreateRuntimeContext())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE brew.conversation
                SET archived_at = NULL
                WHERE id = {appendReceipt.ConversationId}
                """
            );
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE brew.user_identity
                SET archived_at = {TelegramSlashReplyStagingDatabaseTests.baseTime.AddSeconds(10)}
                WHERE id = {sender.IdentityId!.Value}
                """
            );
        }

        await using (var archivedIdentityScope = provider.CreateAsyncScope())
        {
            Assert.False(
                await archivedIdentityScope
                    .ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>()
                    .TryStageAsync(botKey, bindReceipt, appendReceipt, "Valid reply")
            );
        }

        // Unarchive identity, archive app_user.
        await using (var db = this.fixture.CreateRuntimeContext())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE brew.user_identity
                SET archived_at = NULL
                WHERE id = {sender.IdentityId!.Value}
                """
            );
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE brew.app_user
                SET archived_at = {TelegramSlashReplyStagingDatabaseTests.baseTime.AddSeconds(10)}
                WHERE id = {sender.UserId.Value}
                """
            );
        }

        await using (var archivedUserScope = provider.CreateAsyncScope())
        {
            Assert.False(
                await archivedUserScope
                    .ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>()
                    .TryStageAsync(botKey, bindReceipt, appendReceipt, "Valid reply")
            );
        }

        Assert.Empty(await this.LoadOutboxByUserAsync(sender.UserId.Value));
        Assert.Equal(
            TelegramInboxLeaseTransitions.ClaimedStatus,
            (
                await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(this.fixture, inboxId)
            ).Status
        );
    }

    private async Task<(
        Guid InboxId,
        long UpdateId,
        TelegramInboxBindReceipt Receipt,
        DateTimeOffset BoundAt
    )> ReceiveClaimAndBindAsync(
        ServiceProvider provider,
        AdjustableTimeProvider clock,
        string botKey,
        long telegramUserId,
        long telegramMessageId,
        string text
    )
    {
        var updateId = TelegramInboxTestHarness.NextUpdateId();
        var receiveAt = clock.GetUtcNow().AddSeconds(1);
        clock.Set(receiveAt);

        TelegramInboxReceiveReceipt received;
        await using (var receiveScope = provider.CreateAsyncScope())
        {
            received = await receiveScope
                .ServiceProvider.GetRequiredService<ITelegramInboxReceiver>()
                .ReceiveAsync(
                    new TelegramInboxReceiveRequest(
                        botKey,
                        updateId,
                        telegramUserId,
                        telegramUserId,
                        telegramMessageId,
                        text
                    )
                );
        }

        var claimAt = receiveAt.AddSeconds(1);
        clock.Set(claimAt);
        TelegramInboxLeaseFence? claimFence;
        await using (var claimScope = provider.CreateAsyncScope())
        {
            claimFence = await claimScope
                .ServiceProvider.GetRequiredService<ITelegramInboxClaimRepository>()
                .TryClaimAsync(botKey, received.InboxId, TimeSpan.FromMinutes(2));
        }

        var bindAt = claimAt.AddSeconds(1);
        clock.Set(bindAt);
        TelegramInboxBindReceipt? bindReceipt;
        await using (var bindScope = provider.CreateAsyncScope())
        {
            bindReceipt = await bindScope
                .ServiceProvider.GetRequiredService<ITelegramInboxBindRepository>()
                .TryBindAsync(botKey, claimFence!);
        }

        return (received.InboxId, updateId, bindReceipt!, bindAt);
    }

    private async Task<List<TelegramReplyOutboxRow>> LoadOutboxByUserAsync(Guid userId)
    {
        await using var db = this.fixture.CreateRuntimeContext();
        return await db.Set<TelegramReplyOutboxRow>()
            .AsNoTracking()
            .Where(row => row.UserId == userId)
            .ToListAsync();
    }

    private ServiceProvider BuildSlashProvider(
        TimeProvider clock,
        Action<IServiceCollection>? configure = null,
        DbCommandInterceptor? interceptor = null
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

    private async Task<bool> ExecuteWhileBlockedOnAccessLockAsync(
        ServiceProvider provider,
        SignalOnAccessLockQueryInterceptor accessLockInterceptor,
        string botKey,
        TelegramInboxBindReceipt bindReceipt,
        TelegramConversationAppendReceipt appendReceipt,
        string plainText,
        Func<BrewBotDbContext, CancellationToken, Task> acquireAccessLockAsync,
        Func<CancellationToken, Task> whileBlockedAsync,
        bool commitBlocker
    )
    {
        var timeout = TelegramConversationPrivateTestSupport.SyncTimeout;
        using var operationCts = new CancellationTokenSource(timeout * 3);
        using var stageCts = CancellationTokenSource.CreateLinkedTokenSource(operationCts.Token);
        await using var blockerDb = this.fixture.CreateRuntimeContext();
        await using var blockerTx = await blockerDb.Database.BeginTransactionAsync(
            operationCts.Token
        );

        var blockerReleased = false;
        var completedNormally = false;
        Task<bool>? stageTask = null;
        try
        {
            await acquireAccessLockAsync(blockerDb, operationCts.Token);
            var blockerPid = await TelegramSlashReplyStagingDatabaseTests.ReadBackendPidAsync(
                blockerDb,
                operationCts.Token
            );

            var accessLockReached = accessLockInterceptor.Arm();
            var stagePidReady = new TaskCompletionSource<int>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );

            stageTask = Task.Run(async () =>
            {
                try
                {
                    await using var scope = provider.CreateAsyncScope();
                    var workerDb = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
                    await workerDb.Database.OpenConnectionAsync(stageCts.Token);
                    var workerPid =
                        await TelegramSlashReplyStagingDatabaseTests.ReadBackendPidAsync(
                            workerDb,
                            stageCts.Token
                        );
                    stagePidReady.TrySetResult(workerPid);

                    var result = await scope
                        .ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>()
                        .TryStageAsync(
                            botKey,
                            bindReceipt,
                            appendReceipt,
                            plainText,
                            stageCts.Token
                        );
                    Assert.Empty(workerDb.ChangeTracker.Entries());
                    return result;
                }
                catch (Exception failure)
                {
                    stagePidReady.TrySetException(failure);
                    accessLockReached.TrySetException(failure);
                    throw;
                }
                finally
                {
                    accessLockReached.TrySetException(
                        new InvalidOperationException(
                            "Staging completed before reaching the telegram_access FOR SHARE lock query."
                        )
                    );
                }
            });

            var stagePid = await stagePidReady.Task.WaitAsync(timeout, operationCts.Token);
            Assert.NotEqual(blockerPid, stagePid);

            var interceptedPid = await accessLockReached.Task.WaitAsync(
                timeout,
                operationCts.Token
            );
            Assert.Equal(stagePid, interceptedPid);

            await TelegramSlashReplyStagingDatabaseTests.WaitUntilBlockedByAsync(
                this.fixture.Lease.RuntimeDataSource,
                blockerPid,
                stagePid,
                stageTask,
                timeout,
                operationCts.Token
            );
            Assert.False(stageTask.IsCompleted);

            await whileBlockedAsync(operationCts.Token);

            if (commitBlocker)
            {
                await blockerTx.CommitAsync(operationCts.Token);
            }
            else
            {
                await blockerTx.RollbackAsync(operationCts.Token);
            }

            blockerReleased = true;

            var staged = await stageTask.WaitAsync(timeout, operationCts.Token);
            completedNormally = true;
            return staged;
        }
        finally
        {
            accessLockInterceptor.Clear();

            if (!blockerReleased)
            {
                try
                {
                    await blockerTx.RollbackAsync(CancellationToken.None);
                }
                catch (Exception) when (!completedNormally)
                {
                    // Preserve the primary failure while still draining the staging worker below.
                }
            }

            if (stageTask is not null && !stageTask.IsCompleted)
            {
                if (!completedNormally)
                {
                    stageCts.Cancel();
                }

                try
                {
                    await stageTask.WaitAsync(timeout);
                }
                catch (Exception) when (!completedNormally)
                {
                    // Preserve the primary failure after waiting up to the bounded drain timeout.
                }
            }
        }
    }

    private static void AssertInboxUnchanged(TelegramInboxRow expected, TelegramInboxRow actual)
    {
        Assert.Equal(expected.Status, actual.Status);
        Assert.Equal(expected.VerifiedUserId, actual.VerifiedUserId);
        Assert.Equal(expected.LeaseOwner, actual.LeaseOwner);
        Assert.Equal(expected.LeaseUntil, actual.LeaseUntil);
        Assert.Equal(expected.ErrorCode, actual.ErrorCode);
        Assert.Equal(expected.Attempts, actual.Attempts);
        Assert.Equal(expected.ConcurrencyVersion, actual.ConcurrencyVersion);
        Assert.Equal(expected.UpdatedAt, actual.UpdatedAt);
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
                    $"Staging worker backend {blockedPid} completed without blocking on backend {blockerPid}."
                );
            }

            await Task.Delay(TimeSpan.FromMilliseconds(25), cancellationToken);
        }

        throw new TimeoutException(
            $"PostgreSQL did not report backend {blockedPid} blocked by backend {blockerPid} within {timeout}."
        );
    }

    private sealed class AdjustableTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        private long utcTicks = initialUtcNow.UtcTicks;

        public void Set(DateTimeOffset value) =>
            Interlocked.Exchange(ref this.utcTicks, value.UtcTicks);

        public override DateTimeOffset GetUtcNow() =>
            new(Interlocked.Read(ref this.utcTicks), TimeSpan.Zero);
    }

    private sealed class SignalOnAccessLockQueryInterceptor : DbCommandInterceptor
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
                    "FROM brew.telegram_access",
                    StringComparison.OrdinalIgnoreCase
                ) && command.CommandText.Contains("FOR SHARE", StringComparison.OrdinalIgnoreCase)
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

    private sealed class AdvanceClockBeforeOutboxInsertInterceptor(AdjustableTimeProvider clock)
        : DbCommandInterceptor
    {
        private DateTimeOffset? targetUtc;

        public void AdvanceTo(DateTimeOffset target) => this.targetUtc = target;

        public void Clear() => this.targetUtc = null;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            this.TryAdvance(command);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            this.TryAdvance(command);
            return ValueTask.FromResult(result);
        }

        private void TryAdvance(DbCommand command)
        {
            if (
                this.targetUtc.HasValue
                && command.CommandText.Contains(
                    "INSERT INTO brew.telegram_reply_outbox",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                clock.Set(this.targetUtc.Value);
            }
        }
    }

    private sealed class BarrierAppendRepository(
        ITelegramConversationAppendRepository inner,
        Barrier barrier
    ) : ITelegramConversationAppendRepository
    {
        public Task<TelegramConversationAppendReceipt?> TryAppendAsync(
            string botKey,
            TelegramInboxBindReceipt receipt,
            Guid conversationId,
            CancellationToken cancellationToken = default
        ) => inner.TryAppendAsync(botKey, receipt, conversationId, cancellationToken);

        public Task<TelegramConversationAppendReceipt?> TryAppendPrivateAsync(
            string botKey,
            TelegramInboxBindReceipt receipt,
            CancellationToken cancellationToken = default
        )
        {
            if (
                !barrier.SignalAndWait(
                    TelegramConversationPrivateTestSupport.SyncTimeout,
                    cancellationToken
                )
            )
            {
                throw new TimeoutException(
                    "Timed out waiting for concurrent staging workers at append barrier."
                );
            }

            return inner.TryAppendPrivateAsync(botKey, receipt, cancellationToken);
        }
    }

    private sealed class RecordingSlashDispatcher(
        ITelegramSlashDispatcher inner,
        ConcurrentBag<Guid> correlations
    ) : ITelegramSlashDispatcher
    {
        public Task<BrewDaySlashRouteResult?> DispatchAsync(
            TelegramSlashMessage message,
            BrewDayReadTarget? target,
            bool inventoryGroupEnabled,
            CancellationToken cancellationToken = default
        )
        {
            correlations.Add(message.CorrelationId);
            return inner.DispatchAsync(message, target, inventoryGroupEnabled, cancellationToken);
        }
    }
}
