using System.Globalization;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Communication.Recovery;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class TelegramReceiptPreparationFenceTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private static readonly DateTimeOffset baseTime = new(2026, 12, 31, 10, 0, 0, TimeSpan.Zero);

    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Fenced_prepare_creates_entry_replays_same_update_and_binds_alias_for_new_update()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("rcpt-ok");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            baseTime
        );
        var ownerId = sender.UserId!.Value;
        const long telegramMessageId = 550_100L;
        const string text = "получил 3 кг солода";
        var clock = new SteppingTimeProvider(baseTime.AddSeconds(1));

        var first = await this.ReceiveClaimBindAndReadAsync(
            botKey,
            sender.TelegramUserId,
            telegramMessageId,
            text,
            clock
        );
        var args = new InventoryReceiptArguments("Pilsner Malt", 3.000m, "kg");
        var identity = ToIdentity(botKey, sender.TelegramUserId, first);
        var fence = new TelegramReceiptPreparationFence(botKey, first.Receipt, first.Bound);

        await using var env = this.CreateJournalScope(clock);
        var store = InventoryReceiptRecoveryStore.CreateTelegramFenced(
            new TestActorContext(ownerId, canMutateDomain: true),
            env.ScopeFactory,
            clock,
            fence
        );

        var created = await store.PrepareOrGetAsync(ownerId, identity, args, "tg-rcpt-1");
        Assert.Equal(ReceiptJournalPrepareStatus.Created, created.Status);
        Assert.NotNull(created.Entry);
        Assert.Equal(first.InboxId, created.Entry!.CorrelationId);
        Assert.Equal(first.UpdateId, created.Entry.PrimaryUpdateId);
        Assert.Equal(telegramMessageId, created.Entry.TelegramMessageId);
        Assert.Null(created.Entry.TrustedRoute.ThreadKey);

        // Same update + message replay returns winner
        var sameReplay = await store.PrepareOrGetAsync(
            ownerId,
            identity,
            new InventoryReceiptArguments("Ignored", 1m, "g"),
            "tg-rcpt-ignored"
        );
        Assert.Equal(ReceiptJournalPrepareStatus.Existing, sameReplay.Status);
        Assert.Equal(created.Entry.EntryId, sameReplay.Entry!.EntryId);
        Assert.Equal(args, sameReplay.Entry.Arguments);

        // Different update for same private message binds alias and returns immutable winner
        var second = await this.ReceiveClaimBindAndReadAsync(
            botKey,
            sender.TelegramUserId,
            telegramMessageId,
            text,
            clock
        );
        var secondIdentity = ToIdentity(botKey, sender.TelegramUserId, second);
        var secondStore = InventoryReceiptRecoveryStore.CreateTelegramFenced(
            new TestActorContext(ownerId, canMutateDomain: true),
            env.ScopeFactory,
            clock,
            new TelegramReceiptPreparationFence(botKey, second.Receipt, second.Bound)
        );
        var aliasReplay = await secondStore.PrepareOrGetAsync(
            ownerId,
            secondIdentity,
            new InventoryReceiptArguments("Ignored 2", 2m, "g"),
            "tg-rcpt-ignored-2"
        );
        Assert.Equal(ReceiptJournalPrepareStatus.Existing, aliasReplay.Status);
        Assert.Equal(created.Entry.EntryId, aliasReplay.Entry!.EntryId);
        Assert.Equal(first.InboxId, aliasReplay.Entry.CorrelationId);
        Assert.Equal(first.UpdateId, aliasReplay.Entry.PrimaryUpdateId);
        Assert.Equal(2L, await this.CountAliasesForJournalAsync(created.Entry.EntryId));
    }

    [Fact]
    public async Task Fenced_prepare_rejects_expired_and_reclaimed_lease_without_journal_or_alias()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("rcpt-lease");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            baseTime
        );
        var ownerId = sender.UserId!.Value;
        const long telegramMessageId = 550_200L;
        var clock = new SteppingTimeProvider(baseTime.AddSeconds(1));

        var prepared = await this.ReceiveClaimBindAndReadAsync(
            botKey,
            sender.TelegramUserId,
            telegramMessageId,
            "купил хмель",
            clock,
            TimeSpan.FromSeconds(30)
        );
        var identity = ToIdentity(botKey, sender.TelegramUserId, prepared);
        var fence = new TelegramReceiptPreparationFence(botKey, prepared.Receipt, prepared.Bound);
        var args = new InventoryReceiptArguments("Citra", 100m, "g");

        // Advance to exact lease deadline (expired at equality)
        clock.UtcNow = prepared.Receipt.Fence.LeaseUntil;
        await using (var env = this.CreateJournalScope(clock))
        {
            var store = InventoryReceiptRecoveryStore.CreateTelegramFenced(
                new TestActorContext(ownerId, canMutateDomain: true),
                env.ScopeFactory,
                clock,
                fence
            );
            var expired = await store.PrepareOrGetAsync(ownerId, identity, args, "tg-expired");
            Assert.Equal(ReceiptJournalPrepareStatus.AccessMismatch, expired.Status);
            Assert.Null(expired.Entry);
        }

        Assert.Equal(0L, await this.CountJournalsForMessageAsync(botKey, telegramMessageId));
        Assert.Equal(0L, await this.CountAliasesForUpdateAsync(botKey, prepared.UpdateId));

        // Reclaim and rebind with a newer lease token/version; stale fence must still fail closed
        clock.UtcNow = prepared.Receipt.Fence.LeaseUntil.AddSeconds(5);
        await using (var claimEnv = this.CreateJournalScope(clock))
        await using (var scope = claimEnv.ScopeFactory.CreateAsyncScope())
        {
            var reclaimed = await scope
                .ServiceProvider.GetRequiredService<ITelegramInboxClaimRepository>()
                .TryClaimAsync(botKey, prepared.InboxId, TimeSpan.FromMinutes(2));
            Assert.NotNull(reclaimed);
            var rebound = await scope
                .ServiceProvider.GetRequiredService<ITelegramInboxBindRepository>()
                .TryBindAsync(botKey, reclaimed!);
            Assert.NotNull(rebound);
        }

        await using (var env = this.CreateJournalScope(clock))
        {
            var staleStore = InventoryReceiptRecoveryStore.CreateTelegramFenced(
                new TestActorContext(ownerId, canMutateDomain: true),
                env.ScopeFactory,
                clock,
                fence
            );
            var stale = await staleStore.PrepareOrGetAsync(ownerId, identity, args, "tg-reclaimed");
            Assert.Equal(ReceiptJournalPrepareStatus.AccessMismatch, stale.Status);
            Assert.Null(stale.Entry);
        }

        Assert.Equal(0L, await this.CountJournalsForMessageAsync(botKey, telegramMessageId));
        Assert.Equal(0L, await this.CountAliasesForUpdateAsync(botKey, prepared.UpdateId));
    }

    [Fact]
    public async Task Fenced_prepare_rejects_revoked_access_archived_identity_slash_and_foreign_actor_without_leaks()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("rcpt-acl");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            baseTime
        );
        var foreignSender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            baseTime
        );
        var ownerId = sender.UserId!.Value;
        var clock = new SteppingTimeProvider(baseTime.AddSeconds(1));
        var args = new InventoryReceiptArguments("Saaz", 50m, "g");

        var slash = await this.ReceiveClaimBindAndReadAsync(
            botKey,
            sender.TelegramUserId,
            550_301L,
            "/status",
            clock
        );
        await using (var env = this.CreateJournalScope(clock))
        {
            var slashStore = InventoryReceiptRecoveryStore.CreateTelegramFenced(
                new TestActorContext(ownerId, canMutateDomain: true),
                env.ScopeFactory,
                clock,
                new TelegramReceiptPreparationFence(botKey, slash.Receipt, slash.Bound)
            );
            var slashResult = await slashStore.PrepareOrGetAsync(
                ownerId,
                ToIdentity(botKey, sender.TelegramUserId, slash),
                args,
                "tg-slash"
            );
            Assert.Equal(ReceiptJournalPrepareStatus.AccessMismatch, slashResult.Status);
        }

        var ordinary = await this.ReceiveClaimBindAndReadAsync(
            botKey,
            sender.TelegramUserId,
            550_302L,
            "купил дрожжи",
            clock
        );
        var ordinaryIdentity = ToIdentity(botKey, sender.TelegramUserId, ordinary);
        var ordinaryFence = new TelegramReceiptPreparationFence(
            botKey,
            ordinary.Receipt,
            ordinary.Bound
        );

        // Foreign actor
        await using (var env = this.CreateJournalScope(clock))
        {
            var foreignStore = InventoryReceiptRecoveryStore.CreateTelegramFenced(
                new TestActorContext(foreignSender.UserId!.Value, canMutateDomain: true),
                env.ScopeFactory,
                clock,
                ordinaryFence
            );
            var foreignResult = await foreignStore.PrepareOrGetAsync(
                foreignSender.UserId.Value,
                ordinaryIdentity,
                args,
                "tg-foreign"
            );
            Assert.Equal(ReceiptJournalPrepareStatus.AccessMismatch, foreignResult.Status);
        }

        // Revoke Telegram access
        await using (var db = this.fixture.CreateRuntimeContext())
        {
            var access = await db.Set<TelegramAccessRow>()
                .SingleAsync(a => a.Id == sender.AccessId!.Value);
            access.Allowed = false;
            access.ConcurrencyVersion++;
            await db.SaveChangesAsync();
        }

        await using (var env = this.CreateJournalScope(clock))
        {
            var revokedStore = InventoryReceiptRecoveryStore.CreateTelegramFenced(
                new TestActorContext(ownerId, canMutateDomain: true),
                env.ScopeFactory,
                clock,
                ordinaryFence
            );
            var revokedResult = await revokedStore.PrepareOrGetAsync(
                ownerId,
                ordinaryIdentity,
                args,
                "tg-revoked"
            );
            Assert.Equal(ReceiptJournalPrepareStatus.AccessMismatch, revokedResult.Status);
        }

        // Restore access and archive identity link
        await using (var db = this.fixture.CreateRuntimeContext())
        {
            var access = await db.Set<TelegramAccessRow>()
                .SingleAsync(a => a.Id == sender.AccessId!.Value);
            access.Allowed = true;
            access.ConcurrencyVersion++;

            var identityRow = await db.Set<UserIdentityRow>()
                .SingleAsync(i => i.Id == sender.IdentityId!.Value);
            identityRow.ArchivedAt = clock.UtcNow;
            identityRow.ConcurrencyVersion++;
            await db.SaveChangesAsync();
        }

        await using (var env = this.CreateJournalScope(clock))
        {
            var archivedStore = InventoryReceiptRecoveryStore.CreateTelegramFenced(
                new TestActorContext(ownerId, canMutateDomain: true),
                env.ScopeFactory,
                clock,
                ordinaryFence
            );
            var archivedResult = await archivedStore.PrepareOrGetAsync(
                ownerId,
                ordinaryIdentity,
                args,
                "tg-archived-identity"
            );
            Assert.Equal(ReceiptJournalPrepareStatus.AccessMismatch, archivedResult.Status);
        }

        Assert.Equal(0L, await this.CountJournalsForMessageAsync(botKey, 550_301L));
        Assert.Equal(0L, await this.CountJournalsForMessageAsync(botKey, 550_302L));
        Assert.Equal(0L, await this.CountAliasesForUpdateAsync(botKey, slash.UpdateId));
        Assert.Equal(0L, await this.CountAliasesForUpdateAsync(botKey, ordinary.UpdateId));
    }

    [Fact]
    public async Task Fenced_prepare_rolls_back_fresh_insert_and_alias_on_late_expiry_before_commit()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("rcpt-late-exp");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            baseTime
        );
        var ownerId = sender.UserId!.Value;
        const long freshMessageId = 550_401L;
        var freshClock = new SteppingTimeProvider(baseTime.AddSeconds(1));
        var fresh = await this.ReceiveClaimBindAndReadAsync(
            botKey,
            sender.TelegramUserId,
            freshMessageId,
            "пришло 5 кг солода",
            freshClock,
            TimeSpan.FromSeconds(30)
        );
        var expireOnSecondResolve = new ResolveCountingExpiryDecorator(
            this.fixture,
            freshClock,
            fresh.Receipt.Fence.LeaseUntil,
            expireAtCall: 2
        );

        await using (var env = this.CreateJournalScope(freshClock, expireOnSecondResolve))
        {
            var store = InventoryReceiptRecoveryStore.CreateTelegramFenced(
                new TestActorContext(ownerId, canMutateDomain: true),
                env.ScopeFactory,
                freshClock,
                new TelegramReceiptPreparationFence(botKey, fresh.Receipt, fresh.Bound)
            );
            var result = await store.PrepareOrGetAsync(
                ownerId,
                ToIdentity(botKey, sender.TelegramUserId, fresh),
                new InventoryReceiptArguments("Munich", 5m, "kg"),
                "tg-late-fresh"
            );
            Assert.Equal(ReceiptJournalPrepareStatus.AccessMismatch, result.Status);
            Assert.Null(result.Entry);
        }

        Assert.Equal(0L, await this.CountJournalsForMessageAsync(botKey, freshMessageId));
        Assert.Equal(0L, await this.CountAliasesForUpdateAsync(botKey, fresh.UpdateId));

        // Alias late expiry: create winner first, then expire during recheck of second update
        const long sharedMessageId = 550_402L;
        var okClock = new SteppingTimeProvider(baseTime.AddSeconds(1));
        var winner = await this.ReceiveClaimBindAndReadAsync(
            botKey,
            sender.TelegramUserId,
            sharedMessageId,
            "пришло 1 кг хмеля",
            okClock
        );
        await using (var env = this.CreateJournalScope(okClock))
        {
            var store = InventoryReceiptRecoveryStore.CreateTelegramFenced(
                new TestActorContext(ownerId, canMutateDomain: true),
                env.ScopeFactory,
                okClock,
                new TelegramReceiptPreparationFence(botKey, winner.Receipt, winner.Bound)
            );
            var created = await store.PrepareOrGetAsync(
                ownerId,
                ToIdentity(botKey, sender.TelegramUserId, winner),
                new InventoryReceiptArguments("Cascade", 1m, "kg"),
                "tg-late-winner"
            );
            Assert.Equal(ReceiptJournalPrepareStatus.Created, created.Status);
        }

        var aliasClock = new SteppingTimeProvider(baseTime.AddSeconds(20));
        var aliasUpdate = await this.ReceiveClaimBindAndReadAsync(
            botKey,
            sender.TelegramUserId,
            sharedMessageId,
            "пришло 1 кг хмеля",
            aliasClock,
            TimeSpan.FromSeconds(30)
        );
        var expireAlias = new ResolveCountingExpiryDecorator(
            this.fixture,
            aliasClock,
            aliasUpdate.Receipt.Fence.LeaseUntil,
            expireAtCall: 2
        );
        await using (var env = this.CreateJournalScope(aliasClock, expireAlias))
        {
            var aliasStore = InventoryReceiptRecoveryStore.CreateTelegramFenced(
                new TestActorContext(ownerId, canMutateDomain: true),
                env.ScopeFactory,
                aliasClock,
                new TelegramReceiptPreparationFence(botKey, aliasUpdate.Receipt, aliasUpdate.Bound)
            );
            var aliasResult = await aliasStore.PrepareOrGetAsync(
                ownerId,
                ToIdentity(botKey, sender.TelegramUserId, aliasUpdate),
                new InventoryReceiptArguments("Cascade", 1m, "kg"),
                "tg-late-alias"
            );
            Assert.Equal(ReceiptJournalPrepareStatus.AccessMismatch, aliasResult.Status);
            Assert.Null(aliasResult.Entry);
        }

        Assert.Equal(1L, await this.CountJournalsForMessageAsync(botKey, sharedMessageId));
        Assert.Equal(1L, await this.CountAliasesForUpdateAsync(botKey, winner.UpdateId));
        Assert.Equal(0L, await this.CountAliasesForUpdateAsync(botKey, aliasUpdate.UpdateId));
    }

    private static InventoryReceiptIdentity ToIdentity(
        string botKey,
        long chatId,
        PreparedTelegramInbox prepared
    ) =>
        new(
            new InventoryReceiptRoute(botKey, chatId.ToString(CultureInfo.InvariantCulture)),
            prepared.UpdateId,
            prepared.Bound.TelegramMessageId,
            prepared.InboxId
        );

    private async Task<PreparedTelegramInbox> ReceiveClaimBindAndReadAsync(
        string botKey,
        long telegramUserId,
        long telegramMessageId,
        string text,
        SteppingTimeProvider clock,
        TimeSpan? leaseDuration = null
    )
    {
        var updateId = TelegramInboxTestHarness.NextUpdateId();
        await using var env = this.CreateJournalScope(clock);
        await using var scope = env.ScopeFactory.CreateAsyncScope();
        var receiver = scope.ServiceProvider.GetRequiredService<ITelegramInboxReceiver>();
        var received = await receiver.ReceiveAsync(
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

        clock.UtcNow = clock.UtcNow.AddSeconds(1);
        var claim = await scope
            .ServiceProvider.GetRequiredService<ITelegramInboxClaimRepository>()
            .TryClaimAsync(botKey, received.InboxId, leaseDuration ?? TimeSpan.FromMinutes(2));
        Assert.NotNull(claim);

        clock.UtcNow = clock.UtcNow.AddSeconds(1);
        var receipt = await scope
            .ServiceProvider.GetRequiredService<ITelegramInboxBindRepository>()
            .TryBindAsync(botKey, claim!);
        Assert.NotNull(receipt);

        clock.UtcNow = clock.UtcNow.AddSeconds(1);
        var bound = await scope
            .ServiceProvider.GetRequiredService<ITelegramInboxBoundReader>()
            .TryReadAsync(botKey, receipt!);
        Assert.NotNull(bound);
        Assert.Equal(updateId, bound!.UpdateId);

        return new PreparedTelegramInbox(received.InboxId, updateId, receipt!, bound);
    }

    private JournalScope CreateJournalScope(
        TimeProvider clock,
        ITelegramIdentityResolver? resolverOverride = null
    )
    {
        var services = new ServiceCollection();
        services.AddSingleton(clock);
        services.AddDbContext<BrewBotDbContext>(options =>
            options.UseNpgsql(this.fixture.Lease.RuntimeDataSource)
        );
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
        return new JournalScope(provider);
    }

    private async Task<long> CountJournalsForMessageAsync(string botKey, long telegramMessageId)
    {
        await using var conn = await this.fixture.Lease.RuntimeDataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT count(*)
            FROM brew.inventory_receipt_journal
            WHERE bot_key = @botKey AND telegram_message_id = @msgId
            """,
            conn
        );
        cmd.Parameters.AddWithValue("botKey", botKey);
        cmd.Parameters.AddWithValue("msgId", telegramMessageId);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<long> CountAliasesForUpdateAsync(string botKey, long updateId)
    {
        await using var conn = await this.fixture.Lease.RuntimeDataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT count(*)
            FROM brew.inventory_receipt_journal_update
            WHERE bot_key = @botKey AND update_id = @updateId
            """,
            conn
        );
        cmd.Parameters.AddWithValue("botKey", botKey);
        cmd.Parameters.AddWithValue("updateId", updateId);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<long> CountAliasesForJournalAsync(Guid journalId)
    {
        await using var conn = await this.fixture.Lease.RuntimeDataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT count(*)
            FROM brew.inventory_receipt_journal_update
            WHERE journal_id = @journalId
            """,
            conn
        );
        cmd.Parameters.AddWithValue("journalId", journalId);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private sealed record PreparedTelegramInbox(
        Guid InboxId,
        long UpdateId,
        TelegramInboxBindReceipt Receipt,
        TelegramInboxBoundMessage Bound
    );

    private sealed class JournalScope(ServiceProvider provider) : IAsyncDisposable
    {
        public IServiceScopeFactory ScopeFactory =>
            provider.GetRequiredService<IServiceScopeFactory>();

        public ValueTask DisposeAsync() => provider.DisposeAsync();
    }

    private sealed class TestActorContext(Guid userId, bool canMutateDomain)
        : IApplicationActorContext
    {
        public Guid UserId => userId;
        public bool CanMutateDomain => canMutateDomain;
    }

    private sealed class SteppingTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = initialUtc;

        public override DateTimeOffset GetUtcNow() => this.UtcNow;
    }

    private sealed class ResolveCountingExpiryDecorator(
        OwnedPersistenceFixture fixture,
        SteppingTimeProvider clock,
        DateTimeOffset expireAtUtc,
        int expireAtCall
    ) : ITelegramIdentityResolver
    {
        private int calls;

        public async Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        )
        {
            await using var scope = TelegramInboxTestHarness.CreateIdentityResolverScope(
                fixture,
                clock
            );
            var link = await scope.Resolver.ResolveAsync(telegramUserId, cancellationToken);
            if (Interlocked.Increment(ref this.calls) == expireAtCall)
            {
                clock.UtcNow = expireAtUtc;
            }

            return link;
        }
    }
}
