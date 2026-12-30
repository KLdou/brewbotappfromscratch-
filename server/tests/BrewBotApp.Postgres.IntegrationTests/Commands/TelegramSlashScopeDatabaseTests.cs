using System.Collections.Concurrent;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Communication.BrewDay;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Infrastructure.Telegram;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class TelegramSlashScopeDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private static readonly DateTimeOffset baseTime = new(2026, 12, 30, 17, 0, 0, TimeSpan.Zero);

    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Receive_claim_bind_then_execute_status_without_target_clarifies_denies_after_revocation_and_never_mutates_inbox()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("slash-scope");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramSlashScopeDatabaseTests.baseTime
        );
        var updateId = TelegramInboxTestHarness.NextUpdateId();
        var clock = new AdjustableTimeProvider(TelegramSlashScopeDatabaseTests.baseTime);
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

        await using (var emptyScope = provider.CreateAsyncScope())
        {
            var actor = emptyScope.ServiceProvider.GetRequiredService<IApplicationActorContext>();
            Assert.Equal(Guid.Empty, actor.UserId);
            Assert.False(actor.CanMutateDomain);
        }

        clock.Set(TelegramSlashScopeDatabaseTests.baseTime.AddSeconds(1));
        TelegramInboxReceiveReceipt received;
        await using (var receiveScope = provider.CreateAsyncScope())
        {
            var receiver =
                receiveScope.ServiceProvider.GetRequiredService<ITelegramInboxReceiver>();
            received = await receiver.ReceiveAsync(
                new TelegramInboxReceiveRequest(
                    botKey,
                    updateId,
                    sender.TelegramUserId,
                    sender.TelegramUserId,
                    TelegramMessageId: 500_001L,
                    Text: "/status"
                )
            );
        }

        Assert.True(received.Inserted);

        clock.Set(TelegramSlashScopeDatabaseTests.baseTime.AddSeconds(5));
        TelegramInboxLeaseFence? claimFence;
        await using (var claimScope = provider.CreateAsyncScope())
        {
            var claimRepo =
                claimScope.ServiceProvider.GetRequiredService<ITelegramInboxClaimRepository>();
            claimFence = await claimRepo.TryClaimAsync(
                botKey,
                received.InboxId,
                TimeSpan.FromMinutes(2)
            );
        }

        Assert.NotNull(claimFence);

        var bindAt = TelegramSlashScopeDatabaseTests.baseTime.AddSeconds(10);
        clock.Set(bindAt);
        TelegramInboxBindReceipt? receipt;
        await using (var bindScope = provider.CreateAsyncScope())
        {
            var bindRepo =
                bindScope.ServiceProvider.GetRequiredService<ITelegramInboxBindRepository>();
            receipt = await bindRepo.TryBindAsync(botKey, claimFence!);
        }

        Assert.NotNull(receipt);

        clock.Set(bindAt.AddSeconds(2));
        var executor = provider.GetRequiredService<TelegramSlashExecutor>();
        var result = await executor.TryExecuteAsync(
            botKey,
            receipt!,
            target: null,
            inventoryGroupEnabled: true
        );

        Assert.NotNull(result);
        Assert.Equal(BrewDaySlashRouteOutcome.BrewDayRead, result.Outcome);
        Assert.Equal(received.InboxId, result.CorrelationId);
        Assert.NotNull(result.BrewDayReadResult);
        Assert.Equal(BrewDayReadOutcome.SessionSelectionRequired, result.BrewDayReadResult.Outcome);
        Assert.False(modelResolved);

        var afterExecute = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            received.InboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, afterExecute.Status);
        Assert.Equal(sender.UserId!.Value, afterExecute.VerifiedUserId);
        Assert.Equal(receipt!.Fence.LeaseToken, afterExecute.LeaseOwner);
        Assert.Equal(receipt.Fence.LeaseUntil, afterExecute.LeaseUntil);
        Assert.Equal(1, afterExecute.Attempts);
        Assert.Equal(3L, afterExecute.ConcurrencyVersion);
        Assert.Equal(bindAt, afterExecute.UpdatedAt);
        Assert.Null(afterExecute.ErrorCode);

        var revokeAt = bindAt.AddSeconds(5);
        await using (var revokeDb = this.fixture.CreateRuntimeContext())
        {
            var access = await revokeDb
                .Set<TelegramAccessRow>()
                .SingleAsync(row => row.Id == sender.AccessId!.Value);
            access.Allowed = false;
            access.UpdatedAt = revokeAt;
            access.ConcurrencyVersion += 1L;
            await revokeDb.SaveChangesAsync();
        }

        clock.Set(revokeAt.AddSeconds(1));
        var replay = await executor.TryExecuteAsync(
            botKey,
            receipt,
            target: null,
            inventoryGroupEnabled: true
        );

        Assert.Null(replay);
        Assert.False(modelResolved);

        var afterReplay = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            received.InboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, afterReplay.Status);
        Assert.Equal(sender.UserId.Value, afterReplay.VerifiedUserId);
        Assert.Equal(receipt.Fence.LeaseToken, afterReplay.LeaseOwner);
        Assert.Equal(receipt.Fence.LeaseUntil, afterReplay.LeaseUntil);
        Assert.Equal(1, afterReplay.Attempts);
        Assert.Equal(3L, afterReplay.ConcurrencyVersion);
        Assert.Equal(bindAt, afterReplay.UpdatedAt);
        Assert.Null(afterReplay.ErrorCode);
    }

    [Fact]
    public async Task Receive_then_process_status_clarifies_stores_one_row_denies_live_retry_and_expired_reclaim_reuses_same_history()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("proc-status");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramSlashScopeDatabaseTests.baseTime
        );
        var updateId = TelegramInboxTestHarness.NextUpdateId();
        var clock = new AdjustableTimeProvider(TelegramSlashScopeDatabaseTests.baseTime);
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

        clock.Set(TelegramSlashScopeDatabaseTests.baseTime.AddSeconds(1));
        TelegramInboxReceiveReceipt received;
        await using (var receiveScope = provider.CreateAsyncScope())
        {
            var receiver =
                receiveScope.ServiceProvider.GetRequiredService<ITelegramInboxReceiver>();
            received = await receiver.ReceiveAsync(
                new TelegramInboxReceiveRequest(
                    botKey,
                    updateId,
                    sender.TelegramUserId,
                    sender.TelegramUserId,
                    TelegramMessageId: 600_001L,
                    Text: "/status"
                )
            );
        }

        Assert.True(received.Inserted);

        var processor = provider.GetRequiredService<TelegramPrivateSlashProcessor>();
        var firstAttemptAt = TelegramSlashScopeDatabaseTests.baseTime.AddSeconds(5);
        var leaseDuration = TimeSpan.FromMinutes(2);
        clock.Set(firstAttemptAt);
        var firstResult = await processor.TryProcessAsync(
            botKey,
            received.InboxId,
            leaseDuration,
            target: null,
            inventoryGroupEnabled: true
        );

        Assert.NotNull(firstResult);
        Assert.Equal(BrewDaySlashRouteOutcome.BrewDayRead, firstResult.Outcome);
        Assert.Equal(received.InboxId, firstResult.CorrelationId);
        Assert.Equal(
            BrewDayReadOutcome.SessionSelectionRequired,
            firstResult.BrewDayReadResult?.Outcome
        );
        Assert.False(modelResolved);

        var firstConversation = Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadConversationsByUserAsync(
                this.fixture,
                sender.UserId!.Value
            )
        );
        var firstMessage = Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                this.fixture,
                botKey
            )
        );
        Assert.Equal(firstConversation.Id, firstMessage.ConversationId);
        Assert.Equal(received.InboxId, firstMessage.InboxId);
        Assert.Equal("User", firstMessage.Role);
        Assert.Equal("Text", firstMessage.Kind);
        Assert.Equal("/status", firstMessage.Text);
        Assert.Equal(sender.TelegramUserId, firstMessage.ChatId);
        Assert.Equal(600_001L, firstMessage.TelegramMessageId);

        var afterFirst = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            received.InboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, afterFirst.Status);
        Assert.Equal(sender.UserId.Value, afterFirst.VerifiedUserId);
        Assert.Equal(1, afterFirst.Attempts);
        Assert.Equal(3L, afterFirst.ConcurrencyVersion);
        Assert.Equal(firstAttemptAt, afterFirst.UpdatedAt);
        Assert.Null(afterFirst.ErrorCode);

        // Retry under live lease is denied with no extra history or inbox change.
        clock.Set(firstAttemptAt.AddSeconds(30));
        var liveRetry = await processor.TryProcessAsync(
            botKey,
            received.InboxId,
            leaseDuration,
            target: null,
            inventoryGroupEnabled: true
        );
        Assert.Null(liveRetry);
        Assert.False(modelResolved);

        var afterLiveRetry = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            received.InboxId
        );
        Assert.Equal(1, afterLiveRetry.Attempts);
        Assert.Equal(3L, afterLiveRetry.ConcurrencyVersion);
        Assert.Equal(
            firstMessage.Id,
            Assert
                .Single(
                    await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                        this.fixture,
                        botKey
                    )
                )
                .Id
        );

        // Expired lease reclaim of original inbox row succeeds and reuses same history.
        clock.Set(firstAttemptAt.Add(leaseDuration));
        var reclaimResult = await processor.TryProcessAsync(
            botKey,
            received.InboxId,
            leaseDuration,
            target: null,
            inventoryGroupEnabled: true
        );

        Assert.NotNull(reclaimResult);
        Assert.Equal(BrewDaySlashRouteOutcome.BrewDayRead, reclaimResult.Outcome);
        Assert.Equal(received.InboxId, reclaimResult.CorrelationId);
        Assert.Equal(
            BrewDayReadOutcome.SessionSelectionRequired,
            reclaimResult.BrewDayReadResult?.Outcome
        );
        Assert.False(modelResolved);

        var reclaimedConversation = Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadConversationsByUserAsync(
                this.fixture,
                sender.UserId.Value
            )
        );
        var reclaimedMessage = Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                this.fixture,
                botKey
            )
        );
        Assert.Equal(firstConversation.Id, reclaimedConversation.Id);
        Assert.Equal(firstMessage.Id, reclaimedMessage.Id);

        var afterReclaim = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            received.InboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, afterReclaim.Status);
        Assert.Equal(sender.UserId.Value, afterReclaim.VerifiedUserId);
        Assert.Equal(2, afterReclaim.Attempts);
        Assert.Equal(5L, afterReclaim.ConcurrencyVersion);
        Assert.Null(afterReclaim.ErrorCode);
    }

    [Fact]
    public async Task Concurrent_process_same_message_different_update_ids_returns_one_result_dispatches_once_and_stores_one_row()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("proc-race");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramSlashScopeDatabaseTests.baseTime
        );
        var updateIdA = TelegramInboxTestHarness.NextUpdateId();
        var updateIdB = TelegramInboxTestHarness.NextUpdateId();
        const long sharedMessageId = 600_101L;
        var clock = new AdjustableTimeProvider(TelegramSlashScopeDatabaseTests.baseTime);
        using var appendBarrier = new Barrier(2);
        var dispositions = new ConcurrentBag<TelegramConversationAppendDisposition>();
        var dispatchedCorrelations = new ConcurrentBag<Guid>();
        var modelResolved = false;

        await using var provider = this.BuildSlashProvider(
            clock,
            services =>
            {
                services.AddScoped<IInventoryTextTurnModel>(_ =>
                {
                    modelResolved = true;
                    throw new InvalidOperationException("DI model must never be resolved.");
                });
                services.Replace(
                    ServiceDescriptor.Scoped<ITelegramConversationAppendRepository>(
                        sp => new BarrierAppendRepository(
                            ActivatorUtilities.CreateInstance<TelegramConversationAppendRepository>(
                                sp
                            ),
                            appendBarrier,
                            dispositions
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
                            dispatchedCorrelations
                        )
                    )
                );
            }
        );

        clock.Set(TelegramSlashScopeDatabaseTests.baseTime.AddSeconds(1));
        TelegramInboxReceiveReceipt receivedA;
        TelegramInboxReceiveReceipt receivedB;
        await using (var receiveScope = provider.CreateAsyncScope())
        {
            var receiver =
                receiveScope.ServiceProvider.GetRequiredService<ITelegramInboxReceiver>();
            receivedA = await receiver.ReceiveAsync(
                new TelegramInboxReceiveRequest(
                    botKey,
                    updateIdA,
                    sender.TelegramUserId,
                    sender.TelegramUserId,
                    sharedMessageId,
                    Text: "/status"
                )
            );
            receivedB = await receiver.ReceiveAsync(
                new TelegramInboxReceiveRequest(
                    botKey,
                    updateIdB,
                    sender.TelegramUserId,
                    sender.TelegramUserId,
                    sharedMessageId,
                    Text: "/status"
                )
            );
        }

        Assert.True(receivedA.Inserted);
        Assert.True(receivedB.Inserted);
        Assert.NotEqual(receivedA.InboxId, receivedB.InboxId);

        clock.Set(TelegramSlashScopeDatabaseTests.baseTime.AddSeconds(5));
        var processor = provider.GetRequiredService<TelegramPrivateSlashProcessor>();
        var results = await Task.WhenAll(
            Task.Run(() =>
                processor.TryProcessAsync(
                    botKey,
                    receivedA.InboxId,
                    TimeSpan.FromMinutes(2),
                    target: null,
                    inventoryGroupEnabled: true
                )
            ),
            Task.Run(() =>
                processor.TryProcessAsync(
                    botKey,
                    receivedB.InboxId,
                    TimeSpan.FromMinutes(2),
                    target: null,
                    inventoryGroupEnabled: true
                )
            )
        );

        var winner = Assert.Single(results, r => r is not null)!;
        Assert.Single(results, r => r is null);
        Assert.Equal(BrewDaySlashRouteOutcome.BrewDayRead, winner.Outcome);
        Assert.Equal(
            BrewDayReadOutcome.SessionSelectionRequired,
            winner.BrewDayReadResult?.Outcome
        );
        Assert.Equal(winner.CorrelationId, Assert.Single(dispatchedCorrelations));
        Assert.Single(dispositions, d => d == TelegramConversationAppendDisposition.Inserted);
        Assert.Single(
            dispositions,
            d => d == TelegramConversationAppendDisposition.DuplicateUpdate
        );
        Assert.False(modelResolved);

        var conversation = Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadConversationsByUserAsync(
                this.fixture,
                sender.UserId!.Value
            )
        );
        var stored = Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                this.fixture,
                botKey
            )
        );
        Assert.Equal(conversation.Id, stored.ConversationId);
        Assert.Equal(winner.CorrelationId, stored.InboxId);
        Assert.Equal("/status", stored.Text);
    }

    [Fact]
    public async Task Process_denied_sender_rejects_inbox_and_creates_no_conversation_or_message()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("proc-denied");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramSlashScopeDatabaseTests.baseTime,
            allowed: false
        );
        var updateId = TelegramInboxTestHarness.NextUpdateId();
        var clock = new AdjustableTimeProvider(TelegramSlashScopeDatabaseTests.baseTime);
        var dispatchedCorrelations = new ConcurrentBag<Guid>();
        var modelResolved = false;

        await using var provider = this.BuildSlashProvider(
            clock,
            services =>
            {
                services.AddScoped<IInventoryTextTurnModel>(_ =>
                {
                    modelResolved = true;
                    throw new InvalidOperationException("DI model must never be resolved.");
                });
                services.Replace(
                    ServiceDescriptor.Scoped<ITelegramSlashDispatcher>(
                        sp => new RecordingSlashDispatcher(
                            new TelegramSlashDispatcher(
                                sp.GetRequiredService<ITelegramIdentityResolver>(),
                                sp.GetRequiredService<IApplicationActorContext>(),
                                sp.GetRequiredService<IBrewDaySlashRouter>()
                            ),
                            dispatchedCorrelations
                        )
                    )
                );
            }
        );

        clock.Set(TelegramSlashScopeDatabaseTests.baseTime.AddSeconds(1));
        TelegramInboxReceiveReceipt received;
        await using (var receiveScope = provider.CreateAsyncScope())
        {
            var receiver =
                receiveScope.ServiceProvider.GetRequiredService<ITelegramInboxReceiver>();
            received = await receiver.ReceiveAsync(
                new TelegramInboxReceiveRequest(
                    botKey,
                    updateId,
                    sender.TelegramUserId,
                    sender.TelegramUserId,
                    TelegramMessageId: 600_201L,
                    Text: "/status"
                )
            );
        }

        Assert.True(received.Inserted);

        clock.Set(TelegramSlashScopeDatabaseTests.baseTime.AddSeconds(5));
        var result = await provider
            .GetRequiredService<TelegramPrivateSlashProcessor>()
            .TryProcessAsync(
                botKey,
                received.InboxId,
                TimeSpan.FromMinutes(2),
                target: null,
                inventoryGroupEnabled: true
            );

        Assert.Null(result);
        Assert.Empty(dispatchedCorrelations);
        Assert.False(modelResolved);
        Assert.Empty(
            await TelegramConversationPrivateTestSupport.LoadConversationsByUserAsync(
                this.fixture,
                sender.UserId!.Value
            )
        );
        Assert.Empty(
            await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                this.fixture,
                botKey
            )
        );

        var afterDenied = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            received.InboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.RejectedStatus, afterDenied.Status);
        Assert.Equal(TelegramInboxLeaseTransitions.AccessDeniedErrorCode, afterDenied.ErrorCode);
        Assert.Null(afterDenied.VerifiedUserId);
        Assert.Null(afterDenied.LeaseOwner);
        Assert.Null(afterDenied.LeaseUntil);
        Assert.Equal(1, afterDenied.Attempts);
        Assert.Equal(3L, afterDenied.ConcurrencyVersion);
    }

    [Fact]
    public async Task Receive_synthetic_update_quarantines_without_metadata_ignores_changed_replay_then_processor_executes_status()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("update-rx");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramSlashScopeDatabaseTests.baseTime
        );
        var updateId = TelegramInboxTestHarness.NextUpdateId();
        var otherUserId = TelegramInboxTestHarness.NextSenderId();
        const long originalMessageId = 700_001L;
        var clock = new AdjustableTimeProvider(TelegramSlashScopeDatabaseTests.baseTime);
        var dispatchedCorrelations = new ConcurrentBag<Guid>();
        var modelResolved = false;

        await using var provider = this.BuildSlashProvider(
            clock,
            services =>
            {
                services.AddScoped<IInventoryTextTurnModel>(_ =>
                {
                    modelResolved = true;
                    throw new InvalidOperationException("DI model must never be resolved.");
                });
                services.Replace(
                    ServiceDescriptor.Scoped<ITelegramSlashDispatcher>(
                        sp => new RecordingSlashDispatcher(
                            new TelegramSlashDispatcher(
                                sp.GetRequiredService<ITelegramIdentityResolver>(),
                                sp.GetRequiredService<IApplicationActorContext>(),
                                sp.GetRequiredService<IBrewDaySlashRouter>()
                            ),
                            dispatchedCorrelations
                        )
                    )
                );
            }
        );

        var originalUpdate = System.Text.Encoding.UTF8.GetBytes(
            $$"""
            {
              "update_id": {{updateId}},
              "message": {
                "message_id": {{originalMessageId}},
                "date": 1735578000,
                "from": {
                  "id": {{sender.TelegramUserId}},
                  "is_bot": false,
                  "first_name": "SecretNameSentinel",
                  "last_name": "SecretLastSentinel",
                  "username": "secret_user_sentinel",
                  "language_code": "ru"
                },
                "chat": {
                  "id": {{sender.TelegramUserId}},
                  "type": "private",
                  "first_name": "SecretChatSentinel",
                  "username": "secret_chat_user_sentinel"
                },
                "text": "/status",
                "entities": [{"offset": 0, "length": 7, "type": "bot_command"}],
                "reply_to_message": {
                  "message_id": 10,
                  "from": {"id": {{otherUserId}}, "is_bot": true},
                  "chat": {"id": {{otherUserId}}, "type": "private"},
                  "text": "nested_reply_sentinel"
                }
              }
            }
            """
        );

        var updateReceiver = provider.GetRequiredService<TelegramPrivateTextUpdateReceiver>();
        clock.Set(TelegramSlashScopeDatabaseTests.baseTime.AddSeconds(1));
        var received = await updateReceiver.TryReceiveAsync(botKey, originalUpdate);

        Assert.NotNull(received);
        Assert.True(received.Inserted);
        Assert.NotEqual(Guid.Empty, received.InboxId);
        Assert.Empty(dispatchedCorrelations);
        Assert.False(modelResolved);
        Assert.Empty(
            await TelegramConversationPrivateTestSupport.LoadConversationsByUserAsync(
                this.fixture,
                sender.UserId!.Value
            )
        );
        Assert.Empty(
            await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                this.fixture,
                botKey
            )
        );

        var quarantined = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            received.InboxId
        );
        Assert.Equal(botKey, quarantined.BotKey);
        Assert.Equal(updateId, quarantined.UpdateId);
        Assert.Equal(sender.TelegramUserId, quarantined.TelegramUserId);
        Assert.Equal(sender.TelegramUserId, quarantined.ChatId);
        Assert.Equal(TelegramInboxLeaseTransitions.ReceivedStatus, quarantined.Status);
        Assert.Null(quarantined.VerifiedUserId);
        Assert.Null(quarantined.LeaseOwner);
        Assert.Null(quarantined.LeaseUntil);
        Assert.Equal(0, quarantined.Attempts);
        Assert.Null(quarantined.ErrorCode);
        Assert.Equal(1L, quarantined.ConcurrencyVersion);
        Assert.NotNull(quarantined.RawUpdate);
        var rawProps = quarantined.RawUpdate!.RootElement.EnumerateObject().ToArray();
        Assert.Equal(2, rawProps.Length);
        Assert.Equal(
            originalMessageId,
            quarantined.RawUpdate.RootElement.GetProperty("message_id").GetInt64()
        );
        Assert.Equal("/status", quarantined.RawUpdate.RootElement.GetProperty("text").GetString());
        var rawText = quarantined.RawUpdate.RootElement.GetRawText();
        Assert.DoesNotContain("SecretNameSentinel", rawText, StringComparison.Ordinal);
        Assert.DoesNotContain("SecretLastSentinel", rawText, StringComparison.Ordinal);
        Assert.DoesNotContain("secret_user_sentinel", rawText, StringComparison.Ordinal);
        Assert.DoesNotContain("SecretChatSentinel", rawText, StringComparison.Ordinal);
        Assert.DoesNotContain("secret_chat_user_sentinel", rawText, StringComparison.Ordinal);
        Assert.DoesNotContain("nested_reply_sentinel", rawText, StringComparison.Ordinal);
        Assert.DoesNotContain("first_name", rawText, StringComparison.Ordinal);
        Assert.DoesNotContain("username", rawText, StringComparison.Ordinal);
        Assert.DoesNotContain("entities", rawText, StringComparison.Ordinal);
        Assert.DoesNotContain("date", rawText, StringComparison.Ordinal);
        Assert.DoesNotContain("reply_to_message", rawText, StringComparison.Ordinal);

        // Replay same update_id with changed payload/sender must not overwrite or dispatch.
        var changedReplayUpdate = System.Text.Encoding.UTF8.GetBytes(
            $$"""
            {
              "update_id": {{updateId}},
              "message": {
                "message_id": 700999,
                "from": {"id": {{otherUserId}}, "is_bot": false, "first_name": "Attacker"},
                "chat": {"id": {{otherUserId}}, "type": "private"},
                "text": "/status overwritten"
              }
            }
            """
        );
        clock.Set(TelegramSlashScopeDatabaseTests.baseTime.AddSeconds(2));
        var replayed = await updateReceiver.TryReceiveAsync(botKey, changedReplayUpdate);

        Assert.NotNull(replayed);
        Assert.False(replayed.Inserted);
        Assert.Equal(received.InboxId, replayed.InboxId);
        Assert.Empty(dispatchedCorrelations);
        Assert.False(modelResolved);

        var afterReplay = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            received.InboxId
        );
        Assert.Equal(sender.TelegramUserId, afterReplay.TelegramUserId);
        Assert.Equal(sender.TelegramUserId, afterReplay.ChatId);
        Assert.Equal(TelegramInboxLeaseTransitions.ReceivedStatus, afterReplay.Status);
        Assert.Equal(0, afterReplay.Attempts);
        Assert.Equal(1L, afterReplay.ConcurrencyVersion);
        Assert.NotNull(afterReplay.RawUpdate);
        Assert.Equal(2, afterReplay.RawUpdate!.RootElement.EnumerateObject().Count());
        Assert.Equal(
            originalMessageId,
            afterReplay.RawUpdate.RootElement.GetProperty("message_id").GetInt64()
        );
        Assert.Equal("/status", afterReplay.RawUpdate.RootElement.GetProperty("text").GetString());

        // Separately invoke existing processor to run /status from quarantined row.
        clock.Set(TelegramSlashScopeDatabaseTests.baseTime.AddSeconds(5));
        var processed = await provider
            .GetRequiredService<TelegramPrivateSlashProcessor>()
            .TryProcessAsync(
                botKey,
                received.InboxId,
                TimeSpan.FromMinutes(2),
                target: null,
                inventoryGroupEnabled: true
            );

        Assert.NotNull(processed);
        Assert.Equal(BrewDaySlashRouteOutcome.BrewDayRead, processed.Outcome);
        Assert.Equal(received.InboxId, processed.CorrelationId);
        Assert.Equal(
            BrewDayReadOutcome.SessionSelectionRequired,
            processed.BrewDayReadResult?.Outcome
        );
        Assert.Equal(received.InboxId, Assert.Single(dispatchedCorrelations));
        Assert.False(modelResolved);

        var storedMessage = Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                this.fixture,
                botKey
            )
        );
        Assert.Equal(received.InboxId, storedMessage.InboxId);
        Assert.Equal(originalMessageId, storedMessage.TelegramMessageId);
        Assert.Equal("/status", storedMessage.Text);

        var afterProcess = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            received.InboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, afterProcess.Status);
        Assert.Equal(sender.UserId.Value, afterProcess.VerifiedUserId);
        Assert.Equal(1, afterProcess.Attempts);
        Assert.Equal(3L, afterProcess.ConcurrencyVersion);
    }

    [Fact]
    public async Task Receive_unsupported_update_returns_null_and_inserts_no_inbox_rows()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("update-invalid");
        var senderId = TelegramInboxTestHarness.NextSenderId();
        var updateId = TelegramInboxTestHarness.NextUpdateId();
        var clock = new AdjustableTimeProvider(TelegramSlashScopeDatabaseTests.baseTime);

        await using var provider = this.BuildSlashProvider(clock);
        var updateReceiver = provider.GetRequiredService<TelegramPrivateTextUpdateReceiver>();

        var unsupportedGroup = System.Text.Encoding.UTF8.GetBytes(
            $$"""
            {
              "update_id": {{updateId}},
              "message": {
                "message_id": 800001,
                "from": {"id": {{senderId}}, "is_bot": false},
                "chat": {"id": {{senderId}}, "type": "group"},
                "text": "/status"
              }
            }
            """
        );
        var receipt = await updateReceiver.TryReceiveAsync(botKey, unsupportedGroup);
        Assert.Null(receipt);

        await using var db = this.fixture.CreateRuntimeContext();
        var rows =
            await db.Set<BrewBotApp.Infrastructure.Persistence.Models.Communication.TelegramInboxRow>()
                .AsNoTracking()
                .Where(row => row.BotKey == botKey)
                .ToListAsync();
        Assert.Empty(rows);
    }

    private ServiceProvider BuildSlashProvider(
        TimeProvider clock,
        Action<IServiceCollection>? configure = null
    )
    {
        var services = new ServiceCollection();
        services.AddSingleton(clock);
        services.AddBrewBotApplication();
        services.AddBrewBotPersistence(
            "Host=unused.invalid;Database=unused_override;Username=unused"
        );
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(this.fixture.Lease.RuntimeDataSource)
            .Options;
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

    private sealed class AdjustableTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        private DateTimeOffset utcNow = initialUtcNow;

        public void Set(DateTimeOffset value) => this.utcNow = value;

        public override DateTimeOffset GetUtcNow() => this.utcNow;
    }

    private sealed class BarrierAppendRepository(
        ITelegramConversationAppendRepository inner,
        Barrier barrier,
        ConcurrentBag<TelegramConversationAppendDisposition> dispositions
    ) : ITelegramConversationAppendRepository
    {
        public Task<TelegramConversationAppendReceipt?> TryAppendAsync(
            string botKey,
            TelegramInboxBindReceipt receipt,
            Guid conversationId,
            CancellationToken cancellationToken = default
        ) => inner.TryAppendAsync(botKey, receipt, conversationId, cancellationToken);

        public async Task<TelegramConversationAppendReceipt?> TryAppendPrivateAsync(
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
                    "Timed out waiting for concurrent processor workers at append barrier."
                );
            }

            var result = await inner.TryAppendPrivateAsync(botKey, receipt, cancellationToken);
            if (result is not null)
            {
                dispositions.Add(result.Disposition);
            }

            return result;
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
