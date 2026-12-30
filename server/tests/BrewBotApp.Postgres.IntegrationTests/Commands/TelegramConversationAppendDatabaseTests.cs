using System.Data.Common;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class TelegramConversationAppendDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private static readonly DateTimeOffset baseTime = new(2026, 12, 30, 17, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan syncTimeout = TimeSpan.FromSeconds(10);

    private readonly OwnedPersistenceFixture fixture = fixture;

    private AppendScope CreateAppendScope(
        TimeProvider? clock = null,
        ITelegramIdentityResolver? resolverOverride = null,
        DbCommandInterceptor? interceptor = null,
        QueryTrackingBehavior trackingBehavior = QueryTrackingBehavior.TrackAll,
        bool autoDetectChanges = true
    )
    {
        var services = new ServiceCollection();
        services.AddSingleton(
            clock ?? new FixedTimeProvider(TelegramConversationAppendDatabaseTests.baseTime)
        );
        services.AddDbContext<BrewBotDbContext>(options =>
        {
            options.UseNpgsql(this.fixture.Lease.RuntimeDataSource);
            options.UseQueryTrackingBehavior(trackingBehavior);
            if (interceptor is not null)
            {
                options.AddInterceptors(interceptor);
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
        services.AddScoped<
            ITelegramConversationAppendRepository,
            TelegramConversationAppendRepository
        >();

        var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        var scope = provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
        dbContext.ChangeTracker.AutoDetectChangesEnabled = autoDetectChanges;
        return new AppendScope(provider, scope);
    }

    private async Task<Guid> SeedConversationAsync(
        Guid userId,
        Guid identityId,
        DateTimeOffset nowUtc,
        DateTimeOffset? archivedAt = null
    )
    {
        var conversationId = Guid.NewGuid();
        await using var db = this.fixture.CreateRuntimeContext();
        db.Set<ConversationRow>()
            .Add(
                new ConversationRow
                {
                    Id = conversationId,
                    UserId = userId,
                    IdentityId = identityId,
                    Title = "Brew chat",
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc,
                    ConcurrencyVersion = 1L,
                    ArchivedAt = archivedAt,
                }
            );
        await db.SaveChangesAsync();
        return conversationId;
    }

    private async Task<Guid> SeedMessageAsync(
        Guid userId,
        Guid conversationId,
        Guid? inboxId,
        string role,
        string kind,
        string text,
        string? botKey,
        long? chatId,
        long? telegramMessageId,
        DateTimeOffset createdAt
    )
    {
        var messageId = Guid.NewGuid();
        await using var db = this.fixture.CreateRuntimeContext();
        db.Set<ConversationMessageRow>()
            .Add(
                new ConversationMessageRow
                {
                    Id = messageId,
                    UserId = userId,
                    ConversationId = conversationId,
                    InboxId = inboxId,
                    Role = role,
                    Kind = kind,
                    Text = text,
                    BotKey = botKey,
                    ChatId = chatId,
                    TelegramMessageId = telegramMessageId,
                    CreatedAt = createdAt,
                }
            );
        await db.SaveChangesAsync();
        return messageId;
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
        var receiveAt = TelegramConversationAppendDatabaseTests.baseTime.AddSeconds(1);
        var claimAt = TelegramConversationAppendDatabaseTests.baseTime.AddSeconds(5);
        var bindAt = TelegramConversationAppendDatabaseTests.baseTime.AddSeconds(10);

        TelegramInboxReceiveReceipt received;
        await using (var scope = this.CreateAppendScope(new FixedTimeProvider(receiveAt)))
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
        await using (var scope = this.CreateAppendScope(new FixedTimeProvider(claimAt)))
        {
            claimFence = await scope.ClaimRepository.TryClaimAsync(
                botKey,
                received.InboxId,
                leaseDuration ?? TimeSpan.FromMinutes(2)
            );
        }

        Assert.NotNull(claimFence);

        TelegramInboxBindReceipt? bindReceipt;
        await using (var scope = this.CreateAppendScope(new FixedTimeProvider(bindAt)))
        {
            bindReceipt = await scope.BindRepository.TryBindAsync(botKey, claimFence!);
        }

        Assert.NotNull(bindReceipt);
        return (received.InboxId, updateId, bindReceipt!, bindAt);
    }

    private async Task<List<ConversationMessageRow>> LoadMessagesByBotAsync(string botKey)
    {
        await using var db = this.fixture.CreateRuntimeContext();
        return await db.Set<ConversationMessageRow>()
            .AsNoTracking()
            .Where(row => row.BotKey == botKey)
            .OrderBy(row => row.CreatedAt)
            .ThenBy(row => row.Id)
            .ToListAsync();
    }

    private async Task<List<ConversationMessageRow>> LoadMessagesByConversationAsync(
        Guid conversationId
    )
    {
        await using var db = this.fixture.CreateRuntimeContext();
        return await db.Set<ConversationMessageRow>()
            .AsNoTracking()
            .Where(row => row.ConversationId == conversationId)
            .OrderBy(row => row.CreatedAt)
            .ThenBy(row => row.Id)
            .ToListAsync();
    }

    private async Task RevokeSenderAccessAsync(Guid accessId, DateTimeOffset nowUtc)
    {
        await using var db = this.fixture.CreateRuntimeContext();
        var access = await db.Set<TelegramAccessRow>().SingleAsync(row => row.Id == accessId);
        access.Allowed = false;
        access.UpdatedAt = nowUtc;
        access.ConcurrencyVersion += 1L;
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Append_persists_exact_user_text_message_and_replays_same_inbox_including_rotated_conversation()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("append-ok");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramConversationAppendDatabaseTests.baseTime
        );
        var conversationId = await this.SeedConversationAsync(
            sender.UserId!.Value,
            sender.IdentityId!.Value,
            TelegramConversationAppendDatabaseTests.baseTime
        );
        const long messageId = 500_001L;
        const string exactText = "  🍺 mash at 67C\nplease  ";

        var (inboxId, _, bindReceipt, bindAt) = await this.ReceiveClaimAndBindAsync(
            botKey,
            sender.TelegramUserId,
            messageId,
            exactText
        );
        var appendAt = bindAt.AddSeconds(2);

        TelegramConversationAppendReceipt? first;
        await using (
            var scope = this.CreateAppendScope(
                clock: new FixedTimeProvider(appendAt),
                trackingBehavior: QueryTrackingBehavior.NoTracking,
                autoDetectChanges: false
            )
        )
        {
            first = await scope.AppendRepository.TryAppendAsync(
                botKey,
                bindReceipt,
                conversationId
            );
            Assert.Empty(scope.DbContext.ChangeTracker.Entries());
            Assert.Null(scope.DbContext.Database.CurrentTransaction);
        }

        Assert.NotNull(first);
        Assert.Equal(TelegramConversationAppendDisposition.Inserted, first!.Disposition);
        Assert.NotEqual(Guid.Empty, first.MessageId);
        Assert.Equal(conversationId, first.ConversationId);

        var rows = await this.LoadMessagesByBotAsync(botKey);
        var stored = Assert.Single(rows);
        Assert.Equal(first.MessageId, stored.Id);
        Assert.Equal(sender.UserId.Value, stored.UserId);
        Assert.Equal(conversationId, stored.ConversationId);
        Assert.Equal(inboxId, stored.InboxId);
        Assert.Equal("User", stored.Role);
        Assert.Equal("Text", stored.Kind);
        Assert.Equal(exactText, stored.Text);
        Assert.Equal(botKey, stored.BotKey);
        Assert.Equal(sender.TelegramUserId, stored.ChatId);
        Assert.Equal(messageId, stored.TelegramMessageId);
        Assert.Equal(appendAt, stored.CreatedAt);
        Assert.Null(stored.RawTranscript);
        Assert.Null(stored.RawTranscriptExpiresAt);
        Assert.Null(stored.BrewPlanId);
        Assert.Null(stored.BrewSessionId);

        // Rotate: archive original conversation and create a new active conversation.
        await using (var db = this.fixture.CreateRuntimeContext())
        {
            var original = await db.Set<ConversationRow>()
                .SingleAsync(row => row.Id == conversationId);
            original.ArchivedAt = appendAt.AddSeconds(1);
            original.UpdatedAt = appendAt.AddSeconds(1);
            original.ConcurrencyVersion += 1L;
            await db.SaveChangesAsync();
        }

        var rotatedConversationId = await this.SeedConversationAsync(
            sender.UserId.Value,
            sender.IdentityId.Value,
            appendAt.AddSeconds(1)
        );

        // Replay against both archived original and new active conversation returns original ids.
        await using (
            var replayScope = this.CreateAppendScope(new FixedTimeProvider(appendAt.AddSeconds(2)))
        )
        {
            var sameArchived = await replayScope.AppendRepository.TryAppendAsync(
                botKey,
                bindReceipt,
                conversationId
            );
            Assert.NotNull(sameArchived);
            Assert.Equal(
                TelegramConversationAppendDisposition.SameInbox,
                sameArchived!.Disposition
            );
            Assert.Equal(first.MessageId, sameArchived.MessageId);
            Assert.Equal(conversationId, sameArchived.ConversationId);

            var sameOtherDest = await replayScope.AppendRepository.TryAppendAsync(
                botKey,
                bindReceipt,
                rotatedConversationId
            );
            Assert.NotNull(sameOtherDest);
            Assert.Equal(
                TelegramConversationAppendDisposition.SameInbox,
                sameOtherDest!.Disposition
            );
            Assert.Equal(first.MessageId, sameOtherDest.MessageId);
            Assert.Equal(conversationId, sameOtherDest.ConversationId);
            Assert.Empty(replayScope.DbContext.ChangeTracker.Entries());
        }

        Assert.Single(await this.LoadMessagesByBotAsync(botKey));
        Assert.Empty(await this.LoadMessagesByConversationAsync(rotatedConversationId));

        // New Telegram message ID with identical text is accepted into the active conversation.
        var (_, _, secondBindReceipt, secondBindAt) = await this.ReceiveClaimAndBindAsync(
            botKey,
            sender.TelegramUserId,
            messageId + 1L,
            exactText
        );
        TelegramConversationAppendReceipt? secondMessage;
        await using (
            var scope = this.CreateAppendScope(new FixedTimeProvider(secondBindAt.AddSeconds(1)))
        )
        {
            secondMessage = await scope.AppendRepository.TryAppendAsync(
                botKey,
                secondBindReceipt,
                rotatedConversationId
            );
        }

        Assert.NotNull(secondMessage);
        Assert.Equal(TelegramConversationAppendDisposition.Inserted, secondMessage!.Disposition);
        Assert.NotEqual(first.MessageId, secondMessage.MessageId);
        Assert.Equal(rotatedConversationId, secondMessage.ConversationId);
        Assert.Equal(2, (await this.LoadMessagesByBotAsync(botKey)).Count);
    }

    [Fact]
    public async Task Concurrent_append_of_two_update_ids_same_message_and_text_inserts_once_and_returns_duplicate_update()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("append-race");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramConversationAppendDatabaseTests.baseTime
        );
        var conversationId = await this.SeedConversationAsync(
            sender.UserId!.Value,
            sender.IdentityId!.Value,
            TelegramConversationAppendDatabaseTests.baseTime
        );
        const long messageId = 600_001L;
        const string exactText = "same concurrent text";

        var (_, _, receiptA, bindAtA) = await this.ReceiveClaimAndBindAsync(
            botKey,
            sender.TelegramUserId,
            messageId,
            exactText
        );
        var (_, _, receiptB, bindAtB) = await this.ReceiveClaimAndBindAsync(
            botKey,
            sender.TelegramUserId,
            messageId,
            exactText
        );
        var raceTime = bindAtA > bindAtB ? bindAtA.AddSeconds(2) : bindAtB.AddSeconds(2);
        var expectedLink = new TelegramIdentityLink(sender.UserId.Value, sender.IdentityId.Value);

        using var barrier = new Barrier(2);
        var resolverA = new BarrierOnceIdentityResolver(expectedLink, barrier);
        var resolverB = new BarrierOnceIdentityResolver(expectedLink, barrier);

        async Task<TelegramConversationAppendReceipt?> RunWorkerAsync(
            TelegramInboxBindReceipt receipt,
            ITelegramIdentityResolver resolver
        )
        {
            await using var scope = this.CreateAppendScope(
                new FixedTimeProvider(raceTime),
                resolver
            );
            return await scope.AppendRepository.TryAppendAsync(botKey, receipt, conversationId);
        }

        var results = await Task.WhenAll(
            RunWorkerAsync(receiptA, resolverA),
            RunWorkerAsync(receiptB, resolverB)
        );

        Assert.All(results, Assert.NotNull);
        var inserted = Assert.Single(
            results,
            r => r!.Disposition == TelegramConversationAppendDisposition.Inserted
        );
        var duplicate = Assert.Single(
            results,
            r => r!.Disposition == TelegramConversationAppendDisposition.DuplicateUpdate
        );
        Assert.Equal(inserted!.MessageId, duplicate!.MessageId);
        Assert.Equal(conversationId, inserted.ConversationId);
        Assert.Equal(conversationId, duplicate.ConversationId);

        var persisted = Assert.Single(await this.LoadMessagesByBotAsync(botKey));
        Assert.Equal(inserted.MessageId, persisted.Id);
        Assert.Equal(conversationId, persisted.ConversationId);
        Assert.Equal(exactText, persisted.Text);
        Assert.True(
            persisted.InboxId == receiptA.Fence.InboxId
                || persisted.InboxId == receiptB.Fence.InboxId
        );
        // Both workers re-verified identity after initial barrier (initial + post-insert/wait).
        Assert.True(resolverA.ResolveCalls >= 2);
        Assert.True(resolverB.ResolveCalls >= 2);
    }

    [Fact]
    public async Task Append_returns_null_for_changed_text_role_or_kind_collision_and_split_collision_without_retrying_insert()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("append-conflict");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramConversationAppendDatabaseTests.baseTime
        );
        var conversationId = await this.SeedConversationAsync(
            sender.UserId!.Value,
            sender.IdentityId!.Value,
            TelegramConversationAppendDatabaseTests.baseTime
        );

        // 1. Changed text conflict with same (botKey, chatId, telegramMessageId).
        const long changedTextMsgId = 700_001L;
        var (_, _, originalReceipt, _) = await this.ReceiveClaimAndBindAsync(
            botKey,
            sender.TelegramUserId,
            changedTextMsgId,
            "original text"
        );
        await using (
            var scope = this.CreateAppendScope(
                new FixedTimeProvider(
                    TelegramConversationAppendDatabaseTests.baseTime.AddSeconds(12)
                )
            )
        )
        {
            var inserted = await scope.AppendRepository.TryAppendAsync(
                botKey,
                originalReceipt,
                conversationId
            );
            Assert.NotNull(inserted);
            Assert.Equal(TelegramConversationAppendDisposition.Inserted, inserted!.Disposition);
        }

        var (_, _, changedTextReceipt, changedBindAt) = await this.ReceiveClaimAndBindAsync(
            botKey,
            sender.TelegramUserId,
            changedTextMsgId,
            "tampered text"
        );
        var changedCounter = new InsertCountInterceptor();
        await using (
            var scope = this.CreateAppendScope(
                new FixedTimeProvider(changedBindAt.AddSeconds(1)),
                interceptor: changedCounter
            )
        )
        {
            Assert.Null(
                await scope.AppendRepository.TryAppendAsync(
                    botKey,
                    changedTextReceipt,
                    conversationId
                )
            );
            Assert.Equal(1, changedCounter.InsertCount);
        }

        // 2. Existing Assistant row holding inbox_id -> Conflict -> null.
        var (assistantInboxId, _, assistantReceipt, assistantBindAt) =
            await this.ReceiveClaimAndBindAsync(
                botKey,
                sender.TelegramUserId,
                700_002L,
                "user text"
            );
        await this.SeedMessageAsync(
            sender.UserId.Value,
            conversationId,
            assistantInboxId,
            "Assistant",
            "Text",
            "user text",
            null,
            null,
            null,
            assistantBindAt
        );
        await using (
            var scope = this.CreateAppendScope(new FixedTimeProvider(assistantBindAt.AddSeconds(1)))
        )
        {
            Assert.Null(
                await scope.AppendRepository.TryAppendAsync(
                    botKey,
                    assistantReceipt,
                    conversationId
                )
            );
        }

        // 3. Existing User/VoiceTranscript holding (botKey, chatId, telegramMessageId) -> Conflict.
        const long voiceMsgId = 700_003L;
        var (_, _, voiceReceipt, voiceBindAt) = await this.ReceiveClaimAndBindAsync(
            botKey,
            sender.TelegramUserId,
            voiceMsgId,
            "hello voice"
        );
        await this.SeedMessageAsync(
            sender.UserId.Value,
            conversationId,
            null,
            "User",
            "VoiceTranscript",
            "hello voice",
            botKey,
            sender.TelegramUserId,
            voiceMsgId,
            voiceBindAt
        );
        await using (
            var scope = this.CreateAppendScope(new FixedTimeProvider(voiceBindAt.AddSeconds(1)))
        )
        {
            Assert.Null(
                await scope.AppendRepository.TryAppendAsync(botKey, voiceReceipt, conversationId)
            );
        }

        // 4. Split collision: row 1 holds inbox_id, row 2 holds (botKey, chatId, telegramMessageId).
        const long splitMsgId = 700_004L;
        var (splitInboxId, _, splitReceipt, splitBindAt) = await this.ReceiveClaimAndBindAsync(
            botKey,
            sender.TelegramUserId,
            splitMsgId,
            "split text"
        );
        await this.SeedMessageAsync(
            sender.UserId.Value,
            conversationId,
            splitInboxId,
            "User",
            "Text",
            "split text",
            botKey,
            sender.TelegramUserId,
            700_999L,
            splitBindAt
        );
        await this.SeedMessageAsync(
            sender.UserId.Value,
            conversationId,
            null,
            "User",
            "Text",
            "split text",
            botKey,
            sender.TelegramUserId,
            splitMsgId,
            splitBindAt
        );
        var splitCounter = new InsertCountInterceptor();
        await using (
            var scope = this.CreateAppendScope(
                new FixedTimeProvider(splitBindAt.AddSeconds(1)),
                interceptor: splitCounter
            )
        )
        {
            Assert.Null(
                await scope.AppendRepository.TryAppendAsync(botKey, splitReceipt, conversationId)
            );
            Assert.Equal(1, splitCounter.InsertCount);
        }

        var allRows = await this.LoadMessagesByConversationAsync(conversationId);
        Assert.Equal(5, allRows.Count);
        var originalRow = Assert.Single(allRows, r => r.TelegramMessageId == changedTextMsgId);
        Assert.Equal("original text", originalRow.Text);
    }

    [Fact]
    public async Task Append_denies_missing_foreign_identity_mismatched_and_archived_destinations_without_writing()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("append-dest");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramConversationAppendDatabaseTests.baseTime
        );
        var otherSender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramConversationAppendDatabaseTests.baseTime
        );

        var activeOwnConversationId = await this.SeedConversationAsync(
            sender.UserId!.Value,
            sender.IdentityId!.Value,
            TelegramConversationAppendDatabaseTests.baseTime
        );
        var foreignConversationId = await this.SeedConversationAsync(
            otherSender.UserId!.Value,
            otherSender.IdentityId!.Value,
            TelegramConversationAppendDatabaseTests.baseTime
        );
        var archivedConversationId = await this.SeedConversationAsync(
            sender.UserId!.Value,
            sender.IdentityId!.Value,
            TelegramConversationAppendDatabaseTests.baseTime,
            archivedAt: TelegramConversationAppendDatabaseTests.baseTime.AddSeconds(5)
        );

        var (_, _, receipt, bindAt) = await this.ReceiveClaimAndBindAsync(
            botKey,
            sender.TelegramUserId,
            800_001L,
            "destination test"
        );

        await using (
            var scope = this.CreateAppendScope(new FixedTimeProvider(bindAt.AddSeconds(1)))
        )
        {
            Assert.Null(
                await scope.AppendRepository.TryAppendAsync(botKey, receipt, Guid.NewGuid())
            );
            Assert.Null(
                await scope.AppendRepository.TryAppendAsync(botKey, receipt, foreignConversationId)
            );
            Assert.Null(
                await scope.AppendRepository.TryAppendAsync(botKey, receipt, archivedConversationId)
            );
        }

        // Even if a resolver returned a mismatched identityId matching a tampered receipt,
        // the SQL conversation WHERE clause enforces c.identity_id = verified.IdentityId.
        var mismatchedIdentityId = Guid.NewGuid();
        var mismatchedReceipt = receipt with { IdentityId = mismatchedIdentityId };
        await using (
            var scope = this.CreateAppendScope(
                new FixedTimeProvider(bindAt.AddSeconds(2)),
                new SequenceIdentityResolver(
                    new TelegramIdentityLink(sender.UserId.Value, mismatchedIdentityId)
                )
            )
        )
        {
            Assert.Null(
                await scope.AppendRepository.TryAppendAsync(
                    botKey,
                    mismatchedReceipt,
                    activeOwnConversationId
                )
            );
        }

        Assert.Empty(await this.LoadMessagesByBotAsync(botKey));
    }

    [Fact]
    public async Task Append_denies_stale_fence_revocation_reassignment_expiry_before_commit_and_propagates_errors()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("append-sec");
        var otherBotKey = TelegramInboxTestHarness.UniqueBotKey("append-sec-other");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramConversationAppendDatabaseTests.baseTime
        );
        var conversationId = await this.SeedConversationAsync(
            sender.UserId!.Value,
            sender.IdentityId!.Value,
            TelegramConversationAppendDatabaseTests.baseTime
        );
        var (_, _, receipt, bindAt) = await this.ReceiveClaimAndBindAsync(
            botKey,
            sender.TelegramUserId,
            900_001L,
            "sensitive text",
            TimeSpan.FromSeconds(30)
        );

        // Stale / mismatched fences -> null without write.
        await using (
            var scope = this.CreateAppendScope(new FixedTimeProvider(bindAt.AddSeconds(1)))
        )
        {
            Assert.Null(
                await scope.AppendRepository.TryAppendAsync(otherBotKey, receipt, conversationId)
            );
            Assert.Null(
                await scope.AppendRepository.TryAppendAsync(
                    botKey,
                    receipt with
                    {
                        Fence = receipt.Fence with { LeaseToken = Guid.NewGuid() },
                    },
                    conversationId
                )
            );
            Assert.Null(
                await scope.AppendRepository.TryAppendAsync(
                    botKey,
                    receipt with
                    {
                        Fence = receipt.Fence with
                        {
                            ConcurrencyVersion = receipt.Fence.ConcurrencyVersion - 1L,
                        },
                    },
                    conversationId
                )
            );
            Assert.Null(
                await scope.AppendRepository.TryAppendAsync(
                    botKey,
                    receipt with
                    {
                        VerifiedOwnerUserId = Guid.NewGuid(),
                    },
                    conversationId
                )
            );
            Assert.Null(
                await scope.AppendRepository.TryAppendAsync(
                    botKey,
                    receipt with
                    {
                        IdentityId = Guid.NewGuid(),
                    },
                    conversationId
                )
            );
        }

        // Expiry right before commit (at TryCommitBeforeAsync check) -> null and no persisted row.
        var expiryBeforeCommitClock = new ScriptedTimeProvider(
            bindAt.AddSeconds(1), // initial lock check
            bindAt.AddSeconds(2), // post-resolve check
            bindAt.AddSeconds(3), // insert timestamp
            bindAt.AddSeconds(4), // post-insert reverify lock check
            bindAt.AddSeconds(5), // post-insert reverify post-resolve check
            receipt.Fence.LeaseUntil // TryCommitBeforeAsync deadline check
        );
        await using (var scope = this.CreateAppendScope(expiryBeforeCommitClock))
        {
            Assert.Null(
                await scope.AppendRepository.TryAppendAsync(botKey, receipt, conversationId)
            );
        }

        Assert.Empty(await this.LoadMessagesByBotAsync(botKey));

        // Resolver error propagates with no row written and no tracked entity left behind.
        var expectedError = new InvalidOperationException("simulated resolver boom");
        await using (
            var scope = this.CreateAppendScope(
                new FixedTimeProvider(bindAt.AddSeconds(1)),
                new ThrowingIdentityResolver(expectedError)
            )
        )
        {
            var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                scope.AppendRepository.TryAppendAsync(botKey, receipt, conversationId)
            );
            Assert.Same(expectedError, actual);
            Assert.Empty(scope.DbContext.ChangeTracker.Entries<TelegramInboxRow>());
        }

        Assert.Empty(await this.LoadMessagesByBotAsync(botKey));

        // Reassigned identity on post-insert re-resolve rolls back insert and returns null.
        var expectedLink = new TelegramIdentityLink(sender.UserId.Value, sender.IdentityId.Value);
        var reassignedLink = new TelegramIdentityLink(Guid.NewGuid(), Guid.NewGuid());
        var reassignResolver = new SequenceIdentityResolver(expectedLink, reassignedLink);
        await using (
            var scope = this.CreateAppendScope(
                new FixedTimeProvider(bindAt.AddSeconds(1)),
                reassignResolver
            )
        )
        {
            Assert.Null(
                await scope.AppendRepository.TryAppendAsync(botKey, receipt, conversationId)
            );
        }

        Assert.Equal(2, reassignResolver.ResolveCalls);
        Assert.Empty(await this.LoadMessagesByBotAsync(botKey));

        // Succeed once, then verify replay does NOT disclose after expiry or revocation.
        TelegramConversationAppendReceipt? committed;
        await using (
            var scope = this.CreateAppendScope(new FixedTimeProvider(bindAt.AddSeconds(1)))
        )
        {
            committed = await scope.AppendRepository.TryAppendAsync(
                botKey,
                receipt,
                conversationId
            );
        }

        Assert.NotNull(committed);
        Assert.Equal(TelegramConversationAppendDisposition.Inserted, committed!.Disposition);

        // Expired replay -> null (no disclosure).
        await using (
            var scope = this.CreateAppendScope(new FixedTimeProvider(receipt.Fence.LeaseUntil))
        )
        {
            Assert.Null(
                await scope.AppendRepository.TryAppendAsync(botKey, receipt, conversationId)
            );
        }

        // Revoked sender replay -> null (no disclosure).
        await this.RevokeSenderAccessAsync(sender.AccessId!.Value, bindAt.AddSeconds(2));
        await using (
            var scope = this.CreateAppendScope(new FixedTimeProvider(bindAt.AddSeconds(3)))
        )
        {
            Assert.Null(
                await scope.AppendRepository.TryAppendAsync(botKey, receipt, conversationId)
            );
        }

        Assert.Single(await this.LoadMessagesByBotAsync(botKey));
    }

    [Fact]
    public async Task Append_rechecks_identity_after_conversation_lock_wait_and_rolls_back_when_revoked()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("append-lockwait");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramConversationAppendDatabaseTests.baseTime
        );
        var conversationId = await this.SeedConversationAsync(
            sender.UserId!.Value,
            sender.IdentityId!.Value,
            TelegramConversationAppendDatabaseTests.baseTime
        );
        var (_, _, receipt, bindAt) = await this.ReceiveClaimAndBindAsync(
            botKey,
            sender.TelegramUserId,
            950_001L,
            "lock wait text"
        );

        await using var lockerDb = this.fixture.CreateRuntimeContext();
        await using var lockerTx = await lockerDb.Database.BeginTransactionAsync();
        await lockerDb.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM brew.conversation WHERE id = {conversationId} FOR UPDATE"
        );

        var insertStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var interceptor = new SignalOnInsertInterceptor(insertStarted);

        await using var appendScope = this.CreateAppendScope(
            new FixedTimeProvider(bindAt.AddSeconds(1)),
            interceptor: interceptor
        );
        var appendTask = appendScope.AppendRepository.TryAppendAsync(
            botKey,
            receipt,
            conversationId
        );

        await insertStarted.Task.WaitAsync(TelegramConversationAppendDatabaseTests.syncTimeout);
        await this.RevokeSenderAccessAsync(sender.AccessId!.Value, bindAt.AddSeconds(2));
        await lockerTx.RollbackAsync();

        var result = await appendTask.WaitAsync(
            TelegramConversationAppendDatabaseTests.syncTimeout
        );
        Assert.Null(result);
        Assert.Empty(await this.LoadMessagesByBotAsync(botKey));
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

    private sealed class ThrowingIdentityResolver(Exception exception) : ITelegramIdentityResolver
    {
        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        ) => Task.FromException<TelegramIdentityLink?>(exception);
    }

    private sealed class SequenceIdentityResolver(params TelegramIdentityLink?[] responses)
        : ITelegramIdentityResolver
    {
        private int index = -1;

        public int ResolveCalls => Math.Max(0, Volatile.Read(ref this.index) + 1);

        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        )
        {
            var next = Interlocked.Increment(ref this.index);
            return Task.FromResult(responses[Math.Min(next, responses.Length - 1)]);
        }
    }

    private sealed class BarrierOnceIdentityResolver(TelegramIdentityLink link, Barrier barrier)
        : ITelegramIdentityResolver
    {
        private int calls;

        public int ResolveCalls => Volatile.Read(ref this.calls);

        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        )
        {
            var current = Interlocked.Increment(ref this.calls);
            if (current == 1)
            {
                var reached = barrier.SignalAndWait(
                    TelegramConversationAppendDatabaseTests.syncTimeout,
                    cancellationToken
                );
                if (!reached)
                {
                    throw new TimeoutException(
                        "Timed out waiting for concurrent append workers at identity barrier."
                    );
                }
            }

            return Task.FromResult<TelegramIdentityLink?>(link);
        }
    }

    private sealed class InsertCountInterceptor : DbCommandInterceptor
    {
        private int insertCount;

        public int InsertCount => Volatile.Read(ref this.insertCount);

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (
                command.CommandText.Contains(
                    "INSERT INTO brew.conversation_message",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                Interlocked.Increment(ref this.insertCount);
            }

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class SignalOnInsertInterceptor(TaskCompletionSource signal)
        : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (
                command.CommandText.Contains(
                    "INSERT INTO brew.conversation_message",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                signal.TrySetResult();
            }

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class AppendScope(ServiceProvider provider, AsyncServiceScope scope)
        : IAsyncDisposable
    {
        public ITelegramInboxReceiver Receiver =>
            scope.ServiceProvider.GetRequiredService<ITelegramInboxReceiver>();

        public ITelegramInboxClaimRepository ClaimRepository =>
            scope.ServiceProvider.GetRequiredService<ITelegramInboxClaimRepository>();

        public ITelegramInboxBindRepository BindRepository =>
            scope.ServiceProvider.GetRequiredService<ITelegramInboxBindRepository>();

        public ITelegramConversationAppendRepository AppendRepository =>
            scope.ServiceProvider.GetRequiredService<ITelegramConversationAppendRepository>();

        public BrewBotDbContext DbContext =>
            scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();

        public async ValueTask DisposeAsync()
        {
            await scope.DisposeAsync();
            await provider.DisposeAsync();
        }
    }
}
