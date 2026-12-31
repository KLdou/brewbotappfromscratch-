using System.Globalization;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Communication.Recovery;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Infrastructure.Telegram;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class TelegramReceiptOutboxDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private static readonly DateTimeOffset baseTime = new(2026, 12, 31, 11, 0, 0, TimeSpan.Zero);

    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Genuine_receipt_stage_blocks_immediate_claim_and_positive_ack_atomically_marks_delivered_even_after_access_loss()
    {
        var clock = new AdjustableTimeProvider(baseTime);
        await using var provider = this.BuildProvider(clock);

        var flow = await this.PrepareAndAppendMessageAsync(
            provider,
            clock,
            "rcpt-ack-ok",
            701_001L,
            "получил 2.5 кг солода"
        );
        var entryId = await this.PrepareClaimAndSucceedReceiptAsync(provider, clock, flow, 2.5m);

        // Stage linked receipt reply; journal must remain Succeeded/Pending until positive Telegram ack.
        var staged = await this.WithStagingStoreAsync(
            provider,
            store =>
                store.TryStageReceiptAsync(
                    flow.BotKey,
                    flow.BindReceipt,
                    flow.AppendReceipt,
                    "Приход записан: 2.5 кг солода.",
                    entryId
                )
        );
        Assert.True(staged);

        var afterStage = await this.ReadJournalAsync(entryId);
        Assert.Equal("Succeeded", afterStage.ExecutionState);
        Assert.Equal("Pending", afterStage.DeliveryState);
        Assert.Null(afterStage.LeaseUntil);
        Assert.Null(afterStage.DeliveryFailureCode);
        Assert.Equal(3L, afterStage.ConcurrencyVersion);

        // Duplicate stage (linked) rejected.
        var dupLinked = await this.WithStagingStoreAsync(
            provider,
            store =>
                store.TryStageReceiptAsync(
                    flow.BotKey,
                    flow.BindReceipt,
                    flow.AppendReceipt,
                    "dup",
                    entryId
                )
        );
        Assert.False(dupLinked);

        // Immediate delivery claim returns Busy while linked outbox exists.
        var claimResult = await this.WithJournalStoreAsync(
            provider,
            clock,
            flow.OwnerId,
            store => store.TryClaimDeliveryAsync(entryId)
        );
        Assert.Equal(ReceiptClaimStatus.Busy, claimResult.Status);

        // Claim outbox, read for send, release for retry -> journal stays Pending.
        clock.Advance(TimeSpan.FromSeconds(5));
        var firstFence = await this.WithDeliveryStoreAsync(
            provider,
            store => store.TryClaimAsync(flow.BotKey, flow.MessageId, TimeSpan.FromMinutes(2))
        );
        Assert.NotNull(firstFence);
        var read = await this.WithDeliveryStoreAsync(
            provider,
            store => store.ReadForSendAsync(flow.BotKey, firstFence!)
        );
        Assert.Equal(TelegramReplyDeliveryReadStatus.Ready, read.Status);
        Assert.True(
            await this.WithDeliveryStoreAsync(
                provider,
                store => store.TryReleaseForRetryAsync(flow.BotKey, firstFence!)
            )
        );
        var afterRetry = await this.ReadJournalAsync(entryId);
        Assert.Equal("Pending", afterRetry.DeliveryState);
        Assert.Equal(3L, afterRetry.ConcurrencyVersion);

        // Reclaim, revoke mutable access, then positively ack with a DIFFERENT send response message ID.
        clock.Advance(TimeSpan.FromSeconds(5));
        var secondFence = await this.WithDeliveryStoreAsync(
            provider,
            store => store.TryClaimAsync(flow.BotKey, flow.MessageId, TimeSpan.FromMinutes(2))
        );
        Assert.NotNull(secondFence);

        await this.ExecuteSqlAsync(
            "UPDATE brew.telegram_access SET allowed = FALSE WHERE telegram_user_id = @tg; UPDATE brew.app_user SET archived_at = @now WHERE id = @uid;",
            ("tg", flow.TelegramUserId),
            ("uid", flow.OwnerId),
            ("now", clock.GetUtcNow())
        );

        // Set journal.updated_at ahead of clock to verify nondecreasing timestamp clamping on ack.
        var futureJournalTime = clock.GetUtcNow().AddSeconds(10);
        await this.ExecuteSqlAsync(
            "UPDATE brew.inventory_receipt_journal SET updated_at = @ts WHERE id = @id",
            ("ts", futureJournalTime),
            ("id", entryId)
        );

        clock.Advance(TimeSpan.FromSeconds(1));
        var acked = await this.WithDeliveryStoreAsync(
            provider,
            store => store.TryMarkSentAsync(flow.BotKey, secondFence!, 999_888_777L)
        );
        Assert.True(acked);

        var outbox = await this.ReadOutboxAsync(flow.MessageId);
        Assert.Equal("Sent", outbox.Status);
        Assert.Equal(999_888_777L, outbox.SentTelegramMessageId);
        Assert.Equal(entryId, outbox.ReceiptJournalId);

        var afterAck = await this.ReadJournalAsync(entryId);
        Assert.Equal("Succeeded", afterAck.ExecutionState);
        Assert.Equal("Delivered", afterAck.DeliveryState);
        Assert.Null(afterAck.LeaseUntil);
        Assert.Null(afterAck.DeliveryFailureCode);
        Assert.Equal(4L, afterAck.ConcurrencyVersion);
        Assert.Equal(futureJournalTime, afterAck.UpdatedAt);

        Assert.Equal(1L, await this.CountAssistantMessagesAsync(flow.ConversationId));
    }

    [Fact]
    public async Task Ordinary_stage_blocks_non_failed_and_alias_journals_and_allows_unlinked_exact_failed_reply()
    {
        var clock = new AdjustableTimeProvider(baseTime);
        await using var provider = this.BuildProvider(clock);

        // Case 1: Prepared journal blocks ordinary TryStageAsync.
        var preparedFlow = await this.PrepareAndAppendMessageAsync(
            provider,
            clock,
            "rcpt-ord-prep",
            702_001L,
            "получил 1 кг хмеля"
        );
        await this.PrepareJournalOnlyAsync(provider, clock, preparedFlow);
        Assert.False(
            await this.WithStagingStoreAsync(
                provider,
                store =>
                    store.TryStageAsync(
                        preparedFlow.BotKey,
                        preparedFlow.BindReceipt,
                        preparedFlow.AppendReceipt,
                        "should block"
                    )
            )
        );

        // Case 2: Exact Failed/NotReady primary source allows unlinked failure reply.
        var failedFlow = await this.PrepareAndAppendMessageAsync(
            provider,
            clock,
            "rcpt-ord-fail",
            702_002L,
            "получил 0 кг солода"
        );
        var failedEntryId = await this.PrepareJournalOnlyAsync(provider, clock, failedFlow);
        await this.FailJournalAsync(provider, clock, failedFlow.OwnerId, failedEntryId);

        Assert.True(
            await this.WithStagingStoreAsync(
                provider,
                store =>
                    store.TryStageAsync(
                        failedFlow.BotKey,
                        failedFlow.BindReceipt,
                        failedFlow.AppendReceipt,
                        "Не удалось записать приход."
                    )
            )
        );
        var failedOutbox = await this.ReadOutboxAsync(failedFlow.MessageId);
        Assert.Null(failedOutbox.ReceiptJournalId);
        Assert.Equal("Pending", failedOutbox.Status);

        // Case 3: Alias update referencing a Failed/NotReady journal MUST still block ordinary TryStageAsync.
        var aliasSourceFlow = await this.PrepareAndAppendMessageAsync(
            provider,
            clock,
            "rcpt-ord-alias",
            702_003L,
            "получил 5 кг солода"
        );
        var aliasEntryId = await this.PrepareJournalOnlyAsync(provider, clock, aliasSourceFlow);
        await this.FailJournalAsync(provider, clock, aliasSourceFlow.OwnerId, aliasEntryId);

        // Fresh message on the SAME bot whose update_id is registered as an alias to the failed journal.
        var aliasCallerFlow = await this.ReceiveBindAndAppendOnExistingBotAsync(
            provider,
            clock,
            aliasSourceFlow.BotKey,
            aliasSourceFlow.TelegramUserId,
            702_004L,
            "другое сообщение"
        );
        await this.ExecuteSqlAsync(
            """
            INSERT INTO brew.inventory_receipt_journal_update (bot_key, update_id, journal_id, created_at)
            VALUES (@bot, @upd, @jid, @now)
            """,
            ("bot", aliasSourceFlow.BotKey),
            ("upd", aliasCallerFlow.UpdateId),
            ("jid", aliasEntryId),
            ("now", clock.GetUtcNow())
        );
        Assert.False(
            await this.WithStagingStoreAsync(
                provider,
                store =>
                    store.TryStageAsync(
                        aliasSourceFlow.BotKey,
                        aliasCallerFlow.BindReceipt,
                        aliasCallerFlow.AppendReceipt,
                        "alias must block"
                    )
            )
        );
    }

    [Fact]
    public async Task Delivery_claimed_first_blocks_receipt_staging_and_suppress_leaves_journal_pending()
    {
        var clock = new AdjustableTimeProvider(baseTime);
        await using var provider = this.BuildProvider(clock);

        var flow1 = await this.PrepareAndAppendMessageAsync(
            provider,
            clock,
            "rcpt-claim-first",
            703_001L,
            "получил 4 кг солода"
        );
        var entry1 = await this.PrepareClaimAndSucceedReceiptAsync(provider, clock, flow1, 4.0m);

        var claimed = await this.WithJournalStoreAsync(
            provider,
            clock,
            flow1.OwnerId,
            store => store.TryClaimDeliveryAsync(entry1)
        );
        Assert.Equal(ReceiptClaimStatus.Claimed, claimed.Status);

        Assert.False(
            await this.WithStagingStoreAsync(
                provider,
                store =>
                    store.TryStageReceiptAsync(
                        flow1.BotKey,
                        flow1.BindReceipt,
                        flow1.AppendReceipt,
                        "blocked by immediate claim",
                        entry1
                    )
            )
        );

        // Suppress after access revocation leaves linked journal in Succeeded/Pending.
        var flow2 = await this.PrepareAndAppendMessageAsync(
            provider,
            clock,
            "rcpt-suppress",
            703_002L,
            "получил 6 кг солода"
        );
        var entry2 = await this.PrepareClaimAndSucceedReceiptAsync(provider, clock, flow2, 6.0m);
        Assert.True(
            await this.WithStagingStoreAsync(
                provider,
                store =>
                    store.TryStageReceiptAsync(
                        flow2.BotKey,
                        flow2.BindReceipt,
                        flow2.AppendReceipt,
                        "Приход записан: 6 кг солода.",
                        entry2
                    )
            )
        );
        var fence2 = await this.WithDeliveryStoreAsync(
            provider,
            store => store.TryClaimAsync(flow2.BotKey, flow2.MessageId, TimeSpan.FromMinutes(2))
        );
        Assert.NotNull(fence2);
        await this.ExecuteSqlAsync(
            "UPDATE brew.telegram_access SET allowed = FALSE WHERE telegram_user_id = @tg",
            ("tg", flow2.TelegramUserId)
        );
        Assert.True(
            await this.WithDeliveryStoreAsync(
                provider,
                store => store.TrySuppressAsync(flow2.BotKey, fence2!)
            )
        );
        var journalAfterSuppress = await this.ReadJournalAsync(entry2);
        Assert.Equal("Succeeded", journalAfterSuppress.ExecutionState);
        Assert.Equal("Pending", journalAfterSuppress.DeliveryState);
        Assert.Equal(3L, journalAfterSuppress.ConcurrencyVersion);
    }

    [Fact]
    public async Task Concurrent_stage_and_immediate_claim_serialize_on_journal_lock_without_deadlock()
    {
        var clock = new AdjustableTimeProvider(baseTime);
        await using var provider = this.BuildProvider(clock);

        var flow = await this.PrepareAndAppendMessageAsync(
            provider,
            clock,
            "rcpt-race",
            705_001L,
            "получил 8 кг солода"
        );
        var entryId = await this.PrepareClaimAndSucceedReceiptAsync(provider, clock, flow, 8.0m);

        var startGate = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var stageTask = Task.Run(async () =>
        {
            await startGate.Task;
            return await this.WithStagingStoreAsync(
                provider,
                store =>
                    store.TryStageReceiptAsync(
                        flow.BotKey,
                        flow.BindReceipt,
                        flow.AppendReceipt,
                        "Приход записан: 8 кг солода.",
                        entryId
                    )
            );
        });
        var claimTask = Task.Run(async () =>
        {
            await startGate.Task;
            return await this.WithJournalStoreAsync(
                provider,
                clock,
                flow.OwnerId,
                store => store.TryClaimDeliveryAsync(entryId)
            );
        });

        startGate.SetResult();
        await Task.WhenAll(stageTask, claimTask);

        var staged = await stageTask;
        var claim = await claimTask;
        Assert.True(
            (staged && claim.Status == ReceiptClaimStatus.Busy)
                || (!staged && claim.Status == ReceiptClaimStatus.Claimed),
            $"Expected mutual exclusion: staged={staged}, claimStatus={claim.Status}."
        );
    }

    [Fact]
    public async Task Ack_rolls_back_all_three_writes_on_expiry_cancellation_and_journal_mismatch()
    {
        var clock = new AdjustableTimeProvider(baseTime);
        await using var provider = this.BuildProvider(clock);

        var flow = await this.PrepareAndAppendMessageAsync(
            provider,
            clock,
            "rcpt-rollback",
            704_001L,
            "получил 7 кг солода"
        );
        var entryId = await this.PrepareClaimAndSucceedReceiptAsync(provider, clock, flow, 7.0m);
        Assert.True(
            await this.WithStagingStoreAsync(
                provider,
                store =>
                    store.TryStageReceiptAsync(
                        flow.BotKey,
                        flow.BindReceipt,
                        flow.AppendReceipt,
                        "Приход записан: 7 кг солода.",
                        entryId
                    )
            )
        );

        var fence = await this.WithDeliveryStoreAsync(
            provider,
            store => store.TryClaimAsync(flow.BotKey, flow.MessageId, TimeSpan.FromMinutes(2))
        );
        Assert.NotNull(fence);

        // Cancelled token rolls back without mutating any row.
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            this.WithDeliveryStoreAsync(
                provider,
                store => store.TryMarkSentAsync(flow.BotKey, fence!, 888_001L, cts.Token)
            )
        );
        Assert.Equal("Claimed", (await this.ReadOutboxAsync(flow.MessageId)).Status);
        Assert.Equal("Pending", (await this.ReadJournalAsync(entryId)).DeliveryState);
        Assert.Equal(0L, await this.CountAssistantMessagesAsync(flow.ConversationId));

        // Inconsistent journal source telegram_message_id -> fail closed & roll back all three.
        await this.ExecuteSqlAsync(
            "UPDATE brew.inventory_receipt_journal SET telegram_message_id = telegram_message_id + 99 WHERE id = @id",
            ("id", entryId)
        );
        Assert.False(
            await this.WithDeliveryStoreAsync(
                provider,
                store => store.TryMarkSentAsync(flow.BotKey, fence!, 888_002L)
            )
        );
        Assert.Equal("Claimed", (await this.ReadOutboxAsync(flow.MessageId)).Status);
        Assert.Equal("Pending", (await this.ReadJournalAsync(entryId)).DeliveryState);
        Assert.Equal(0L, await this.CountAssistantMessagesAsync(flow.ConversationId));

        // Restore source ID, then expire lease -> fail closed & roll back all three.
        await this.ExecuteSqlAsync(
            "UPDATE brew.inventory_receipt_journal SET telegram_message_id = telegram_message_id - 99 WHERE id = @id",
            ("id", entryId)
        );
        clock.Advance(TimeSpan.FromMinutes(3));
        Assert.False(
            await this.WithDeliveryStoreAsync(
                provider,
                store => store.TryMarkSentAsync(flow.BotKey, fence!, 888_003L)
            )
        );
        Assert.Equal("Claimed", (await this.ReadOutboxAsync(flow.MessageId)).Status);
        Assert.Equal("Pending", (await this.ReadJournalAsync(entryId)).DeliveryState);
        Assert.Equal(0L, await this.CountAssistantMessagesAsync(flow.ConversationId));
    }

    private sealed record StagedFlow(
        string BotKey,
        long TelegramUserId,
        Guid OwnerId,
        Guid InboxId,
        long UpdateId,
        long TelegramMessageId,
        Guid ConversationId,
        Guid MessageId,
        TelegramInboxBindReceipt BindReceipt,
        TelegramInboxBoundMessage BoundMessage,
        TelegramConversationAppendReceipt AppendReceipt
    );

    private sealed record SecondInboxResult(
        long UpdateId,
        TelegramInboxBindReceipt BindReceipt,
        TelegramConversationAppendReceipt AppendReceipt
    );

    private sealed record JournalSnapshot(
        string ExecutionState,
        string DeliveryState,
        DateTimeOffset? LeaseUntil,
        string? DeliveryFailureCode,
        DateTimeOffset UpdatedAt,
        long ConcurrencyVersion
    );

    private sealed record OutboxSnapshot(
        string Status,
        long? SentTelegramMessageId,
        Guid? ReceiptJournalId
    );

    private async Task<StagedFlow> PrepareAndAppendMessageAsync(
        ServiceProvider provider,
        AdjustableTimeProvider clock,
        string prefix,
        long telegramMessageId,
        string text
    )
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey(prefix);
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            clock.GetUtcNow()
        );
        var ownerId = sender.UserId!.Value;
        var updateId = TelegramInboxTestHarness.NextUpdateId();

        await using var scope = provider.CreateAsyncScope();
        var receiver = scope.ServiceProvider.GetRequiredService<ITelegramInboxReceiver>();
        var received = await receiver.ReceiveAsync(
            new TelegramInboxReceiveRequest(
                botKey,
                updateId,
                sender.TelegramUserId,
                sender.TelegramUserId,
                telegramMessageId,
                text
            )
        );
        Assert.True(received.Inserted);

        clock.Advance(TimeSpan.FromSeconds(1));
        var claim = await scope
            .ServiceProvider.GetRequiredService<ITelegramInboxClaimRepository>()
            .TryClaimAsync(botKey, received.InboxId, TimeSpan.FromMinutes(2));
        Assert.NotNull(claim);

        clock.Advance(TimeSpan.FromSeconds(1));
        var bindReceipt = await scope
            .ServiceProvider.GetRequiredService<ITelegramInboxBindRepository>()
            .TryBindAsync(botKey, claim!);
        Assert.NotNull(bindReceipt);

        clock.Advance(TimeSpan.FromSeconds(1));
        var bound = await scope
            .ServiceProvider.GetRequiredService<ITelegramInboxBoundReader>()
            .TryReadAsync(botKey, bindReceipt!);
        Assert.NotNull(bound);

        var appendReceipt = await scope
            .ServiceProvider.GetRequiredService<ITelegramConversationAppendRepository>()
            .TryAppendPrivateAsync(botKey, bindReceipt!);
        Assert.NotNull(appendReceipt);

        return new StagedFlow(
            botKey,
            sender.TelegramUserId,
            ownerId,
            bindReceipt!.Fence.InboxId,
            updateId,
            telegramMessageId,
            appendReceipt!.ConversationId,
            appendReceipt.MessageId,
            bindReceipt,
            bound!,
            appendReceipt
        );
    }

    private async Task<SecondInboxResult> ReceiveBindAndAppendOnExistingBotAsync(
        ServiceProvider provider,
        AdjustableTimeProvider clock,
        string botKey,
        long telegramUserId,
        long telegramMessageId,
        string text
    )
    {
        var updateId = TelegramInboxTestHarness.NextUpdateId();
        await using var scope = provider.CreateAsyncScope();
        var received = await scope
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
        Assert.True(received.Inserted);

        clock.Advance(TimeSpan.FromSeconds(1));
        var claim = await scope
            .ServiceProvider.GetRequiredService<ITelegramInboxClaimRepository>()
            .TryClaimAsync(botKey, received.InboxId, TimeSpan.FromMinutes(2));
        Assert.NotNull(claim);

        clock.Advance(TimeSpan.FromSeconds(1));
        var bindReceipt = await scope
            .ServiceProvider.GetRequiredService<ITelegramInboxBindRepository>()
            .TryBindAsync(botKey, claim!);
        Assert.NotNull(bindReceipt);

        var appendReceipt = await scope
            .ServiceProvider.GetRequiredService<ITelegramConversationAppendRepository>()
            .TryAppendPrivateAsync(botKey, bindReceipt!);
        Assert.NotNull(appendReceipt);

        return new SecondInboxResult(updateId, bindReceipt!, appendReceipt!);
    }

    private async Task<Guid> PrepareJournalOnlyAsync(
        ServiceProvider provider,
        AdjustableTimeProvider clock,
        StagedFlow flow
    )
    {
        var fence = new TelegramReceiptPreparationFence(
            flow.BotKey,
            flow.BindReceipt,
            flow.BoundMessage
        );
        var store = InventoryReceiptRecoveryStore.CreateTelegramFenced(
            new TestActorContext(flow.OwnerId, canMutateDomain: true),
            provider.GetRequiredService<IServiceScopeFactory>(),
            clock,
            fence
        );
        var route = new InventoryReceiptRoute(
            flow.BotKey,
            flow.TelegramUserId.ToString(CultureInfo.InvariantCulture)
        );
        var identity = new InventoryReceiptIdentity(
            route,
            flow.UpdateId,
            flow.TelegramMessageId,
            flow.InboxId
        );
        var prepared = await store.PrepareOrGetAsync(
            flow.OwnerId,
            identity,
            new InventoryReceiptArguments("Pilsner Malt", 2.5m, "kg"),
            $"ack-test-{flow.InboxId:N}"
        );
        Assert.Equal(ReceiptJournalPrepareStatus.Created, prepared.Status);
        return prepared.Entry!.EntryId;
    }

    private async Task<Guid> PrepareClaimAndSucceedReceiptAsync(
        ServiceProvider provider,
        AdjustableTimeProvider clock,
        StagedFlow flow,
        decimal amount
    )
    {
        var entryId = await this.PrepareJournalOnlyAsync(provider, clock, flow);
        var store = new InventoryReceiptRecoveryStore(
            new TestActorContext(flow.OwnerId, canMutateDomain: true),
            provider.GetRequiredService<IServiceScopeFactory>(),
            clock
        );
        var claimed = await store.TryClaimExecutionAsync(entryId);
        Assert.Equal(ReceiptClaimStatus.Claimed, claimed.Status);
        var saved = await store.SaveExecutionSuccessAsync(
            entryId,
            claimed.FencingToken,
            new RecordInventoryReceiptResult(
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                amount,
                "kg",
                clock.GetUtcNow(),
                WasReplayed: false
            )
        );
        Assert.Equal(ReceiptMutationStatus.Updated, saved.Status);
        return entryId;
    }

    private async Task FailJournalAsync(
        ServiceProvider provider,
        AdjustableTimeProvider clock,
        Guid ownerId,
        Guid entryId
    )
    {
        var store = new InventoryReceiptRecoveryStore(
            new TestActorContext(ownerId, canMutateDomain: true),
            provider.GetRequiredService<IServiceScopeFactory>(),
            clock
        );
        var claimed = await store.TryClaimExecutionAsync(entryId);
        Assert.Equal(ReceiptClaimStatus.Claimed, claimed.Status);
        var failed = await store.SaveExecutionFailureAsync(
            entryId,
            claimed.FencingToken,
            new CommandError(CommandFailureKind.InvalidData, "amount")
        );
        Assert.Equal(ReceiptMutationStatus.Updated, failed.Status);
    }

    private ServiceProvider BuildProvider(TimeProvider clock)
    {
        var services = new ServiceCollection();
        services.AddSingleton(clock);
        services.AddDbContext<BrewBotDbContext>(options =>
            options.UseNpgsql(this.fixture.Lease.RuntimeDataSource)
        );
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<ITelegramIdentityResolver, TelegramIdentityReadRepository>();
        services.AddScoped<ITelegramInboxReceiver, TelegramInboxReceiver>();
        services.AddScoped<ITelegramInboxClaimRepository, TelegramInboxClaimRepository>();
        services.AddScoped<ITelegramInboxBindRepository, TelegramInboxBindRepository>();
        services.AddScoped<ITelegramInboxBoundReader, TelegramInboxBoundReader>();
        services.AddScoped<
            ITelegramConversationAppendRepository,
            TelegramConversationAppendRepository
        >();
        services.AddScoped<TelegramSlashReplyStagingStore>();
        services.AddScoped<TelegramReplyDeliveryStore>();
        return services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
    }

    private async Task<T> WithStagingStoreAsync<T>(
        ServiceProvider provider,
        Func<TelegramSlashReplyStagingStore, Task<T>> action
    )
    {
        await using var scope = provider.CreateAsyncScope();
        return await action(
            scope.ServiceProvider.GetRequiredService<TelegramSlashReplyStagingStore>()
        );
    }

    private async Task<T> WithDeliveryStoreAsync<T>(
        ServiceProvider provider,
        Func<TelegramReplyDeliveryStore, Task<T>> action
    )
    {
        await using var scope = provider.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TelegramReplyDeliveryStore>());
    }

    private Task<T> WithJournalStoreAsync<T>(
        ServiceProvider provider,
        TimeProvider clock,
        Guid ownerId,
        Func<InventoryReceiptRecoveryStore, Task<T>> action
    )
    {
        var store = new InventoryReceiptRecoveryStore(
            new TestActorContext(ownerId, canMutateDomain: true),
            provider.GetRequiredService<IServiceScopeFactory>(),
            clock
        );
        return action(store);
    }

    private async Task<JournalSnapshot> ReadJournalAsync(Guid entryId)
    {
        await using var db = this.fixture.CreateRuntimeContext();
        var row = await db.Set<InventoryReceiptJournalRow>()
            .AsNoTracking()
            .SingleAsync(x => x.Id == entryId);
        return new JournalSnapshot(
            row.ExecutionState,
            row.DeliveryState,
            row.LeaseUntil,
            row.DeliveryFailureCode,
            row.UpdatedAt,
            row.ConcurrencyVersion
        );
    }

    private async Task<OutboxSnapshot> ReadOutboxAsync(Guid messageId)
    {
        await using var db = this.fixture.CreateRuntimeContext();
        var row = await db.Set<TelegramReplyOutboxRow>()
            .AsNoTracking()
            .SingleAsync(x => x.MessageId == messageId);
        return new OutboxSnapshot(row.Status, row.SentTelegramMessageId, row.ReceiptJournalId);
    }

    private async Task<long> CountAssistantMessagesAsync(Guid conversationId)
    {
        await using var conn = await this.fixture.Lease.RuntimeDataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM brew.conversation_message WHERE conversation_id = @cid AND role = 'Assistant'",
            conn
        );
        cmd.Parameters.AddWithValue("cid", conversationId);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task ExecuteSqlAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = await this.fixture.Lease.RuntimeDataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        foreach (var (name, value) in parameters)
        {
            cmd.Parameters.AddWithValue(name, value);
        }

        await cmd.ExecuteNonQueryAsync();
    }

    private sealed class TestActorContext(Guid userId, bool canMutateDomain)
        : IApplicationActorContext
    {
        public Guid UserId => userId;
        public bool CanMutateDomain => canMutateDomain;
    }

    private sealed class AdjustableTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private long utcTicks = initialUtc.UtcTicks;

        public void Advance(TimeSpan delta) => Interlocked.Add(ref this.utcTicks, delta.Ticks);

        public override DateTimeOffset GetUtcNow() =>
            new(Interlocked.Read(ref this.utcTicks), TimeSpan.Zero);
    }
}
