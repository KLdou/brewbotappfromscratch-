using System.Globalization;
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

public sealed class TelegramInboxBindDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private static readonly DateTimeOffset baseTime = new(2026, 12, 30, 16, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan barrierTimeout = TimeSpan.FromSeconds(10);

    private readonly OwnedPersistenceFixture fixture = fixture;

    private BindScope CreateBindScope(
        TimeProvider? clock = null,
        ITelegramIdentityResolver? resolverOverride = null,
        QueryTrackingBehavior trackingBehavior = QueryTrackingBehavior.TrackAll,
        bool autoDetectChanges = true
    )
    {
        var services = new ServiceCollection();
        services.AddSingleton(
            clock ?? new FixedTimeProvider(TelegramInboxBindDatabaseTests.baseTime)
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

        var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        var scope = provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
        dbContext.ChangeTracker.AutoDetectChangesEnabled = autoDetectChanges;
        return new BindScope(provider, scope);
    }

    private async Task<(Guid InboxId, TelegramInboxLeaseFence Fence)> ReceiveAndClaimAsync(
        string botKey,
        long telegramUserId,
        DateTimeOffset receiveAt,
        DateTimeOffset claimAt,
        TimeSpan? leaseDuration = null
    )
    {
        TelegramInboxReceiveReceipt receiveReceipt;
        await using (var receiveScope = CreateBindScope(new FixedTimeProvider(receiveAt)))
        {
            receiveReceipt = await receiveScope.Receiver.ReceiveAsync(
                new TelegramInboxReceiveRequest(
                    botKey,
                    TelegramInboxTestHarness.NextUpdateId(),
                    telegramUserId,
                    telegramUserId,
                    1001L,
                    "Check mash temp"
                )
            );
        }

        Assert.True(receiveReceipt.Inserted);

        TelegramInboxLeaseFence? fence;
        await using (var claimScope = CreateBindScope(new FixedTimeProvider(claimAt)))
        {
            fence = await claimScope.ClaimRepository.TryClaimAsync(
                botKey,
                receiveReceipt.InboxId,
                leaseDuration ?? TimeSpan.FromMinutes(1)
            );
        }

        Assert.NotNull(fence);
        return (receiveReceipt.InboxId, fence!);
    }

    [Fact]
    public async Task Receiver_claim_bind_persists_verified_owner_under_no_tracking_and_disabled_auto_detect_and_detaches_row()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("bind-primary");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramInboxBindDatabaseTests.baseTime
        );

        var receiveAt = TelegramInboxBindDatabaseTests.baseTime.AddSeconds(1);
        var claimAt = TelegramInboxBindDatabaseTests.baseTime.AddSeconds(5);
        var (inboxId, claimFence) = await ReceiveAndClaimAsync(
            botKey,
            sender.TelegramUserId,
            receiveAt,
            claimAt,
            TimeSpan.FromMinutes(2)
        );

        var subMicrosecondBindNow = new DateTimeOffset(
            2026,
            12,
            30,
            19,
            0,
            15,
            TimeSpan.FromHours(3)
        ).AddTicks(1234567L);
        var expectedBindNowUtc = new DateTimeOffset(
            subMicrosecondBindNow.UtcTicks - (subMicrosecondBindNow.UtcTicks % 10L),
            TimeSpan.Zero
        );

        TelegramInboxBindReceipt? receipt;
        await using (
            var bindScope = CreateBindScope(
                clock: new FixedTimeProvider(subMicrosecondBindNow),
                trackingBehavior: QueryTrackingBehavior.NoTracking,
                autoDetectChanges: false
            )
        )
        {
            receipt = await bindScope.BindRepository.TryBindAsync(botKey, claimFence);
            Assert.Empty(bindScope.DbContext.ChangeTracker.Entries<TelegramInboxRow>());
        }

        Assert.NotNull(receipt);
        Assert.Equal(inboxId, receipt!.Fence.InboxId);
        Assert.Equal(claimFence.LeaseToken, receipt.Fence.LeaseToken);
        Assert.Equal(3L, receipt.Fence.ConcurrencyVersion);
        Assert.Equal(claimFence.LeaseUntil, receipt.Fence.LeaseUntil);
        Assert.Equal(sender.UserId!.Value, receipt.VerifiedOwnerUserId);
        Assert.Equal(sender.IdentityId!.Value, receipt.IdentityId);

        var stored = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, stored.Status);
        Assert.Equal(sender.UserId.Value, stored.VerifiedUserId);
        Assert.Equal(claimFence.LeaseToken, stored.LeaseOwner);
        Assert.Equal(claimFence.LeaseUntil, stored.LeaseUntil);
        Assert.Equal(1, stored.Attempts);
        Assert.Equal(3L, stored.ConcurrencyVersion);
        Assert.Equal(expectedBindNowUtc, stored.UpdatedAt);
        Assert.Null(stored.ErrorCode);
    }

    [Fact]
    public async Task Concurrent_bind_with_same_original_fence_succeeds_once_and_loser_returns_null()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("bind-race");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramInboxBindDatabaseTests.baseTime
        );
        var (inboxId, claimFence) = await ReceiveAndClaimAsync(
            botKey,
            sender.TelegramUserId,
            TelegramInboxBindDatabaseTests.baseTime.AddSeconds(1),
            TelegramInboxBindDatabaseTests.baseTime.AddSeconds(5),
            TimeSpan.FromMinutes(2)
        );
        var bindAt = TelegramInboxBindDatabaseTests.baseTime.AddSeconds(10);

        using var barrier = new Barrier(2);
        using var abortCts = new CancellationTokenSource();

        async Task<TelegramInboxBindReceipt?> RunWorkerAsync(string workerLabel)
        {
            await using var scope = CreateBindScope(new FixedTimeProvider(bindAt));

            bool synced;
            try
            {
                synced = barrier.SignalAndWait(
                    TelegramInboxBindDatabaseTests.barrierTimeout,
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
                    $"Bind worker {workerLabel} failed to synchronize within {TelegramInboxBindDatabaseTests.barrierTimeout}."
                );
            }

            return await scope.BindRepository.TryBindAsync(botKey, claimFence);
        }

        var outcomes = await Task.WhenAll(
            Task.Run(() => RunWorkerAsync("A")),
            Task.Run(() => RunWorkerAsync("B"))
        );

        var winner = Assert.Single(outcomes, item => item is not null)!;
        Assert.Single(outcomes, item => item is null);
        Assert.Equal(3L, winner.Fence.ConcurrencyVersion);
        Assert.Equal(sender.UserId!.Value, winner.VerifiedOwnerUserId);
        Assert.Equal(sender.IdentityId!.Value, winner.IdentityId);

        var persisted = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, persisted.Status);
        Assert.Equal(sender.UserId.Value, persisted.VerifiedUserId);
        Assert.Equal(claimFence.LeaseToken, persisted.LeaseOwner);
        Assert.Equal(1, persisted.Attempts);
        Assert.Equal(3L, persisted.ConcurrencyVersion);
    }

    [Fact]
    public async Task TryBindAsync_leaves_row_unchanged_for_missing_wrong_bot_stale_and_expired_fences()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("bind-stale-a");
        var otherBotKey = TelegramInboxTestHarness.UniqueBotKey("bind-stale-b");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramInboxBindDatabaseTests.baseTime
        );
        var claimAt = TelegramInboxBindDatabaseTests.baseTime.AddSeconds(5);
        var (inboxId, claimFence) = await ReceiveAndClaimAsync(
            botKey,
            sender.TelegramUserId,
            TelegramInboxBindDatabaseTests.baseTime.AddSeconds(1),
            claimAt,
            TimeSpan.FromSeconds(60)
        );

        var spyResolver = new SpyIdentityResolver();
        var liveAt = claimAt.AddSeconds(10);

        await using (var scope = CreateBindScope(new FixedTimeProvider(liveAt), spyResolver))
        {
            Assert.Null(
                await scope.BindRepository.TryBindAsync(
                    botKey,
                    claimFence with
                    {
                        InboxId = Guid.NewGuid(),
                    }
                )
            );
            Assert.Null(await scope.BindRepository.TryBindAsync(otherBotKey, claimFence));
            Assert.Null(
                await scope.BindRepository.TryBindAsync(
                    botKey,
                    claimFence with
                    {
                        LeaseToken = Guid.NewGuid(),
                    }
                )
            );
            Assert.Null(
                await scope.BindRepository.TryBindAsync(
                    botKey,
                    claimFence with
                    {
                        ConcurrencyVersion = claimFence.ConcurrencyVersion + 1L,
                    }
                )
            );
        }

        await using (
            var expiredScope = CreateBindScope(
                new FixedTimeProvider(claimFence.LeaseUntil),
                spyResolver
            )
        )
        {
            Assert.Null(await expiredScope.BindRepository.TryBindAsync(botKey, claimFence));
        }

        Assert.Equal(0, spyResolver.ResolveCalls);

        var persisted = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            inboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, persisted.Status);
        Assert.Null(persisted.VerifiedUserId);
        Assert.Equal(claimFence.LeaseToken, persisted.LeaseOwner);
        Assert.Equal(claimFence.LeaseUntil, persisted.LeaseUntil);
        Assert.Equal(1, persisted.Attempts);
        Assert.Equal(2L, persisted.ConcurrencyVersion);
        Assert.Null(persisted.ErrorCode);
    }

    [Fact]
    public async Task TryBindAsync_rejects_revoked_and_reassigned_sender_after_takeover_without_transferring_owner()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("bind-takeover");

        // Part A: revoked sender after lease takeover.
        var revokedSender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramInboxBindDatabaseTests.baseTime
        );
        var (revokedInboxId, revokedFence1) = await ReceiveAndClaimAsync(
            botKey,
            revokedSender.TelegramUserId,
            TelegramInboxBindDatabaseTests.baseTime.AddSeconds(1),
            TelegramInboxBindDatabaseTests.baseTime.AddSeconds(5),
            TimeSpan.FromSeconds(30)
        );
        await using (
            var firstBindScope = CreateBindScope(
                new FixedTimeProvider(TelegramInboxBindDatabaseTests.baseTime.AddSeconds(10))
            )
        )
        {
            var bound = await firstBindScope.BindRepository.TryBindAsync(botKey, revokedFence1);
            Assert.NotNull(bound);
            Assert.Equal(revokedSender.UserId!.Value, bound!.VerifiedOwnerUserId);
        }

        var takeoverAt = revokedFence1.LeaseUntil;
        TelegramInboxLeaseFence? revokedFence2;
        await using (var takeoverScope = CreateBindScope(new FixedTimeProvider(takeoverAt)))
        {
            revokedFence2 = await takeoverScope.ClaimRepository.TryClaimAsync(
                botKey,
                revokedInboxId,
                TimeSpan.FromSeconds(30)
            );
        }

        Assert.NotNull(revokedFence2);

        await using (var revokeDb = this.fixture.CreateRuntimeContext())
        {
            var access = await revokeDb
                .Set<TelegramAccessRow>()
                .SingleAsync(row => row.Id == revokedSender.AccessId!.Value);
            access.Allowed = false;
            access.UpdatedAt = takeoverAt.AddSeconds(1);
            access.ConcurrencyVersion += 1L;
            await revokeDb.SaveChangesAsync();
        }

        await using (
            var deniedBindScope = CreateBindScope(new FixedTimeProvider(takeoverAt.AddSeconds(2)))
        )
        {
            Assert.Null(await deniedBindScope.BindRepository.TryBindAsync(botKey, revokedFence2!));
        }

        var afterRevoke = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            revokedInboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.RejectedStatus, afterRevoke.Status);
        Assert.Equal(TelegramInboxLeaseTransitions.AccessDeniedErrorCode, afterRevoke.ErrorCode);
        Assert.Null(afterRevoke.LeaseOwner);
        Assert.Null(afterRevoke.LeaseUntil);
        Assert.Equal(revokedSender.UserId!.Value, afterRevoke.VerifiedUserId);
        Assert.Equal(2, afterRevoke.Attempts);
        Assert.Equal(5L, afterRevoke.ConcurrencyVersion);

        // Part B: reassigned sender to a different internal user after takeover -> reject, never transfer.
        var reassignedSender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramInboxBindDatabaseTests.baseTime
        );
        var (reassignedInboxId, reassignedFence1) = await ReceiveAndClaimAsync(
            botKey,
            reassignedSender.TelegramUserId,
            TelegramInboxBindDatabaseTests.baseTime.AddSeconds(1),
            TelegramInboxBindDatabaseTests.baseTime.AddSeconds(5),
            TimeSpan.FromSeconds(30)
        );
        await using (
            var firstBindScope = CreateBindScope(
                new FixedTimeProvider(TelegramInboxBindDatabaseTests.baseTime.AddSeconds(10))
            )
        )
        {
            var bound = await firstBindScope.BindRepository.TryBindAsync(botKey, reassignedFence1);
            Assert.NotNull(bound);
            Assert.Equal(reassignedSender.UserId!.Value, bound!.VerifiedOwnerUserId);
        }

        var reassignTakeoverAt = reassignedFence1.LeaseUntil;
        TelegramInboxLeaseFence? reassignedFence2;
        await using (var takeoverScope = CreateBindScope(new FixedTimeProvider(reassignTakeoverAt)))
        {
            reassignedFence2 = await takeoverScope.ClaimRepository.TryClaimAsync(
                botKey,
                reassignedInboxId,
                TimeSpan.FromSeconds(30)
            );
        }

        Assert.NotNull(reassignedFence2);

        var replacementUserId = Guid.NewGuid();
        var replacementIdentityId = Guid.NewGuid();
        await using (var reassignDb = this.fixture.CreateRuntimeContext())
        {
            var oldIdentity = await reassignDb
                .Set<UserIdentityRow>()
                .SingleAsync(row => row.Id == reassignedSender.IdentityId!.Value);
            reassignDb.Set<UserIdentityRow>().Remove(oldIdentity);
            await reassignDb.SaveChangesAsync();

            reassignDb
                .Set<AppUserRow>()
                .Add(
                    new AppUserRow
                    {
                        Id = replacementUserId,
                        DisplayName = $"Reassigned-{reassignedSender.TelegramUserId}",
                        IsAdmin = false,
                        CreatedAt = reassignTakeoverAt.AddSeconds(1),
                        UpdatedAt = reassignTakeoverAt.AddSeconds(1),
                        ConcurrencyVersion = 1L,
                    }
                );
            reassignDb
                .Set<UserIdentityRow>()
                .Add(
                    new UserIdentityRow
                    {
                        Id = replacementIdentityId,
                        UserId = replacementUserId,
                        Provider = "Telegram",
                        ExternalUserId = reassignedSender.TelegramUserId.ToString(
                            CultureInfo.InvariantCulture
                        ),
                        TelegramChatId = reassignedSender.TelegramUserId,
                        CreatedAt = reassignTakeoverAt.AddSeconds(1),
                        UpdatedAt = reassignTakeoverAt.AddSeconds(1),
                        ConcurrencyVersion = 1L,
                    }
                );
            await reassignDb.SaveChangesAsync();
        }

        await using (
            var mismatchBindScope = CreateBindScope(
                new FixedTimeProvider(reassignTakeoverAt.AddSeconds(2))
            )
        )
        {
            Assert.Null(
                await mismatchBindScope.BindRepository.TryBindAsync(botKey, reassignedFence2!)
            );
        }

        var afterReassign = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            reassignedInboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.RejectedStatus, afterReassign.Status);
        Assert.Equal(TelegramInboxLeaseTransitions.AccessDeniedErrorCode, afterReassign.ErrorCode);
        Assert.Null(afterReassign.LeaseOwner);
        Assert.Null(afterReassign.LeaseUntil);
        Assert.Equal(reassignedSender.UserId!.Value, afterReassign.VerifiedUserId);
        Assert.NotEqual(replacementUserId, afterReassign.VerifiedUserId);
        Assert.Equal(2, afterReassign.Attempts);
        Assert.Equal(5L, afterReassign.ConcurrencyVersion);
    }

    [Fact]
    public async Task TryBindAsync_rejects_admin_without_allowlist_and_invalid_chat_without_resolving_chat_id()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("bind-denial");

        // Admin user without allowlist row must still be denied.
        var adminTelegramUserId = TelegramInboxTestHarness.NextSenderId();
        var adminUserId = Guid.NewGuid();
        await using (var db = this.fixture.CreateRuntimeContext())
        {
            db.Set<AppUserRow>()
                .Add(
                    new AppUserRow
                    {
                        Id = adminUserId,
                        DisplayName = $"AdminOnly-{adminTelegramUserId}",
                        IsAdmin = true,
                        CreatedAt = TelegramInboxBindDatabaseTests.baseTime,
                        UpdatedAt = TelegramInboxBindDatabaseTests.baseTime,
                        ConcurrencyVersion = 1L,
                    }
                );
            db.Set<UserIdentityRow>()
                .Add(
                    new UserIdentityRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = adminUserId,
                        Provider = "Telegram",
                        ExternalUserId = adminTelegramUserId.ToString(CultureInfo.InvariantCulture),
                        TelegramChatId = adminTelegramUserId,
                        CreatedAt = TelegramInboxBindDatabaseTests.baseTime,
                        UpdatedAt = TelegramInboxBindDatabaseTests.baseTime,
                        ConcurrencyVersion = 1L,
                    }
                );
            await db.SaveChangesAsync();
        }

        var (adminInboxId, adminFence) = await ReceiveAndClaimAsync(
            botKey,
            adminTelegramUserId,
            TelegramInboxBindDatabaseTests.baseTime.AddSeconds(1),
            TelegramInboxBindDatabaseTests.baseTime.AddSeconds(5)
        );
        await using (
            var adminBindScope = CreateBindScope(
                new FixedTimeProvider(TelegramInboxBindDatabaseTests.baseTime.AddSeconds(10))
            )
        )
        {
            Assert.Null(await adminBindScope.BindRepository.TryBindAsync(botKey, adminFence));
        }

        var afterAdmin = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            adminInboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.RejectedStatus, afterAdmin.Status);
        Assert.Equal(TelegramInboxLeaseTransitions.AccessDeniedErrorCode, afterAdmin.ErrorCode);
        Assert.Null(afterAdmin.VerifiedUserId);
        Assert.Null(afterAdmin.LeaseOwner);
        Assert.Null(afterAdmin.LeaseUntil);
        Assert.Equal(3L, afterAdmin.ConcurrencyVersion);

        // Non-private chat (ChatId != TelegramUserId) rejects without calling resolver even if sender is allowed.
        var allowedSender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramInboxBindDatabaseTests.baseTime
        );
        var groupInboxId = await TelegramInboxTestHarness.SeedReceivedInboxRowAsync(
            this.fixture,
            botKey,
            TelegramInboxTestHarness.NextUpdateId(),
            allowedSender.TelegramUserId,
            -100999888777L,
            TelegramInboxBindDatabaseTests.baseTime.AddSeconds(1),
            """{"message_id": 77, "text": "Group message"}"""
        );
        TelegramInboxLeaseFence? groupFence;
        await using (
            var claimScope = CreateBindScope(
                new FixedTimeProvider(TelegramInboxBindDatabaseTests.baseTime.AddSeconds(5))
            )
        )
        {
            groupFence = await claimScope.ClaimRepository.TryClaimAsync(
                botKey,
                groupInboxId,
                TimeSpan.FromMinutes(1)
            );
        }

        Assert.NotNull(groupFence);

        var spyResolver = new SpyIdentityResolver();
        await using (
            var groupBindScope = CreateBindScope(
                new FixedTimeProvider(TelegramInboxBindDatabaseTests.baseTime.AddSeconds(10)),
                spyResolver
            )
        )
        {
            Assert.Null(await groupBindScope.BindRepository.TryBindAsync(botKey, groupFence!));
        }

        Assert.Equal(0, spyResolver.ResolveCalls);

        var afterGroup = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            groupInboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.RejectedStatus, afterGroup.Status);
        Assert.Equal(TelegramInboxLeaseTransitions.AccessDeniedErrorCode, afterGroup.ErrorCode);
        Assert.Null(afterGroup.VerifiedUserId);
        Assert.Null(afterGroup.LeaseOwner);
        Assert.Null(afterGroup.LeaseUntil);
        Assert.Equal(3L, afterGroup.ConcurrencyVersion);
    }

    [Fact]
    public async Task TryBindAsync_rolls_back_on_expiry_after_resolve_and_before_commit_and_propagates_resolver_error()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("bind-expiry");
        var claimAt = TelegramInboxBindDatabaseTests.baseTime.AddSeconds(5);
        var leaseDuration = TimeSpan.FromSeconds(10);

        // 1. Expiry before commit on valid bind.
        var allowedSender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramInboxBindDatabaseTests.baseTime
        );
        var (bindExpireInboxId, bindExpireFence) = await ReceiveAndClaimAsync(
            botKey,
            allowedSender.TelegramUserId,
            TelegramInboxBindDatabaseTests.baseTime.AddSeconds(1),
            claimAt,
            leaseDuration
        );
        var bindCommitExpiryClock = new ScriptedTimeProvider(
            claimAt.AddSeconds(1),
            claimAt.AddSeconds(2),
            claimAt.Add(leaseDuration)
        );
        await using (var scope = CreateBindScope(bindCommitExpiryClock))
        {
            Assert.Null(await scope.BindRepository.TryBindAsync(botKey, bindExpireFence));
            Assert.Empty(scope.DbContext.ChangeTracker.Entries<TelegramInboxRow>());
        }

        var afterBindCommitExpiry = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            bindExpireInboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, afterBindCommitExpiry.Status);
        Assert.Null(afterBindCommitExpiry.VerifiedUserId);
        Assert.Equal(bindExpireFence.LeaseToken, afterBindCommitExpiry.LeaseOwner);
        Assert.Equal(2L, afterBindCommitExpiry.ConcurrencyVersion);

        // 2. Expiry before commit on rejection (original deadline still enforced).
        var deniedSenderId = TelegramInboxTestHarness.NextSenderId();
        var (rejectExpireInboxId, rejectExpireFence) = await ReceiveAndClaimAsync(
            botKey,
            deniedSenderId,
            TelegramInboxBindDatabaseTests.baseTime.AddSeconds(1),
            claimAt,
            leaseDuration
        );
        var rejectCommitExpiryClock = new ScriptedTimeProvider(
            claimAt.AddSeconds(1),
            claimAt.AddSeconds(2),
            claimAt.Add(leaseDuration)
        );
        await using (var scope = CreateBindScope(rejectCommitExpiryClock))
        {
            Assert.Null(await scope.BindRepository.TryBindAsync(botKey, rejectExpireFence));
            Assert.Empty(scope.DbContext.ChangeTracker.Entries<TelegramInboxRow>());
        }

        var afterRejectCommitExpiry = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            rejectExpireInboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, afterRejectCommitExpiry.Status);
        Assert.Null(afterRejectCommitExpiry.ErrorCode);
        Assert.Equal(rejectExpireFence.LeaseToken, afterRejectCommitExpiry.LeaseOwner);
        Assert.Equal(2L, afterRejectCommitExpiry.ConcurrencyVersion);

        // 3. Expiry right after async resolution rolls back without persisting bind.
        var (postResolveExpireInboxId, postResolveExpireFence) = await ReceiveAndClaimAsync(
            botKey,
            allowedSender.TelegramUserId,
            TelegramInboxBindDatabaseTests.baseTime.AddSeconds(1),
            claimAt,
            leaseDuration
        );
        var postResolveExpiryClock = new ScriptedTimeProvider(
            claimAt.AddSeconds(1),
            claimAt.Add(leaseDuration)
        );
        await using (var scope = CreateBindScope(postResolveExpiryClock))
        {
            Assert.Null(await scope.BindRepository.TryBindAsync(botKey, postResolveExpireFence));
            Assert.Empty(scope.DbContext.ChangeTracker.Entries<TelegramInboxRow>());
        }

        var afterPostResolveExpiry = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            postResolveExpireInboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, afterPostResolveExpiry.Status);
        Assert.Null(afterPostResolveExpiry.VerifiedUserId);
        Assert.Equal(2L, afterPostResolveExpiry.ConcurrencyVersion);

        // 4. Resolver failure propagates cleanly with no persisted changes and detached row.
        var expectedError = new InvalidOperationException("simulated resolver failure");
        await using (
            var errorScope = CreateBindScope(
                new FixedTimeProvider(claimAt.AddSeconds(1)),
                new ThrowingIdentityResolver(expectedError)
            )
        )
        {
            var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                errorScope.BindRepository.TryBindAsync(botKey, postResolveExpireFence)
            );
            Assert.Same(expectedError, actual);
            Assert.Empty(errorScope.DbContext.ChangeTracker.Entries<TelegramInboxRow>());
        }

        var afterResolverError = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            postResolveExpireInboxId
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, afterResolverError.Status);
        Assert.Null(afterResolverError.VerifiedUserId);
        Assert.Equal(2L, afterResolverError.ConcurrencyVersion);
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

    private sealed class SpyIdentityResolver : ITelegramIdentityResolver
    {
        public int ResolveCalls { get; private set; }

        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        )
        {
            this.ResolveCalls++;
            return Task.FromResult<TelegramIdentityLink?>(null);
        }
    }

    private sealed class ThrowingIdentityResolver(Exception exception) : ITelegramIdentityResolver
    {
        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        ) => Task.FromException<TelegramIdentityLink?>(exception);
    }

    private sealed class BindScope(ServiceProvider provider, AsyncServiceScope scope)
        : IAsyncDisposable
    {
        public ITelegramInboxReceiver Receiver =>
            scope.ServiceProvider.GetRequiredService<ITelegramInboxReceiver>();

        public ITelegramInboxClaimRepository ClaimRepository =>
            scope.ServiceProvider.GetRequiredService<ITelegramInboxClaimRepository>();

        public ITelegramInboxBindRepository BindRepository =>
            scope.ServiceProvider.GetRequiredService<ITelegramInboxBindRepository>();

        public BrewBotDbContext DbContext =>
            scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();

        public async ValueTask DisposeAsync()
        {
            await scope.DisposeAsync();
            await provider.DisposeAsync();
        }
    }
}
