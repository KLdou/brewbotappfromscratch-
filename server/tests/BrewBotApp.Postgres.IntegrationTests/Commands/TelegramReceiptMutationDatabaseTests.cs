using System.Data.Common;
using System.Globalization;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Communication.Recovery;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Receipts;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class TelegramReceiptMutationDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private static readonly DateTimeOffset baseTime = new(2026, 12, 31, 11, 0, 0, TimeSpan.Zero);

    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Fenced_command_commits_atomically_and_replays_after_later_catalog_changes()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("mut-ok");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            baseTime
        );
        var ownerId = sender.UserId!.Value;
        var canonicalId = Guid.NewGuid();
        await this.SeedCanonicalAsync(canonicalId, $"pils.{canonicalId:N}", "Pilsner", "Malt");

        var clock = new SteppingTimeProvider(baseTime.AddSeconds(1));
        var prepared = await this.ReceiveClaimBindAndReadAsync(
            botKey,
            sender.TelegramUserId,
            700_101L,
            "получил 1 кг Pilsner",
            clock
        );
        var key = TelegramReceiptMutationPolicy.FormatIdempotencyKey(prepared.InboxId);
        var fence = new TelegramReceiptPreparationFence(botKey, prepared.Receipt, prepared.Bound);
        var command = new RecordInventoryReceiptCommand(
            key,
            "pilsner",
            1m,
            "kg",
            canonicalId,
            null,
            new DateOnly(2026, 12, 31)
        );

        Guid operationId;
        await using (var env = this.CreateFencedScope(clock))
        await using (var scope = env.ScopeFactory.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
            var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var resolver = scope.ServiceProvider.GetRequiredService<ITelegramIdentityResolver>();
            var repo = InventoryReceiptRepository.CreateTelegramFenced(
                uow,
                db,
                clock,
                fence,
                resolver
            );
            var commands = new InventoryReceiptCommands(
                repo,
                new CommandAccessService(new TestActorContext(ownerId, canMutateDomain: true))
            );

            var result = await commands.RecordReceiptAsync(command);
            Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
            Assert.False(result.Value!.WasReplayed);
            Assert.Equal(1000m, result.Value.ReceivedAmount);
            Assert.Equal("g", result.Value.Unit);
            Assert.Null(db.Database.CurrentTransaction);
            Assert.Empty(db.ChangeTracker.Entries());
            operationId = result.Value.OperationId;
        }

        // Mutate catalog after commit: rename, change kind, deactivate.
        await using (var db = this.fixture.CreateRuntimeContext())
        {
            var canonical = await db.CanonicalIngredients.SingleAsync(c => c.Id == canonicalId);
            canonical.Name = "Renamed Hop";
            canonical.Kind = "Hop";
            canonical.IsActive = false;
            canonical.ConcurrencyVersion++;
            await db.SaveChangesAsync();
        }

        // Replay must still succeed without re-resolving catalog.
        var catalogSpy = new CanonicalReadObserverInterceptor();
        await using (var env = this.CreateFencedScope(clock, interceptors: [catalogSpy]))
        await using (var scope = env.ScopeFactory.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
            var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var resolver = scope.ServiceProvider.GetRequiredService<ITelegramIdentityResolver>();
            var repo = InventoryReceiptRepository.CreateTelegramFenced(
                uow,
                db,
                clock,
                fence,
                resolver
            );
            var commands = new InventoryReceiptCommands(
                repo,
                new CommandAccessService(new TestActorContext(ownerId, canMutateDomain: true))
            );

            var replay = await commands.RecordReceiptAsync(command);
            Assert.True(replay.IsSuccess, $"Unexpected replay error: {replay.Error}");
            Assert.True(replay.Value!.WasReplayed);
            Assert.Equal(operationId, replay.Value.OperationId);
            Assert.Equal(0, catalogSpy.CanonicalQueries);
            Assert.Null(db.Database.CurrentTransaction);
            Assert.Empty(db.ChangeTracker.Entries());
        }

        Assert.Equal(1L, await this.CountOperationsAsync(ownerId, key));
    }

    [Fact]
    public async Task Fenced_command_rejects_wrong_owner_key_and_tampered_text_without_writes()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("mut-bad");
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
        var canonicalId = Guid.NewGuid();
        await this.SeedCanonicalAsync(canonicalId, $"saaz.{canonicalId:N}", "Saaz", "Hop");

        var clock = new SteppingTimeProvider(baseTime.AddSeconds(1));
        var prepared = await this.ReceiveClaimBindAndReadAsync(
            botKey,
            sender.TelegramUserId,
            700_201L,
            "купил 50 г Saaz",
            clock
        );
        var key = TelegramReceiptMutationPolicy.FormatIdempotencyKey(prepared.InboxId);
        var fence = new TelegramReceiptPreparationFence(botKey, prepared.Receipt, prepared.Bound);

        await using (var env = this.CreateFencedScope(clock))
        await using (var scope = env.ScopeFactory.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
            var repo = InventoryReceiptRepository.CreateTelegramFenced(
                scope.ServiceProvider.GetRequiredService<IUnitOfWork>(),
                db,
                clock,
                fence,
                scope.ServiceProvider.GetRequiredService<ITelegramIdentityResolver>()
            );

            // Wrong owner
            var foreignCommands = new InventoryReceiptCommands(
                repo,
                new CommandAccessService(
                    new TestActorContext(foreignSender.UserId!.Value, canMutateDomain: true)
                )
            );
            await Assert.ThrowsAsync<TelegramReceiptMutationAuthorityException>(() =>
                foreignCommands.RecordReceiptAsync(
                    new RecordInventoryReceiptCommand(
                        key,
                        "Saaz",
                        50m,
                        "g",
                        canonicalId,
                        "Hop",
                        null
                    )
                )
            );

            // Wrong key
            var ownerCommands = new InventoryReceiptCommands(
                repo,
                new CommandAccessService(new TestActorContext(ownerId, canMutateDomain: true))
            );
            await Assert.ThrowsAsync<TelegramReceiptMutationAuthorityException>(() =>
                ownerCommands.RecordReceiptAsync(
                    new RecordInventoryReceiptCommand(
                        "custom-key",
                        "Saaz",
                        50m,
                        "g",
                        canonicalId,
                        "Hop",
                        null
                    )
                )
            );
            Assert.Null(db.Database.CurrentTransaction);
            Assert.Empty(db.ChangeTracker.Entries());
        }

        // Tamper text in inbox raw_update
        await using (var conn = await this.fixture.Lease.RuntimeDataSource.OpenConnectionAsync())
        await using (
            var cmd = new NpgsqlCommand(
                """
                UPDATE brew.telegram_inbox
                SET raw_update = jsonb_set(raw_update, '{message,text}', '"другой текст"'::jsonb)
                WHERE id = @id
                """,
                conn
            )
        )
        {
            cmd.Parameters.AddWithValue("id", prepared.InboxId);
            await cmd.ExecuteNonQueryAsync();
        }

        await using (var env = this.CreateFencedScope(clock))
        await using (var scope = env.ScopeFactory.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
            var repo = InventoryReceiptRepository.CreateTelegramFenced(
                scope.ServiceProvider.GetRequiredService<IUnitOfWork>(),
                db,
                clock,
                fence,
                scope.ServiceProvider.GetRequiredService<ITelegramIdentityResolver>()
            );
            var ownerCommands = new InventoryReceiptCommands(
                repo,
                new CommandAccessService(new TestActorContext(ownerId, canMutateDomain: true))
            );
            await Assert.ThrowsAsync<TelegramReceiptMutationAuthorityException>(() =>
                ownerCommands.RecordReceiptAsync(
                    new RecordInventoryReceiptCommand(
                        key,
                        "Saaz",
                        50m,
                        "g",
                        canonicalId,
                        "Hop",
                        null
                    )
                )
            );
            Assert.Null(db.Database.CurrentTransaction);
            Assert.Empty(db.ChangeTracker.Entries());
        }

        Assert.Equal(0L, await this.CountOperationsAsync(ownerId, key));
    }

    [Fact]
    public async Task Fenced_command_rolls_back_and_throws_on_post_wait_revocation_and_late_deadline()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("mut-exp");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            baseTime
        );
        var ownerId = sender.UserId!.Value;
        var canonicalId = Guid.NewGuid();
        await this.SeedCanonicalAsync(canonicalId, $"citra.{canonicalId:N}", "Citra", "Hop");

        // 1. Post-wait revocation
        var revokeClock = new SteppingTimeProvider(baseTime.AddSeconds(1));
        var first = await this.ReceiveClaimBindAndReadAsync(
            botKey,
            sender.TelegramUserId,
            700_301L,
            "купил 100 г Citra",
            revokeClock,
            TimeSpan.FromSeconds(30)
        );
        var firstKey = TelegramReceiptMutationPolicy.FormatIdempotencyKey(first.InboxId);
        var revokeOnSecondResolve = new ResolveMutatingDecorator(
            this.fixture,
            revokeClock,
            triggerAtCall: 2,
            onTrigger: () =>
            {
                revokeClock.UtcNow = first.Receipt.Fence.LeaseUntil;
                return Task.CompletedTask;
            }
        );

        await using (var env = this.CreateFencedScope(revokeClock, revokeOnSecondResolve))
        await using (var scope = env.ScopeFactory.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
            var repo = InventoryReceiptRepository.CreateTelegramFenced(
                scope.ServiceProvider.GetRequiredService<IUnitOfWork>(),
                db,
                revokeClock,
                new TelegramReceiptPreparationFence(botKey, first.Receipt, first.Bound),
                scope.ServiceProvider.GetRequiredService<ITelegramIdentityResolver>()
            );
            var commands = new InventoryReceiptCommands(
                repo,
                new CommandAccessService(new TestActorContext(ownerId, canMutateDomain: true))
            );
            await Assert.ThrowsAsync<TelegramReceiptMutationAuthorityException>(() =>
                commands.RecordReceiptAsync(
                    new RecordInventoryReceiptCommand(
                        firstKey,
                        "Citra",
                        100m,
                        "g",
                        canonicalId,
                        "Hop",
                        null
                    )
                )
            );
            Assert.Null(db.Database.CurrentTransaction);
            Assert.Empty(db.ChangeTracker.Entries());
        }

        Assert.Equal(0L, await this.CountOperationsAsync(ownerId, firstKey));

        // 2. Late deadline right before TryCommitBeforeAsync dispatches commit
        var lateClock = new SteppingTimeProvider(baseTime.AddSeconds(10));
        var second = await this.ReceiveClaimBindAndReadAsync(
            botKey,
            sender.TelegramUserId,
            700_302L,
            "купил 200 г Citra",
            lateClock,
            TimeSpan.FromSeconds(30)
        );
        var secondKey = TelegramReceiptMutationPolicy.FormatIdempotencyKey(second.InboxId);
        var expireOnSave = new ExpireOnInsertInterceptor(
            lateClock,
            second.Receipt.Fence.LeaseUntil
        );

        await using (var env = this.CreateFencedScope(lateClock, interceptors: [expireOnSave]))
        await using (var scope = env.ScopeFactory.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
            var repo = InventoryReceiptRepository.CreateTelegramFenced(
                scope.ServiceProvider.GetRequiredService<IUnitOfWork>(),
                db,
                lateClock,
                new TelegramReceiptPreparationFence(botKey, second.Receipt, second.Bound),
                scope.ServiceProvider.GetRequiredService<ITelegramIdentityResolver>()
            );
            var commands = new InventoryReceiptCommands(
                repo,
                new CommandAccessService(new TestActorContext(ownerId, canMutateDomain: true))
            );
            await Assert.ThrowsAsync<TelegramReceiptMutationAuthorityException>(() =>
                commands.RecordReceiptAsync(
                    new RecordInventoryReceiptCommand(
                        secondKey,
                        "Citra",
                        200m,
                        "g",
                        canonicalId,
                        "Hop",
                        null
                    )
                )
            );
            Assert.Null(db.Database.CurrentTransaction);
            Assert.Empty(db.ChangeTracker.Entries());
        }

        Assert.Equal(0L, await this.CountOperationsAsync(ownerId, secondKey));
    }

    [Fact]
    public async Task Fenced_command_rejects_missing_or_mismatched_catalog_on_new_write()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("mut-cat");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            baseTime
        );
        var ownerId = sender.UserId!.Value;
        var canonicalId = Guid.NewGuid();
        await this.SeedCanonicalAsync(canonicalId, $"munich.{canonicalId:N}", "Munich", "Malt");

        var clock = new SteppingTimeProvider(baseTime.AddSeconds(1));
        var prepared = await this.ReceiveClaimBindAndReadAsync(
            botKey,
            sender.TelegramUserId,
            700_401L,
            "купил 2 кг Munich",
            clock
        );
        var key = TelegramReceiptMutationPolicy.FormatIdempotencyKey(prepared.InboxId);
        var fence = new TelegramReceiptPreparationFence(botKey, prepared.Receipt, prepared.Bound);

        await using var env = this.CreateFencedScope(clock);
        await using var scope = env.ScopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
        var repo = InventoryReceiptRepository.CreateTelegramFenced(
            scope.ServiceProvider.GetRequiredService<IUnitOfWork>(),
            db,
            clock,
            fence,
            scope.ServiceProvider.GetRequiredService<ITelegramIdentityResolver>()
        );
        var commands = new InventoryReceiptCommands(
            repo,
            new CommandAccessService(new TestActorContext(ownerId, canMutateDomain: true))
        );

        var missingCanonical = await commands.RecordReceiptAsync(
            new RecordInventoryReceiptCommand(key, "Munich", 2m, "kg", null, "Malt", null)
        );
        Assert.False(missingCanonical.IsSuccess);
        Assert.Equal(CommandFailureKind.NotFound, missingCanonical.Error!.Kind);

        var wrongKind = await commands.RecordReceiptAsync(
            new RecordInventoryReceiptCommand(key, "Munich", 2m, "kg", canonicalId, "Hop", null)
        );
        Assert.False(wrongKind.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, wrongKind.Error!.Kind);

        var wrongName = await commands.RecordReceiptAsync(
            new RecordInventoryReceiptCommand(key, "Pilsner", 2m, "kg", canonicalId, "Malt", null)
        );
        Assert.False(wrongName.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, wrongName.Error!.Kind);

        Assert.Null(db.Database.CurrentTransaction);
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.Equal(0L, await this.CountOperationsAsync(ownerId, key));
    }

    [Fact]
    public async Task Primary_fenced_recovery_store_preserves_primary_replay_and_blocks_alias_and_collisions()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("mut-rec");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            baseTime
        );
        var ownerId = sender.UserId!.Value;
        const long messageId = 700_501L;
        var clock = new SteppingTimeProvider(baseTime.AddSeconds(1));

        var primary = await this.ReceiveClaimBindAndReadAsync(
            botKey,
            sender.TelegramUserId,
            messageId,
            "пришло 3 кг Munich",
            clock
        );
        var primaryIdentity = ToIdentity(botKey, sender.TelegramUserId, primary);
        var primaryLookup = new InventoryReceiptRecoveryLookup(
            primaryIdentity.Route,
            primaryIdentity.UpdateId,
            primaryIdentity.TelegramMessageId
        );
        var primaryFence = new TelegramReceiptPreparationFence(
            botKey,
            primary.Receipt,
            primary.Bound
        );
        var args = new InventoryReceiptArguments("Munich", 3m, "kg");
        var key = TelegramReceiptMutationPolicy.FormatIdempotencyKey(primary.InboxId);

        await using var env = this.CreateFencedScope(clock);
        var primaryStore = InventoryReceiptRecoveryStore.CreateTelegramPrimaryFenced(
            new TestActorContext(ownerId, canMutateDomain: true),
            env.ScopeFactory,
            clock,
            primaryFence
        );

        var created = await primaryStore.PrepareOrGetAsync(ownerId, primaryIdentity, args, key);
        Assert.Equal(ReceiptJournalPrepareStatus.Created, created.Status);

        var replayed = await primaryStore.PrepareOrGetAsync(ownerId, primaryIdentity, args, key);
        Assert.Equal(ReceiptJournalPrepareStatus.Existing, replayed.Status);
        Assert.Equal(created.Entry!.EntryId, replayed.Entry!.EntryId);

        var found = await primaryStore.TryGetByIdentityAsync(ownerId, primaryLookup);
        Assert.Equal(ReceiptJournalLookupStatus.Found, found.Status);
        Assert.Equal(created.Entry.EntryId, found.Entry!.EntryId);

        // Second update for the same message must fail closed without attaching an alias.
        var alias = await this.ReceiveClaimBindAndReadAsync(
            botKey,
            sender.TelegramUserId,
            messageId,
            "пришло 3 кг Munich",
            clock
        );
        var aliasIdentity = ToIdentity(botKey, sender.TelegramUserId, alias);
        var aliasLookup = new InventoryReceiptRecoveryLookup(
            aliasIdentity.Route,
            aliasIdentity.UpdateId,
            aliasIdentity.TelegramMessageId
        );
        var aliasStore = InventoryReceiptRecoveryStore.CreateTelegramPrimaryFenced(
            new TestActorContext(ownerId, canMutateDomain: true),
            env.ScopeFactory,
            clock,
            new TelegramReceiptPreparationFence(botKey, alias.Receipt, alias.Bound)
        );

        var aliasLookupResult = await aliasStore.TryGetByIdentityAsync(ownerId, aliasLookup);
        Assert.Equal(ReceiptJournalLookupStatus.Conflict, aliasLookupResult.Status);

        var aliasPrepareResult = await aliasStore.PrepareOrGetAsync(
            ownerId,
            aliasIdentity,
            args,
            TelegramReceiptMutationPolicy.FormatIdempotencyKey(alias.InboxId)
        );
        Assert.Equal(ReceiptJournalPrepareStatus.Conflict, aliasPrepareResult.Status);
        Assert.Equal(1L, await this.CountAliasesForJournalAsync(created.Entry.EntryId));

        // Deterministic key collision with a different message/update must never return NotFound.
        var collider = await this.ReceiveClaimBindAndReadAsync(
            botKey,
            sender.TelegramUserId,
            700_599L,
            "пришло 1 кг Citra",
            clock
        );
        var colliderKey = TelegramReceiptMutationPolicy.FormatIdempotencyKey(collider.InboxId);
        await using (var conn = await this.fixture.Lease.RuntimeDataSource.OpenConnectionAsync())
        await using (
            var cmd = new NpgsqlCommand(
                """
                UPDATE brew.inventory_receipt_journal
                SET idempotency_key = @colliderKey
                WHERE id = @entryId
                """,
                conn
            )
        )
        {
            cmd.Parameters.AddWithValue("colliderKey", colliderKey);
            cmd.Parameters.AddWithValue("entryId", created.Entry.EntryId);
            await cmd.ExecuteNonQueryAsync();
        }

        var colliderStore = InventoryReceiptRecoveryStore.CreateTelegramPrimaryFenced(
            new TestActorContext(ownerId, canMutateDomain: true),
            env.ScopeFactory,
            clock,
            new TelegramReceiptPreparationFence(botKey, collider.Receipt, collider.Bound)
        );
        var colliderLookup = await colliderStore.TryGetByIdentityAsync(
            ownerId,
            new InventoryReceiptRecoveryLookup(
                new InventoryReceiptRoute(
                    botKey,
                    sender.TelegramUserId.ToString(CultureInfo.InvariantCulture)
                ),
                collider.UpdateId,
                collider.Bound.TelegramMessageId
            )
        );
        Assert.Equal(ReceiptJournalLookupStatus.Conflict, colliderLookup.Status);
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

    private async Task SeedCanonicalAsync(
        Guid canonicalId,
        string canonicalKey,
        string name,
        string kind
    )
    {
        await using var db = this.fixture.CreateRuntimeContext();
        db.CanonicalIngredients.Add(
            new CanonicalIngredientRow
            {
                Id = canonicalId,
                CanonicalKey = canonicalKey,
                Kind = kind,
                Name = name,
                Aliases = [],
                IsActive = true,
                DefaultStockMode = "Tracked",
                CreatedAt = baseTime,
                UpdatedAt = baseTime,
                ConcurrencyVersion = 1L,
            }
        );
        await db.SaveChangesAsync();
    }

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
        await using var env = this.CreateFencedScope(clock);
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

        return new PreparedTelegramInbox(received.InboxId, updateId, receipt!, bound!);
    }

    private FencedScope CreateFencedScope(
        TimeProvider clock,
        ITelegramIdentityResolver? resolverOverride = null,
        IInterceptor[]? interceptors = null
    )
    {
        var services = new ServiceCollection();
        services.AddSingleton(clock);
        services.AddDbContext<BrewBotDbContext>(options =>
        {
            options.UseNpgsql(this.fixture.Lease.RuntimeDataSource);
            if (interceptors is { Length: > 0 })
            {
                options.AddInterceptors(interceptors);
            }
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
        return new FencedScope(provider);
    }

    private async Task<long> CountOperationsAsync(Guid ownerId, string key)
    {
        await using var conn = await this.fixture.Lease.RuntimeDataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT count(*)
            FROM brew.domain_operation
            WHERE user_id = @ownerId AND idempotency_key = @key
            """,
            conn
        );
        cmd.Parameters.AddWithValue("ownerId", ownerId);
        cmd.Parameters.AddWithValue("key", key);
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

    private sealed class FencedScope(ServiceProvider provider) : IAsyncDisposable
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

    private sealed class CanonicalReadObserverInterceptor : DbCommandInterceptor
    {
        public int CanonicalQueries { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            if (
                command.CommandText.Contains(
                    "canonical_ingredient",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                this.CanonicalQueries++;
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class ExpireOnInsertInterceptor(
        SteppingTimeProvider clock,
        DateTimeOffset expireAtUtc
    ) : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            if (command.CommandText.Contains("INSERT INTO", StringComparison.OrdinalIgnoreCase))
            {
                clock.UtcNow = expireAtUtc;
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (command.CommandText.Contains("INSERT INTO", StringComparison.OrdinalIgnoreCase))
            {
                clock.UtcNow = expireAtUtc;
            }

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class ResolveMutatingDecorator(
        OwnedPersistenceFixture fixture,
        SteppingTimeProvider clock,
        int triggerAtCall,
        Func<Task> onTrigger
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
            if (Interlocked.Increment(ref this.calls) == triggerAtCall)
            {
                await onTrigger();
            }

            return link;
        }
    }
}
