using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class TelegramInboxReceiveDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private static readonly DateTimeOffset baseTime = new(2026, 12, 30, 14, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan barrierTimeout = TimeSpan.FromSeconds(10);

    private readonly OwnedPersistenceFixture fixture = fixture;

    private ReceiverScope CreateReceiverScope(TimeProvider? clock = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(
            clock ?? new FixedTimeProvider(TelegramInboxReceiveDatabaseTests.baseTime)
        );
        services.AddDbContext<BrewBotDbContext>(options =>
            options.UseNpgsql(this.fixture.Lease.RuntimeDataSource)
        );
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<ITelegramInboxReceiver, TelegramInboxReceiver>();

        var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        var scope = provider.CreateAsyncScope();
        return new ReceiverScope(provider, scope);
    }

    [Fact]
    public async Task ReceiveAsync_inserts_quarantined_row_with_exact_fields_escaping_unicode_and_microsecond_utc()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("rx-primary");
        var senderId = TelegramInboxTestHarness.NextSenderId();
        var subMicrosecondTime = new DateTimeOffset(
            2026,
            12,
            30,
            17,
            5,
            6,
            TimeSpan.FromHours(3)
        ).AddTicks(1234567L);
        var expectedUtc = new DateTimeOffset(
            subMicrosecondTime.UtcTicks - (subMicrosecondTime.UtcTicks % 10L),
            TimeSpan.Zero
        );
        const string originalText = "  Привет, \"пивовар\"! \\nLine2:\n\t<mash & boil> 66.5°C 🍺  ";

        await using var scope = CreateReceiverScope(new FixedTimeProvider(subMicrosecondTime));
        var receipt = await scope.Receiver.ReceiveAsync(
            new TelegramInboxReceiveRequest(
                BotKey: botKey,
                UpdateId: 0L,
                TelegramUserId: senderId,
                ChatId: senderId,
                TelegramMessageId: 777L,
                Text: originalText
            )
        );

        Assert.True(receipt.Inserted);
        Assert.NotEqual(Guid.Empty, receipt.InboxId);

        var stored = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            receipt.InboxId
        );
        Assert.Equal(receipt.InboxId, stored.Id);
        Assert.Equal(botKey, stored.BotKey);
        Assert.Equal(0L, stored.UpdateId);
        Assert.Equal(senderId, stored.TelegramUserId);
        Assert.Equal(senderId, stored.ChatId);
        Assert.Null(stored.VerifiedUserId);
        Assert.Equal(TelegramInboxLeaseTransitions.ReceivedStatus, stored.Status);
        Assert.Null(stored.LeaseOwner);
        Assert.Null(stored.LeaseUntil);
        Assert.Equal(0, stored.Attempts);
        Assert.Null(stored.ErrorCode);
        Assert.Equal(expectedUtc, stored.CreatedAt);
        Assert.Equal(expectedUtc, stored.UpdatedAt);
        Assert.Equal(1L, stored.ConcurrencyVersion);

        Assert.NotNull(stored.RawUpdate);
        var properties = stored.RawUpdate!.RootElement.EnumerateObject().ToArray();
        Assert.Equal(2, properties.Length);
        Assert.Equal(777L, stored.RawUpdate.RootElement.GetProperty("message_id").GetInt64());
        Assert.Equal(originalText, stored.RawUpdate.RootElement.GetProperty("text").GetString());
    }

    [Fact]
    public async Task Concurrent_receives_for_same_bot_and_update_produce_single_winner_shared_id_and_unchanged_body_and_sender()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("rx-race");
        var updateId = TelegramInboxTestHarness.NextUpdateId();
        var senderA = TelegramInboxTestHarness.NextSenderId();
        var senderB = TelegramInboxTestHarness.NextSenderId();

        var requestA = new TelegramInboxReceiveRequest(
            BotKey: botKey,
            UpdateId: updateId,
            TelegramUserId: senderA,
            ChatId: senderA,
            TelegramMessageId: 1001L,
            Text: "Original message from A"
        );
        var requestB = new TelegramInboxReceiveRequest(
            BotKey: botKey,
            UpdateId: updateId,
            TelegramUserId: senderB,
            ChatId: senderB,
            TelegramMessageId: 2002L,
            Text: "Altered duplicate from B"
        );

        using var barrier = new Barrier(2);
        using var abortCts = new CancellationTokenSource();

        async Task<(
            TelegramInboxReceiveRequest Request,
            TelegramInboxReceiveReceipt Receipt
        )> RunWorkerAsync(TelegramInboxReceiveRequest request, string workerLabel)
        {
            await using var scope = CreateReceiverScope();

            bool synced;
            try
            {
                synced = barrier.SignalAndWait(
                    TelegramInboxReceiveDatabaseTests.barrierTimeout,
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
                    $"Receive worker {workerLabel} failed to synchronize within {TelegramInboxReceiveDatabaseTests.barrierTimeout}."
                );
            }

            var receipt = await scope.Receiver.ReceiveAsync(request);
            return (request, receipt);
        }

        var outcomes = await Task.WhenAll(
            Task.Run(() => RunWorkerAsync(requestA, "A")),
            Task.Run(() => RunWorkerAsync(requestB, "B"))
        );

        var winners = outcomes.Where(o => o.Receipt.Inserted).ToArray();
        var losers = outcomes.Where(o => !o.Receipt.Inserted).ToArray();

        Assert.Single(winners);
        Assert.Single(losers);

        var winner = winners[0];
        var loser = losers[0];
        Assert.NotEqual(Guid.Empty, winner.Receipt.InboxId);
        Assert.Equal(winner.Receipt.InboxId, loser.Receipt.InboxId);

        await using var verify = this.fixture.CreateRuntimeContext();
        var rows = await verify
            .Set<TelegramInboxRow>()
            .AsNoTracking()
            .Where(row => row.BotKey == botKey && row.UpdateId == updateId)
            .ToListAsync();

        var persisted = Assert.Single(rows);
        Assert.Equal(winner.Receipt.InboxId, persisted.Id);
        Assert.Equal(winner.Request.TelegramUserId, persisted.TelegramUserId);
        Assert.Equal(winner.Request.ChatId, persisted.ChatId);
        Assert.NotNull(persisted.RawUpdate);
        Assert.Equal(
            winner.Request.TelegramMessageId,
            persisted.RawUpdate!.RootElement.GetProperty("message_id").GetInt64()
        );
        Assert.Equal(
            winner.Request.Text,
            persisted.RawUpdate.RootElement.GetProperty("text").GetString()
        );
    }

    [Fact]
    public async Task Replay_after_state_change_never_resets_row_and_allows_other_bot_or_other_update()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("rx-replay-a");
        var otherBotKey = TelegramInboxTestHarness.UniqueBotKey("rx-replay-b");
        var updateId = TelegramInboxTestHarness.NextUpdateId();
        var secondUpdateId = TelegramInboxTestHarness.NextUpdateId();
        var senderId = TelegramInboxTestHarness.NextSenderId();
        var otherSenderId = TelegramInboxTestHarness.NextSenderId();
        const string sharedText = "Add 20g Cascade at 10m";

        TelegramInboxReceiveReceipt initialReceipt;
        await using (var scope = CreateReceiverScope())
        {
            initialReceipt = await scope.Receiver.ReceiveAsync(
                new TelegramInboxReceiveRequest(
                    BotKey: botKey,
                    UpdateId: updateId,
                    TelegramUserId: senderId,
                    ChatId: senderId,
                    TelegramMessageId: 501L,
                    Text: sharedText
                )
            );
        }

        Assert.True(initialReceipt.Inserted);
        Assert.NotEqual(Guid.Empty, initialReceipt.InboxId);

        var claimTime = TelegramInboxReceiveDatabaseTests.baseTime.AddSeconds(10);
        var leaseUntil = claimTime.AddMinutes(2);
        var leaseToken = Guid.NewGuid();
        await using (var claimDb = this.fixture.CreateRuntimeContext())
        {
            var row = await claimDb
                .Set<TelegramInboxRow>()
                .SingleAsync(item => item.Id == initialReceipt.InboxId);
            Assert.True(
                TelegramInboxLeaseTransitions.TryClaim(
                    row,
                    leaseToken,
                    claimTime,
                    leaseUntil,
                    out _
                )
            );
            await claimDb.SaveChangesAsync();
        }

        TelegramInboxReceiveReceipt replayReceipt;
        await using (var replayScope = CreateReceiverScope())
        {
            replayReceipt = await replayScope.Receiver.ReceiveAsync(
                new TelegramInboxReceiveRequest(
                    BotKey: botKey,
                    UpdateId: updateId,
                    TelegramUserId: otherSenderId,
                    ChatId: otherSenderId,
                    TelegramMessageId: 999L,
                    Text: "Altered replay payload"
                )
            );
        }

        Assert.False(replayReceipt.Inserted);
        Assert.Equal(initialReceipt.InboxId, replayReceipt.InboxId);

        var afterReplay = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            initialReceipt.InboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, afterReplay.Status);
        Assert.Equal(leaseToken, afterReplay.LeaseOwner);
        Assert.Equal(leaseUntil, afterReplay.LeaseUntil);
        Assert.Equal(1, afterReplay.Attempts);
        Assert.Equal(2L, afterReplay.ConcurrencyVersion);
        Assert.Equal(senderId, afterReplay.TelegramUserId);
        Assert.Equal(
            sharedText,
            afterReplay.RawUpdate!.RootElement.GetProperty("text").GetString()
        );

        await using var otherBotScope = CreateReceiverScope();
        var otherBotReceipt = await otherBotScope.Receiver.ReceiveAsync(
            new TelegramInboxReceiveRequest(
                BotKey: otherBotKey,
                UpdateId: updateId,
                TelegramUserId: senderId,
                ChatId: senderId,
                TelegramMessageId: 502L,
                Text: sharedText
            )
        );
        Assert.True(otherBotReceipt.Inserted);
        Assert.NotEqual(initialReceipt.InboxId, otherBotReceipt.InboxId);

        await using var sameTextScope = CreateReceiverScope();
        var sameTextReceipt = await sameTextScope.Receiver.ReceiveAsync(
            new TelegramInboxReceiveRequest(
                BotKey: botKey,
                UpdateId: secondUpdateId,
                TelegramUserId: senderId,
                ChatId: senderId,
                TelegramMessageId: 503L,
                Text: sharedText
            )
        );
        Assert.True(sameTextReceipt.Inserted);
        Assert.NotEqual(initialReceipt.InboxId, sameTextReceipt.InboxId);
    }

    [Fact]
    public async Task Dirty_tracker_with_auto_detect_disabled_and_cancellation_do_not_persist_rows()
    {
        var existingBotKey = TelegramInboxTestHarness.UniqueBotKey("rx-dirty-existing");
        var existingUpdateId = TelegramInboxTestHarness.NextUpdateId();
        var senderId = TelegramInboxTestHarness.NextSenderId();
        var existingId = await TelegramInboxTestHarness.SeedReceivedInboxRowAsync(
            this.fixture,
            existingBotKey,
            existingUpdateId,
            senderId,
            senderId,
            TelegramInboxReceiveDatabaseTests.baseTime
        );

        var dirtyTargetBotKey = TelegramInboxTestHarness.UniqueBotKey("rx-dirty-target");
        var dirtyTargetUpdateId = TelegramInboxTestHarness.NextUpdateId();

        await using (var scope = CreateReceiverScope())
        {
            var tracked = await scope
                .DbContext.Set<TelegramInboxRow>()
                .SingleAsync(row => row.Id == existingId);
            scope.DbContext.ChangeTracker.AutoDetectChangesEnabled = false;
            tracked.Attempts = 3;

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                scope.Receiver.ReceiveAsync(
                    new TelegramInboxReceiveRequest(
                        BotKey: dirtyTargetBotKey,
                        UpdateId: dirtyTargetUpdateId,
                        TelegramUserId: senderId,
                        ChatId: senderId,
                        TelegramMessageId: 601L,
                        Text: "Should not persist when dirty"
                    )
                )
            );
        }

        var canceledBotKey = TelegramInboxTestHarness.UniqueBotKey("rx-canceled");
        var canceledUpdateId = TelegramInboxTestHarness.NextUpdateId();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await using (var scope = CreateReceiverScope())
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                scope.Receiver.ReceiveAsync(
                    new TelegramInboxReceiveRequest(
                        BotKey: canceledBotKey,
                        UpdateId: canceledUpdateId,
                        TelegramUserId: senderId,
                        ChatId: senderId,
                        TelegramMessageId: 602L,
                        Text: "Should not persist when canceled"
                    ),
                    cts.Token
                )
            );
        }

        await using var verify = this.fixture.CreateRuntimeContext();
        Assert.False(
            await verify
                .Set<TelegramInboxRow>()
                .AsNoTracking()
                .AnyAsync(row =>
                    (row.BotKey == dirtyTargetBotKey && row.UpdateId == dirtyTargetUpdateId)
                    || (row.BotKey == canceledBotKey && row.UpdateId == canceledUpdateId)
                )
        );
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class ReceiverScope(ServiceProvider provider, AsyncServiceScope scope)
        : IAsyncDisposable
    {
        public ITelegramInboxReceiver Receiver =>
            scope.ServiceProvider.GetRequiredService<ITelegramInboxReceiver>();

        public BrewBotDbContext DbContext =>
            scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();

        public async ValueTask DisposeAsync()
        {
            await scope.DisposeAsync();
            await provider.DisposeAsync();
        }
    }
}
