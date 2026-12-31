using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class TelegramInboxBoundDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private static readonly DateTimeOffset baseTime = new(2026, 12, 30, 16, 0, 0, TimeSpan.Zero);

    private readonly OwnedPersistenceFixture fixture = fixture;

    private BoundScope CreateBoundScope(
        TimeProvider? clock = null,
        ITelegramIdentityResolver? resolverOverride = null,
        QueryTrackingBehavior trackingBehavior = QueryTrackingBehavior.TrackAll,
        bool autoDetectChanges = true
    )
    {
        var services = new ServiceCollection();
        services.AddSingleton(
            clock ?? new FixedTimeProvider(TelegramInboxBoundDatabaseTests.baseTime)
        );
        services.AddDbContext<BrewBotDbContext>(options =>
        {
            options.UseNpgsql(this.fixture.Lease.RuntimeDataSource);
            options.UseQueryTrackingBehavior(trackingBehavior);
        });
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<ITelegramInboxReceiver, TelegramInboxReceiver>();
        services.AddScoped<ITelegramInboxClaimRepository, TelegramInboxClaimRepository>();
        if (resolverOverride is not null)
        {
            services.AddSingleton(resolverOverride);
        }
        else
        {
            services.AddScoped<ITelegramIdentityResolver, TelegramIdentityReadRepository>();
        }

        services.AddScoped<ITelegramInboxBindRepository, TelegramInboxBindRepository>();
        services.AddScoped<ITelegramInboxBoundReader, TelegramInboxBoundReader>();

        var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        var scope = provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
        dbContext.ChangeTracker.AutoDetectChangesEnabled = autoDetectChanges;
        return new BoundScope(provider, scope);
    }

    private async Task<(
        Guid InboxId,
        long UpdateId,
        TelegramInboxBindReceipt Receipt,
        DateTimeOffset BoundAt
    )> ReceiveClaimAndBindAsync(
        string botKey,
        long telegramUserId,
        long telegramMessageId,
        string text,
        TimeSpan? leaseDuration = null
    )
    {
        var updateId = TelegramInboxTestHarness.NextUpdateId();
        var receiveAt = TelegramInboxBoundDatabaseTests.baseTime.AddSeconds(1);
        var claimAt = TelegramInboxBoundDatabaseTests.baseTime.AddSeconds(5);
        var bindAt = TelegramInboxBoundDatabaseTests.baseTime.AddSeconds(10);

        TelegramInboxReceiveReceipt received;
        await using (var scope = this.CreateBoundScope(new FixedTimeProvider(receiveAt)))
        {
            received = await scope.Receiver.ReceiveAsync(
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

        Assert.True(received.Inserted);

        TelegramInboxLeaseFence? claimFence;
        await using (var scope = this.CreateBoundScope(new FixedTimeProvider(claimAt)))
        {
            claimFence = await scope.ClaimRepository.TryClaimAsync(
                botKey,
                received.InboxId,
                leaseDuration ?? TimeSpan.FromMinutes(2)
            );
        }

        Assert.NotNull(claimFence);

        TelegramInboxBindReceipt? bindReceipt;
        await using (var scope = this.CreateBoundScope(new FixedTimeProvider(bindAt)))
        {
            bindReceipt = await scope.BindRepository.TryBindAsync(botKey, claimFence!);
        }

        Assert.NotNull(bindReceipt);
        return (received.InboxId, updateId, bindReceipt!, bindAt);
    }

    [Fact]
    public async Task Receiver_duplicate_claim_bind_read_returns_original_exact_text_without_mutations_or_tracking()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("bound-ok");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramInboxBoundDatabaseTests.baseTime
        );
        const long originalMessageId = 777_001L;
        const string originalText = "  /status\nbrew  ";

        var (inboxId, updateId, receipt, bindAt) = await this.ReceiveClaimAndBindAsync(
            botKey,
            sender.TelegramUserId,
            originalMessageId,
            originalText
        );

        await using (
            var dupScope = this.CreateBoundScope(new FixedTimeProvider(bindAt.AddSeconds(1)))
        )
        {
            var duplicate = await dupScope.Receiver.ReceiveAsync(
                new TelegramInboxReceiveRequest(
                    botKey,
                    updateId,
                    sender.TelegramUserId,
                    sender.TelegramUserId,
                    999_999L,
                    "ALTERED BODY"
                )
            );
            Assert.False(duplicate.Inserted);
            Assert.Equal(inboxId, duplicate.InboxId);
        }

        TelegramInboxBoundMessage? result;
        await using (
            var readScope = this.CreateBoundScope(
                clock: new FixedTimeProvider(bindAt.AddSeconds(2)),
                trackingBehavior: QueryTrackingBehavior.NoTracking,
                autoDetectChanges: false
            )
        )
        {
            result = await readScope.BoundReader.TryReadAsync(botKey, receipt);
            Assert.Empty(readScope.DbContext.ChangeTracker.Entries<TelegramInboxRow>());
            Assert.Null(readScope.DbContext.Database.CurrentTransaction);
        }

        Assert.NotNull(result);
        Assert.Equal(updateId, result!.UpdateId);
        Assert.Equal(originalMessageId, result.TelegramMessageId);
        Assert.Equal(inboxId, result.Message.CorrelationId);
        Assert.Equal(sender.TelegramUserId, result.Message.SenderTelegramUserId);
        Assert.Equal(sender.TelegramUserId, result.Message.PrivateChatId);
        Assert.Equal(sender.UserId!.Value, result.Message.VerifiedOwnerUserId);
        Assert.Equal(originalText, result.Message.Text);

        var stored = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, stored.Status);
        Assert.Equal(sender.UserId.Value, stored.VerifiedUserId);
        Assert.Equal(receipt.Fence.LeaseToken, stored.LeaseOwner);
        Assert.Equal(receipt.Fence.LeaseUntil, stored.LeaseUntil);
        Assert.Equal(1, stored.Attempts);
        Assert.Equal(3L, stored.ConcurrencyVersion);
        Assert.Equal(bindAt, stored.UpdatedAt);
        Assert.Null(stored.ErrorCode);
    }

    [Fact]
    public async Task TryReadAsync_returns_null_for_wrong_bot_old_fence_expired_lease_and_takeover_without_resolving()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("bound-stale-a");
        var otherBotKey = TelegramInboxTestHarness.UniqueBotKey("bound-stale-b");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramInboxBoundDatabaseTests.baseTime
        );
        var (inboxId, _, receipt, bindAt) = await this.ReceiveClaimAndBindAsync(
            botKey,
            sender.TelegramUserId,
            101L,
            "keep secret",
            TimeSpan.FromSeconds(30)
        );
        var spyResolver = new SpyIdentityResolver();

        await using (
            var scope = this.CreateBoundScope(
                new FixedTimeProvider(bindAt.AddSeconds(1)),
                spyResolver
            )
        )
        {
            Assert.Null(await scope.BoundReader.TryReadAsync(otherBotKey, receipt));
            Assert.Null(
                await scope.BoundReader.TryReadAsync(
                    botKey,
                    receipt with
                    {
                        Fence = receipt.Fence with { InboxId = Guid.NewGuid() },
                    }
                )
            );
            Assert.Null(
                await scope.BoundReader.TryReadAsync(
                    botKey,
                    receipt with
                    {
                        Fence = receipt.Fence with { LeaseToken = Guid.NewGuid() },
                    }
                )
            );
            Assert.Null(
                await scope.BoundReader.TryReadAsync(
                    botKey,
                    receipt with
                    {
                        Fence = receipt.Fence with
                        {
                            ConcurrencyVersion = receipt.Fence.ConcurrencyVersion - 1L,
                        },
                    }
                )
            );
            Assert.Null(
                await scope.BoundReader.TryReadAsync(
                    botKey,
                    receipt with
                    {
                        Fence = receipt.Fence with
                        {
                            LeaseUntil = receipt.Fence.LeaseUntil.AddSeconds(5),
                        },
                    }
                )
            );
            Assert.Empty(scope.DbContext.ChangeTracker.Entries<TelegramInboxRow>());
        }

        await using (
            var expiredScope = this.CreateBoundScope(
                new FixedTimeProvider(receipt.Fence.LeaseUntil),
                spyResolver
            )
        )
        {
            Assert.Null(await expiredScope.BoundReader.TryReadAsync(botKey, receipt));
            Assert.Empty(expiredScope.DbContext.ChangeTracker.Entries<TelegramInboxRow>());
        }

        TelegramInboxLeaseFence? takeoverFence;
        await using (
            var takeoverScope = this.CreateBoundScope(
                new FixedTimeProvider(receipt.Fence.LeaseUntil)
            )
        )
        {
            takeoverFence = await takeoverScope.ClaimRepository.TryClaimAsync(
                botKey,
                inboxId,
                TimeSpan.FromSeconds(30)
            );
        }

        Assert.NotNull(takeoverFence);

        await using (
            var oldWorkerScope = this.CreateBoundScope(
                new FixedTimeProvider(receipt.Fence.LeaseUntil.AddSeconds(1)),
                spyResolver
            )
        )
        {
            Assert.Null(await oldWorkerScope.BoundReader.TryReadAsync(botKey, receipt));
            Assert.Empty(oldWorkerScope.DbContext.ChangeTracker.Entries<TelegramInboxRow>());
        }

        Assert.Equal(0, spyResolver.ResolveCalls);

        var stored = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );
        Assert.Equal(takeoverFence!.LeaseToken, stored.LeaseOwner);
        Assert.Equal(4L, stored.ConcurrencyVersion);
        Assert.Equal(2, stored.Attempts);
        Assert.Null(stored.ErrorCode);
    }

    [Fact]
    public async Task TryReadAsync_returns_null_for_mismatched_owner_identity_revoked_access_and_invalid_row_or_payload()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("bound-deny");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramInboxBoundDatabaseTests.baseTime
        );
        var (inboxId, _, receipt, bindAt) = await this.ReceiveClaimAndBindAsync(
            botKey,
            sender.TelegramUserId,
            202L,
            "private text"
        );
        var readAt = bindAt.AddSeconds(2);
        var spyResolver = new SpyIdentityResolver();

        await using (var scope = this.CreateBoundScope(new FixedTimeProvider(readAt), spyResolver))
        {
            Assert.Null(
                await scope.BoundReader.TryReadAsync(
                    botKey,
                    receipt with
                    {
                        VerifiedOwnerUserId = Guid.NewGuid(),
                    }
                )
            );
            Assert.Empty(scope.DbContext.ChangeTracker.Entries<TelegramInboxRow>());
        }

        Assert.Equal(0, spyResolver.ResolveCalls);

        await using (var scope = this.CreateBoundScope(new FixedTimeProvider(readAt)))
        {
            Assert.Null(
                await scope.BoundReader.TryReadAsync(
                    botKey,
                    receipt with
                    {
                        IdentityId = Guid.NewGuid(),
                    }
                )
            );
            Assert.Empty(scope.DbContext.ChangeTracker.Entries<TelegramInboxRow>());
        }

        await using (var revokeDb = this.fixture.CreateRuntimeContext())
        {
            var access = await revokeDb
                .Set<TelegramAccessRow>()
                .SingleAsync(row => row.Id == sender.AccessId!.Value);
            access.Allowed = false;
            access.UpdatedAt = readAt;
            access.ConcurrencyVersion += 1L;
            await revokeDb.SaveChangesAsync();
        }

        await using (var scope = this.CreateBoundScope(new FixedTimeProvider(readAt.AddSeconds(1))))
        {
            Assert.Null(await scope.BoundReader.TryReadAsync(botKey, receipt));
            Assert.Empty(scope.DbContext.ChangeTracker.Entries<TelegramInboxRow>());
        }

        var unchanged = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, unchanged.Status);
        Assert.Equal(3L, unchanged.ConcurrencyVersion);
        Assert.Equal(sender.UserId!.Value, unchanged.VerifiedUserId);
        Assert.Null(unchanged.ErrorCode);

        // Invalid stored payload -> null with no mutation.
        var badPayloadSender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramInboxBoundDatabaseTests.baseTime
        );
        var (badPayloadInboxId, _, badPayloadReceipt, badPayloadBindAt) =
            await this.ReceiveClaimAndBindAsync(
                botKey,
                badPayloadSender.TelegramUserId,
                303L,
                "initial"
            );
        await using (var mutateDb = this.fixture.CreateRuntimeContext())
        {
            const string invalidJson = """{"message_id": 303, "text": "initial", "extra": true}""";
            var updated = await mutateDb.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE brew.telegram_inbox SET raw_update = CAST({invalidJson} AS jsonb) WHERE id = {badPayloadInboxId}"
            );
            Assert.Equal(1, updated);
        }

        var badPayloadSpy = new SpyIdentityResolver(
            new TelegramIdentityLink(
                badPayloadSender.UserId!.Value,
                badPayloadSender.IdentityId!.Value
            )
        );
        await using (
            var scope = this.CreateBoundScope(
                new FixedTimeProvider(badPayloadBindAt.AddSeconds(1)),
                badPayloadSpy
            )
        )
        {
            Assert.Null(await scope.BoundReader.TryReadAsync(botKey, badPayloadReceipt));
            Assert.Empty(scope.DbContext.ChangeTracker.Entries<TelegramInboxRow>());
        }

        Assert.Equal(1, badPayloadSpy.ResolveCalls);

        // Invalid stored chat_id != telegram_user_id -> null without calling resolver.
        var badChatSpy = new SpyIdentityResolver();
        await using (var mutateDb = this.fixture.CreateRuntimeContext())
        {
            var updated = await mutateDb.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE brew.telegram_inbox SET chat_id = {-100123456L} WHERE id = {badPayloadInboxId}"
            );
            Assert.Equal(1, updated);
        }

        await using (
            var scope = this.CreateBoundScope(
                new FixedTimeProvider(badPayloadBindAt.AddSeconds(2)),
                badChatSpy
            )
        )
        {
            Assert.Null(await scope.BoundReader.TryReadAsync(botKey, badPayloadReceipt));
            Assert.Empty(scope.DbContext.ChangeTracker.Entries<TelegramInboxRow>());
        }

        Assert.Equal(0, badChatSpy.ResolveCalls);

        var badRowAfter = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            badPayloadInboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, badRowAfter.Status);
        Assert.Equal(3L, badRowAfter.ConcurrencyVersion);
        Assert.Null(badRowAfter.ErrorCode);
    }

    [Fact]
    public async Task TryReadAsync_returns_null_on_expiry_during_resolution_or_before_return_and_propagates_resolver_error()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("bound-expiry");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramInboxBoundDatabaseTests.baseTime
        );
        var (inboxId, _, receipt, bindAt) = await this.ReceiveClaimAndBindAsync(
            botKey,
            sender.TelegramUserId,
            404L,
            "ephemeral",
            TimeSpan.FromSeconds(30)
        );

        var expiryAfterResolveClock = new ScriptedTimeProvider(
            bindAt.AddSeconds(1),
            receipt.Fence.LeaseUntil
        );
        await using (var scope = this.CreateBoundScope(expiryAfterResolveClock))
        {
            Assert.Null(await scope.BoundReader.TryReadAsync(botKey, receipt));
            Assert.Empty(scope.DbContext.ChangeTracker.Entries<TelegramInboxRow>());
        }

        var expiryBeforeReturnClock = new ScriptedTimeProvider(
            bindAt.AddSeconds(1),
            bindAt.AddSeconds(2),
            receipt.Fence.LeaseUntil
        );
        await using (var scope = this.CreateBoundScope(expiryBeforeReturnClock))
        {
            Assert.Null(await scope.BoundReader.TryReadAsync(botKey, receipt));
            Assert.Empty(scope.DbContext.ChangeTracker.Entries<TelegramInboxRow>());
        }

        var expectedError = new InvalidOperationException("simulated resolver failure");
        await using (
            var errorScope = this.CreateBoundScope(
                new FixedTimeProvider(bindAt.AddSeconds(1)),
                new ThrowingIdentityResolver(expectedError)
            )
        )
        {
            var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                errorScope.BoundReader.TryReadAsync(botKey, receipt)
            );
            Assert.Same(expectedError, actual);
            Assert.Empty(errorScope.DbContext.ChangeTracker.Entries<TelegramInboxRow>());
        }

        var stored = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, stored.Status);
        Assert.Equal(3L, stored.ConcurrencyVersion);
        Assert.Equal(receipt.Fence.LeaseToken, stored.LeaseOwner);
        Assert.Null(stored.ErrorCode);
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

    private sealed class SpyIdentityResolver(TelegramIdentityLink? result = null)
        : ITelegramIdentityResolver
    {
        public int ResolveCalls { get; private set; }

        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        )
        {
            this.ResolveCalls++;
            return Task.FromResult(result);
        }
    }

    private sealed class ThrowingIdentityResolver(Exception exception) : ITelegramIdentityResolver
    {
        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        ) => Task.FromException<TelegramIdentityLink?>(exception);
    }

    private sealed class BoundScope(ServiceProvider provider, AsyncServiceScope scope)
        : IAsyncDisposable
    {
        public ITelegramInboxReceiver Receiver =>
            scope.ServiceProvider.GetRequiredService<ITelegramInboxReceiver>();

        public ITelegramInboxClaimRepository ClaimRepository =>
            scope.ServiceProvider.GetRequiredService<ITelegramInboxClaimRepository>();

        public ITelegramInboxBindRepository BindRepository =>
            scope.ServiceProvider.GetRequiredService<ITelegramInboxBindRepository>();

        public ITelegramInboxBoundReader BoundReader =>
            scope.ServiceProvider.GetRequiredService<ITelegramInboxBoundReader>();

        public BrewBotDbContext DbContext =>
            scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();

        public async ValueTask DisposeAsync()
        {
            await scope.DisposeAsync();
            await provider.DisposeAsync();
        }
    }
}
