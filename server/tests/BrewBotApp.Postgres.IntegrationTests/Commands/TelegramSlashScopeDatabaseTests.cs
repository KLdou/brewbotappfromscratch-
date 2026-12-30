using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Communication.BrewDay;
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
        services.AddScoped(_ => new BrewBotDbContext(options));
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
}
