using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class TelegramInboxClaimDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private static readonly DateTimeOffset baseTime = new(2026, 12, 30, 15, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan barrierTimeout = TimeSpan.FromSeconds(10);

    private readonly OwnedPersistenceFixture fixture = fixture;

    private ClaimScope CreateClaimScope(
        TimeProvider? clock = null,
        QueryTrackingBehavior trackingBehavior = QueryTrackingBehavior.TrackAll,
        bool autoDetectChanges = true
    )
    {
        var services = new ServiceCollection();
        services.AddSingleton(
            clock ?? new FixedTimeProvider(TelegramInboxClaimDatabaseTests.baseTime)
        );
        services.AddDbContext<BrewBotDbContext>(options =>
        {
            options.UseNpgsql(this.fixture.Lease.RuntimeDataSource);
            options.UseQueryTrackingBehavior(trackingBehavior);
        });
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<ITelegramInboxClaimRepository, TelegramInboxClaimRepository>();

        var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        var scope = provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
        dbContext.ChangeTracker.AutoDetectChangesEnabled = autoDetectChanges;
        return new ClaimScope(provider, scope);
    }

    private Task<Guid> SeedReceivedRowAsync(string botKey, DateTimeOffset createdAt)
    {
        var senderId = TelegramInboxTestHarness.NextSenderId();
        var updateId = TelegramInboxTestHarness.NextUpdateId();
        return TelegramInboxTestHarness.SeedReceivedInboxRowAsync(
            this.fixture,
            botKey,
            updateId,
            senderId,
            senderId,
            createdAt,
            """{"message_id": 101, "text": "Check gravity"}"""
        );
    }

    [Fact]
    public async Task TryClaimAsync_persists_fence_under_no_tracking_and_disabled_auto_detect_and_supports_one_microsecond_lease()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("claim-primary");
        var inboxId = await SeedReceivedRowAsync(botKey, TelegramInboxClaimDatabaseTests.baseTime);

        var subMicrosecondNow = new DateTimeOffset(
            2026,
            12,
            30,
            18,
            1,
            2,
            TimeSpan.FromHours(3)
        ).AddTicks(1234567L);
        var expectedNowUtc = new DateTimeOffset(
            subMicrosecondNow.UtcTicks - (subMicrosecondNow.UtcTicks % 10L),
            TimeSpan.Zero
        );
        var leaseDuration = TimeSpan.FromSeconds(45);
        var expectedLeaseUntil = expectedNowUtc.Add(leaseDuration);

        TelegramInboxLeaseFence? fence;
        await using (
            var scope = CreateClaimScope(
                clock: new FixedTimeProvider(subMicrosecondNow),
                trackingBehavior: QueryTrackingBehavior.NoTracking,
                autoDetectChanges: false
            )
        )
        {
            fence = await scope.ClaimRepository.TryClaimAsync(botKey, inboxId, leaseDuration);
        }

        Assert.NotNull(fence);
        Assert.Equal(inboxId, fence!.InboxId);
        Assert.NotEqual(Guid.Empty, fence.LeaseToken);
        Assert.Equal(2L, fence.ConcurrencyVersion);
        Assert.Equal(expectedLeaseUntil, fence.LeaseUntil);

        var stored = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, stored.Status);
        Assert.Equal(fence.LeaseToken, stored.LeaseOwner);
        Assert.Equal(expectedLeaseUntil, stored.LeaseUntil);
        Assert.Equal(1, stored.Attempts);
        Assert.Equal(2L, stored.ConcurrencyVersion);
        Assert.Equal(expectedNowUtc, stored.UpdatedAt);
        Assert.Null(stored.VerifiedUserId);
        Assert.Null(stored.ErrorCode);

        var microInboxId = await SeedReceivedRowAsync(
            botKey,
            TelegramInboxClaimDatabaseTests.baseTime
        );
        await using var microScope = CreateClaimScope(
            clock: new FixedTimeProvider(TelegramInboxClaimDatabaseTests.baseTime.AddSeconds(5))
        );
        var microFence = await microScope.ClaimRepository.TryClaimAsync(
            botKey,
            microInboxId,
            TimeSpan.FromMicroseconds(1)
        );
        Assert.NotNull(microFence);
        Assert.Equal(
            TelegramInboxClaimDatabaseTests.baseTime.AddSeconds(5).AddMicroseconds(1),
            microFence!.LeaseUntil
        );
    }

    [Fact]
    public async Task Concurrent_claims_for_same_receipt_produce_one_winner_one_null_and_single_increment()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("claim-race");
        var inboxId = await SeedReceivedRowAsync(botKey, TelegramInboxClaimDatabaseTests.baseTime);
        var claimTime = TelegramInboxClaimDatabaseTests.baseTime.AddSeconds(10);
        var leaseDuration = TimeSpan.FromMinutes(2);

        using var barrier = new Barrier(2);
        using var abortCts = new CancellationTokenSource();

        async Task<TelegramInboxLeaseFence?> RunWorkerAsync(string workerLabel)
        {
            await using var scope = CreateClaimScope(new FixedTimeProvider(claimTime));

            bool synced;
            try
            {
                synced = barrier.SignalAndWait(
                    TelegramInboxClaimDatabaseTests.barrierTimeout,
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
                    $"Claim worker {workerLabel} failed to synchronize within {TelegramInboxClaimDatabaseTests.barrierTimeout}."
                );
            }

            return await scope.ClaimRepository.TryClaimAsync(botKey, inboxId, leaseDuration);
        }

        var outcomes = await Task.WhenAll(
            Task.Run(() => RunWorkerAsync("A")),
            Task.Run(() => RunWorkerAsync("B"))
        );

        var winners = outcomes.Where(fence => fence is not null).ToArray();
        var losers = outcomes.Where(fence => fence is null).ToArray();

        var winner = Assert.Single(winners)!;
        Assert.Single(losers);
        Assert.Equal(inboxId, winner.InboxId);
        Assert.NotEqual(Guid.Empty, winner.LeaseToken);
        Assert.Equal(2L, winner.ConcurrencyVersion);
        Assert.Equal(claimTime.Add(leaseDuration), winner.LeaseUntil);

        var persisted = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, persisted.Status);
        Assert.Equal(winner.LeaseToken, persisted.LeaseOwner);
        Assert.Equal(winner.LeaseUntil, persisted.LeaseUntil);
        Assert.Equal(1, persisted.Attempts);
        Assert.Equal(2L, persisted.ConcurrencyVersion);
    }

    [Fact]
    public async Task TryClaimAsync_refuses_wrong_bot_missing_busy_and_terminal_and_allows_takeover_at_expiry()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("claim-lifecycle-a");
        var otherBotKey = TelegramInboxTestHarness.UniqueBotKey("claim-lifecycle-b");
        var inboxId = await SeedReceivedRowAsync(botKey, TelegramInboxClaimDatabaseTests.baseTime);

        await using (var wrongBotScope = CreateClaimScope())
        {
            Assert.Null(
                await wrongBotScope.ClaimRepository.TryClaimAsync(
                    otherBotKey,
                    inboxId,
                    TimeSpan.FromSeconds(60)
                )
            );
        }

        await using (var missingScope = CreateClaimScope())
        {
            Assert.Null(
                await missingScope.ClaimRepository.TryClaimAsync(
                    botKey,
                    Guid.NewGuid(),
                    TimeSpan.FromSeconds(60)
                )
            );
        }

        var beforeFirstClaim = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ReceivedStatus, beforeFirstClaim.Status);
        Assert.Equal(0, beforeFirstClaim.Attempts);
        Assert.Equal(1L, beforeFirstClaim.ConcurrencyVersion);

        var firstClaimAt = TelegramInboxClaimDatabaseTests.baseTime.AddSeconds(10);
        TelegramInboxLeaseFence? firstFence;
        await using (var firstScope = CreateClaimScope(new FixedTimeProvider(firstClaimAt)))
        {
            firstFence = await firstScope.ClaimRepository.TryClaimAsync(
                botKey,
                inboxId,
                TimeSpan.FromSeconds(60)
            );
        }

        Assert.NotNull(firstFence);
        Assert.Equal(2L, firstFence!.ConcurrencyVersion);
        Assert.Equal(firstClaimAt.AddSeconds(60), firstFence.LeaseUntil);

        await using (
            var busyScope = CreateClaimScope(
                new FixedTimeProvider(firstFence.LeaseUntil.AddMicroseconds(-1))
            )
        )
        {
            Assert.Null(
                await busyScope.ClaimRepository.TryClaimAsync(
                    botKey,
                    inboxId,
                    TimeSpan.FromSeconds(60)
                )
            );
        }

        var stillFirst = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );
        Assert.Equal(firstFence.LeaseToken, stillFirst.LeaseOwner);
        Assert.Equal(1, stillFirst.Attempts);
        Assert.Equal(2L, stillFirst.ConcurrencyVersion);

        var takeoverAt = firstFence.LeaseUntil;
        TelegramInboxLeaseFence? secondFence;
        await using (var takeoverScope = CreateClaimScope(new FixedTimeProvider(takeoverAt)))
        {
            secondFence = await takeoverScope.ClaimRepository.TryClaimAsync(
                botKey,
                inboxId,
                TimeSpan.FromSeconds(60)
            );
        }

        Assert.NotNull(secondFence);
        Assert.NotEqual(firstFence.LeaseToken, secondFence!.LeaseToken);
        Assert.Equal(3L, secondFence.ConcurrencyVersion);
        Assert.Equal(takeoverAt.AddSeconds(60), secondFence.LeaseUntil);

        var afterTakeover = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, afterTakeover.Status);
        Assert.Equal(secondFence.LeaseToken, afterTakeover.LeaseOwner);
        Assert.Equal(2, afterTakeover.Attempts);
        Assert.Equal(3L, afterTakeover.ConcurrencyVersion);

        await using (var rejectDb = this.fixture.CreateRuntimeContext())
        {
            var row = await rejectDb
                .Set<TelegramInboxRow>()
                .SingleAsync(item => item.Id == inboxId);
            Assert.True(
                TelegramInboxLeaseTransitions.TryReject(row, secondFence, takeoverAt.AddSeconds(5))
            );
            await rejectDb.SaveChangesAsync();
        }

        await using (
            var terminalScope = CreateClaimScope(new FixedTimeProvider(takeoverAt.AddMinutes(5)))
        )
        {
            Assert.Null(
                await terminalScope.ClaimRepository.TryClaimAsync(
                    botKey,
                    inboxId,
                    TimeSpan.FromSeconds(60)
                )
            );
        }

        var afterTerminal = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.RejectedStatus, afterTerminal.Status);
        Assert.Null(afterTerminal.LeaseOwner);
        Assert.Null(afterTerminal.LeaseUntil);
        Assert.Equal(2, afterTerminal.Attempts);
        Assert.Equal(4L, afterTerminal.ConcurrencyVersion);
    }

    [Fact]
    public async Task TryClaimAsync_rolls_back_on_commit_expiry_and_rejects_overflow_active_tx_pretracked_and_dirty_context()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("claim-guards");
        var inboxId = await SeedReceivedRowAsync(botKey, TelegramInboxClaimDatabaseTests.baseTime);
        var otherInboxId = await SeedReceivedRowAsync(
            botKey,
            TelegramInboxClaimDatabaseTests.baseTime
        );

        var claimStart = TelegramInboxClaimDatabaseTests.baseTime.AddSeconds(15);
        var leaseDuration = TimeSpan.FromSeconds(10);
        var scriptedClock = new ScriptedTimeProvider(claimStart, claimStart.Add(leaseDuration));

        await using (var expiryScope = CreateClaimScope(scriptedClock))
        {
            var expiredFence = await expiryScope.ClaimRepository.TryClaimAsync(
                botKey,
                inboxId,
                leaseDuration
            );
            Assert.Null(expiredFence);
        }

        var afterExpiredCommit = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ReceivedStatus, afterExpiredCommit.Status);
        Assert.Null(afterExpiredCommit.LeaseOwner);
        Assert.Null(afterExpiredCommit.LeaseUntil);
        Assert.Equal(0, afterExpiredCommit.Attempts);
        Assert.Equal(1L, afterExpiredCommit.ConcurrencyVersion);

        await using (
            var overflowScope = CreateClaimScope(
                new FixedTimeProvider(DateTimeOffset.MaxValue.AddSeconds(-5))
            )
        )
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                overflowScope.ClaimRepository.TryClaimAsync(
                    botKey,
                    inboxId,
                    TimeSpan.FromSeconds(10)
                )
            );
        }

        await using (var activeTxScope = CreateClaimScope())
        {
            await using var existingTx =
                await activeTxScope.DbContext.Database.BeginTransactionAsync();
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                activeTxScope.ClaimRepository.TryClaimAsync(
                    botKey,
                    inboxId,
                    TimeSpan.FromSeconds(30)
                )
            );
        }

        await using (var pretrackedScope = CreateClaimScope())
        {
            _ = await pretrackedScope
                .DbContext.Set<TelegramInboxRow>()
                .SingleAsync(row => row.Id == inboxId);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                pretrackedScope.ClaimRepository.TryClaimAsync(
                    botKey,
                    inboxId,
                    TimeSpan.FromSeconds(30)
                )
            );
        }

        await using (var dirtyScope = CreateClaimScope(autoDetectChanges: false))
        {
            var unrelated = await dirtyScope
                .DbContext.Set<TelegramInboxRow>()
                .SingleAsync(row => row.Id == otherInboxId);
            unrelated.Attempts = 9;

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                dirtyScope.ClaimRepository.TryClaimAsync(botKey, inboxId, TimeSpan.FromSeconds(30))
            );
        }

        var unchangedTarget = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );
        var unchangedOther = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            otherInboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ReceivedStatus, unchangedTarget.Status);
        Assert.Equal(0, unchangedTarget.Attempts);
        Assert.Equal(1L, unchangedTarget.ConcurrencyVersion);
        Assert.Equal(0, unchangedOther.Attempts);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class ScriptedTimeProvider(params DateTimeOffset[] timestamps) : TimeProvider
    {
        private int index = -1;

        public override DateTimeOffset GetUtcNow()
        {
            var next = Interlocked.Increment(ref this.index);
            return timestamps[Math.Min(next, timestamps.Length - 1)];
        }
    }

    private sealed class ClaimScope(ServiceProvider provider, AsyncServiceScope scope)
        : IAsyncDisposable
    {
        public ITelegramInboxClaimRepository ClaimRepository =>
            scope.ServiceProvider.GetRequiredService<ITelegramInboxClaimRepository>();

        public BrewBotDbContext DbContext =>
            scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();

        public async ValueTask DisposeAsync()
        {
            await scope.DisposeAsync();
            await provider.DisposeAsync();
        }
    }
}
