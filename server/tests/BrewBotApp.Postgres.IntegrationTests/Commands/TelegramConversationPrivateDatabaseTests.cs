using System.Data.Common;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using BarrierOnceIdentityResolver = BrewBotApp.Postgres.IntegrationTests.Commands.TelegramConversationPrivateTestSupport.BarrierOnceIdentityResolver;
using FixedTimeProvider = BrewBotApp.Postgres.IntegrationTests.Commands.TelegramConversationPrivateTestSupport.FixedTimeProvider;
using ScriptedTimeProvider = BrewBotApp.Postgres.IntegrationTests.Commands.TelegramConversationPrivateTestSupport.ScriptedTimeProvider;
using SequenceIdentityResolver = BrewBotApp.Postgres.IntegrationTests.Commands.TelegramConversationPrivateTestSupport.SequenceIdentityResolver;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class TelegramConversationPrivateDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private static readonly DateTimeOffset baseTime =
        TelegramConversationPrivateTestSupport.BaseTime;
    private static readonly TimeSpan syncTimeout =
        TelegramConversationPrivateTestSupport.SyncTimeout;

    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Private_append_creates_minimal_conversation_reuses_it_without_metadata_change_and_replays_same_inbox()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("priv-ok");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramConversationPrivateDatabaseTests.baseTime
        );
        const long firstMessageId = 1_100_001L;
        const string firstText = "  first brew note  ";

        var (inboxId, _, bindReceipt, bindAt) =
            await TelegramConversationPrivateTestSupport.ReceiveClaimAndBindAsync(
                this.fixture,
                botKey,
                sender.TelegramUserId,
                firstMessageId,
                firstText
            );
        var appendAt = bindAt.AddSeconds(2);
        var selectionInspector = new SelectionSqlInspector();

        TelegramConversationAppendReceipt? first;
        await using (
            var scope = TelegramConversationPrivateTestSupport.CreateAppendScope(
                this.fixture,
                clock: new FixedTimeProvider(appendAt),
                interceptor: selectionInspector,
                trackingBehavior: QueryTrackingBehavior.NoTracking,
                autoDetectChanges: false
            )
        )
        {
            first = await scope.AppendRepository.TryAppendPrivateAsync(botKey, bindReceipt);
            Assert.Empty(scope.DbContext.ChangeTracker.Entries());
            Assert.Null(scope.DbContext.Database.CurrentTransaction);
        }

        Assert.NotNull(first);
        Assert.Equal(TelegramConversationAppendDisposition.Inserted, first!.Disposition);
        Assert.NotEqual(Guid.Empty, first.MessageId);
        Assert.NotEqual(Guid.Empty, first.ConversationId);
        Assert.True(selectionInspector.SawUserIdentityLock);
        Assert.True(selectionInspector.SawSelectionQuery);
        Assert.False(selectionInspector.SelectionLoadedContent);

        var conversations =
            await TelegramConversationPrivateTestSupport.LoadConversationsByUserAsync(
                this.fixture,
                sender.UserId!.Value
            );
        var created = Assert.Single(conversations);
        Assert.Equal(first.ConversationId, created.Id);
        Assert.Equal(sender.UserId.Value, created.UserId);
        Assert.Equal(sender.IdentityId!.Value, created.IdentityId);
        Assert.Null(created.Title);
        Assert.Null(created.ActivePlanId);
        Assert.Null(created.ActiveSessionId);
        Assert.Null(created.Summary);
        Assert.Null(created.SummaryAsOf);
        Assert.Null(created.ArchivedAt);
        Assert.Equal(1L, created.ConcurrencyVersion);
        Assert.Equal(appendAt, created.CreatedAt);
        Assert.Equal(appendAt, created.UpdatedAt);

        var firstStored = Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                this.fixture,
                botKey
            )
        );
        Assert.Equal(first.MessageId, firstStored.Id);
        Assert.Equal(first.ConversationId, firstStored.ConversationId);
        Assert.Equal(inboxId, firstStored.InboxId);
        Assert.Equal("User", firstStored.Role);
        Assert.Equal("Text", firstStored.Kind);
        Assert.Equal(firstText, firstStored.Text);
        Assert.Equal(botKey, firstStored.BotKey);
        Assert.Equal(sender.TelegramUserId, firstStored.ChatId);
        Assert.Equal(firstMessageId, firstStored.TelegramMessageId);
        Assert.Equal(appendAt, firstStored.CreatedAt);

        // Non-User messages in the conversation must not block reuse.
        await TelegramConversationPrivateTestSupport.SeedMessageAsync(
            this.fixture,
            sender.UserId.Value,
            created.Id,
            inboxId: null,
            role: "Assistant",
            kind: "Text",
            text: "assistant reply",
            botKey: null,
            chatId: null,
            telegramMessageId: null,
            createdAt: appendAt.AddMilliseconds(500)
        );

        // Replay same inbox returns original IDs and creates no new conversation or message.
        await using (
            var replayScope = TelegramConversationPrivateTestSupport.CreateAppendScope(
                this.fixture,
                new FixedTimeProvider(appendAt.AddSeconds(1))
            )
        )
        {
            var replay = await replayScope.AppendRepository.TryAppendPrivateAsync(
                botKey,
                bindReceipt
            );
            Assert.NotNull(replay);
            Assert.Equal(TelegramConversationAppendDisposition.SameInbox, replay!.Disposition);
            Assert.Equal(first.MessageId, replay.MessageId);
            Assert.Equal(first.ConversationId, replay.ConversationId);
            Assert.Empty(replayScope.DbContext.ChangeTracker.Entries());
        }

        // Second distinct message reuses same conversation without mutating its metadata.
        var (_, _, secondReceipt, secondBindAt) =
            await TelegramConversationPrivateTestSupport.ReceiveClaimAndBindAsync(
                this.fixture,
                botKey,
                sender.TelegramUserId,
                firstMessageId + 1L,
                "second message"
            );
        TelegramConversationAppendReceipt? second;
        await using (
            var scope = TelegramConversationPrivateTestSupport.CreateAppendScope(
                this.fixture,
                new FixedTimeProvider(secondBindAt.AddSeconds(3))
            )
        )
        {
            second = await scope.AppendRepository.TryAppendPrivateAsync(botKey, secondReceipt);
        }

        Assert.NotNull(second);
        Assert.Equal(TelegramConversationAppendDisposition.Inserted, second!.Disposition);
        Assert.Equal(created.Id, second.ConversationId);
        Assert.NotEqual(first.MessageId, second.MessageId);

        var reloadedConversation = Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadConversationsByUserAsync(
                this.fixture,
                sender.UserId.Value
            )
        );
        Assert.Equal(created.UpdatedAt, reloadedConversation.UpdatedAt);
        Assert.Equal(created.ConcurrencyVersion, reloadedConversation.ConcurrencyVersion);
        Assert.Null(reloadedConversation.Title);

        var conversationMessages =
            await TelegramConversationPrivateTestSupport.LoadMessagesByConversationAsync(
                this.fixture,
                created.Id
            );
        Assert.Equal(3, conversationMessages.Count);
    }

    [Fact]
    public async Task Concurrent_private_append_distinct_messages_same_channel_creates_one_conversation_and_two_rows()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("priv-race-distinct");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramConversationPrivateDatabaseTests.baseTime
        );

        var (_, _, receiptA, bindAtA) =
            await TelegramConversationPrivateTestSupport.ReceiveClaimAndBindAsync(
                this.fixture,
                botKey,
                sender.TelegramUserId,
                1_200_001L,
                "message one"
            );
        var (_, _, receiptB, bindAtB) =
            await TelegramConversationPrivateTestSupport.ReceiveClaimAndBindAsync(
                this.fixture,
                botKey,
                sender.TelegramUserId,
                1_200_002L,
                "message two"
            );

        var raceTime = bindAtA > bindAtB ? bindAtA.AddSeconds(2) : bindAtB.AddSeconds(2);
        var expectedLink = new TelegramIdentityLink(sender.UserId!.Value, sender.IdentityId!.Value);
        using var barrier = new Barrier(2);
        var resolverA = new BarrierOnceIdentityResolver(expectedLink, barrier);
        var resolverB = new BarrierOnceIdentityResolver(expectedLink, barrier);
        var inspectorA = new SelectionSqlInspector();
        var inspectorB = new SelectionSqlInspector();

        async Task<TelegramConversationAppendReceipt?> RunWorkerAsync(
            TelegramInboxBindReceipt receipt,
            ITelegramIdentityResolver resolver,
            SelectionSqlInspector inspector
        )
        {
            await using var scope = TelegramConversationPrivateTestSupport.CreateAppendScope(
                this.fixture,
                new FixedTimeProvider(raceTime),
                resolver,
                inspector
            );
            return await scope.AppendRepository.TryAppendPrivateAsync(botKey, receipt);
        }

        var results = await Task.WhenAll(
            RunWorkerAsync(receiptA, resolverA, inspectorA),
            RunWorkerAsync(receiptB, resolverB, inspectorB)
        );

        Assert.All(results, Assert.NotNull);
        Assert.All(
            results,
            r => Assert.Equal(TelegramConversationAppendDisposition.Inserted, r!.Disposition)
        );
        Assert.Equal(results[0]!.ConversationId, results[1]!.ConversationId);
        Assert.NotEqual(results[0]!.MessageId, results[1]!.MessageId);
        Assert.True(inspectorA.SawUserIdentityLock);
        Assert.True(inspectorB.SawUserIdentityLock);

        var conversation = Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadConversationsByUserAsync(
                this.fixture,
                sender.UserId.Value
            )
        );
        Assert.Equal(results[0]!.ConversationId, conversation.Id);
        var messages = await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
            this.fixture,
            botKey
        );
        Assert.Equal(2, messages.Count);
        Assert.All(messages, m => Assert.Equal(conversation.Id, m.ConversationId));
    }

    [Fact]
    public async Task Concurrent_private_append_two_updates_same_message_creates_one_conversation_one_row_and_returns_same_ids()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("priv-race-dup");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramConversationPrivateDatabaseTests.baseTime
        );
        const long messageId = 1_300_001L;
        const string exactText = "same private message";

        var (_, _, receiptA, bindAtA) =
            await TelegramConversationPrivateTestSupport.ReceiveClaimAndBindAsync(
                this.fixture,
                botKey,
                sender.TelegramUserId,
                messageId,
                exactText
            );
        var (_, _, receiptB, bindAtB) =
            await TelegramConversationPrivateTestSupport.ReceiveClaimAndBindAsync(
                this.fixture,
                botKey,
                sender.TelegramUserId,
                messageId,
                exactText
            );

        var raceTime = bindAtA > bindAtB ? bindAtA.AddSeconds(2) : bindAtB.AddSeconds(2);
        var expectedLink = new TelegramIdentityLink(sender.UserId!.Value, sender.IdentityId!.Value);
        using var barrier = new Barrier(2);
        var resolverA = new BarrierOnceIdentityResolver(expectedLink, barrier);
        var resolverB = new BarrierOnceIdentityResolver(expectedLink, barrier);

        async Task<TelegramConversationAppendReceipt?> RunWorkerAsync(
            TelegramInboxBindReceipt receipt,
            ITelegramIdentityResolver resolver
        )
        {
            await using var scope = TelegramConversationPrivateTestSupport.CreateAppendScope(
                this.fixture,
                new FixedTimeProvider(raceTime),
                resolver
            );
            return await scope.AppendRepository.TryAppendPrivateAsync(botKey, receipt);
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
        Assert.Equal(inserted.ConversationId, duplicate.ConversationId);

        var conversation = Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadConversationsByUserAsync(
                this.fixture,
                sender.UserId.Value
            )
        );
        var persisted = Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                this.fixture,
                botKey
            )
        );
        Assert.Equal(inserted.ConversationId, conversation.Id);
        Assert.Equal(inserted.MessageId, persisted.Id);
        Assert.Equal(exactText, persisted.Text);
    }

    [Fact]
    public async Task Private_append_isolates_different_bots_and_never_reuses_empty_or_unattributed_conversations()
    {
        var botA = TelegramInboxTestHarness.UniqueBotKey("priv-bot-a");
        var botB = TelegramInboxTestHarness.UniqueBotKey("priv-bot-b");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramConversationPrivateDatabaseTests.baseTime
        );

        var emptyConversationId =
            await TelegramConversationPrivateTestSupport.SeedConversationAsync(
                this.fixture,
                sender.UserId!.Value,
                sender.IdentityId!.Value,
                TelegramConversationPrivateDatabaseTests.baseTime
            );
        var unattributedConversationId =
            await TelegramConversationPrivateTestSupport.SeedConversationAsync(
                this.fixture,
                sender.UserId.Value,
                sender.IdentityId.Value,
                TelegramConversationPrivateDatabaseTests.baseTime
            );
        await TelegramConversationPrivateTestSupport.SeedMessageAsync(
            this.fixture,
            sender.UserId.Value,
            unattributedConversationId,
            inboxId: null,
            role: "User",
            kind: "Text",
            text: "web message",
            botKey: null,
            chatId: null,
            telegramMessageId: null,
            createdAt: TelegramConversationPrivateDatabaseTests.baseTime
        );

        var (_, _, receiptA1, bindAtA1) =
            await TelegramConversationPrivateTestSupport.ReceiveClaimAndBindAsync(
                this.fixture,
                botA,
                sender.TelegramUserId,
                1_400_001L,
                "bot A message 1"
            );
        var (_, _, receiptB1, bindAtB1) =
            await TelegramConversationPrivateTestSupport.ReceiveClaimAndBindAsync(
                this.fixture,
                botB,
                sender.TelegramUserId,
                1_400_001L,
                "bot B message 1"
            );
        var (_, _, receiptA2, bindAtA2) =
            await TelegramConversationPrivateTestSupport.ReceiveClaimAndBindAsync(
                this.fixture,
                botA,
                sender.TelegramUserId,
                1_400_002L,
                "bot A message 2"
            );

        TelegramConversationAppendReceipt? resA1;
        TelegramConversationAppendReceipt? resB1;
        TelegramConversationAppendReceipt? resA2;
        await using (
            var scope = TelegramConversationPrivateTestSupport.CreateAppendScope(
                this.fixture,
                new FixedTimeProvider(bindAtA1.AddSeconds(1))
            )
        )
        {
            resA1 = await scope.AppendRepository.TryAppendPrivateAsync(botA, receiptA1);
        }

        await using (
            var scope = TelegramConversationPrivateTestSupport.CreateAppendScope(
                this.fixture,
                new FixedTimeProvider(bindAtB1.AddSeconds(1))
            )
        )
        {
            resB1 = await scope.AppendRepository.TryAppendPrivateAsync(botB, receiptB1);
        }

        await using (
            var scope = TelegramConversationPrivateTestSupport.CreateAppendScope(
                this.fixture,
                new FixedTimeProvider(bindAtA2.AddSeconds(1))
            )
        )
        {
            resA2 = await scope.AppendRepository.TryAppendPrivateAsync(botA, receiptA2);
        }

        Assert.NotNull(resA1);
        Assert.NotNull(resB1);
        Assert.NotNull(resA2);
        Assert.NotEqual(emptyConversationId, resA1!.ConversationId);
        Assert.NotEqual(unattributedConversationId, resA1.ConversationId);
        Assert.NotEqual(emptyConversationId, resB1!.ConversationId);
        Assert.NotEqual(unattributedConversationId, resB1.ConversationId);
        Assert.NotEqual(resA1.ConversationId, resB1.ConversationId);
        Assert.Equal(resA1.ConversationId, resA2!.ConversationId);

        Assert.Empty(
            await TelegramConversationPrivateTestSupport.LoadMessagesByConversationAsync(
                this.fixture,
                emptyConversationId
            )
        );
        Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadMessagesByConversationAsync(
                this.fixture,
                unattributedConversationId
            )
        );
        Assert.Equal(
            4,
            (
                await TelegramConversationPrivateTestSupport.LoadConversationsByUserAsync(
                    this.fixture,
                    sender.UserId.Value
                )
            ).Count
        );
    }

    [Fact]
    public async Task Private_append_archive_then_replay_leaves_no_empty_conversation_and_new_message_opens_fresh()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("priv-archive");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramConversationPrivateDatabaseTests.baseTime
        );
        const long firstMessageId = 1_500_001L;
        const string firstText = "before archive";

        var (_, _, firstReceipt, firstBindAt) =
            await TelegramConversationPrivateTestSupport.ReceiveClaimAndBindAsync(
                this.fixture,
                botKey,
                sender.TelegramUserId,
                firstMessageId,
                firstText
            );
        TelegramConversationAppendReceipt? first;
        await using (
            var scope = TelegramConversationPrivateTestSupport.CreateAppendScope(
                this.fixture,
                new FixedTimeProvider(firstBindAt.AddSeconds(1))
            )
        )
        {
            first = await scope.AppendRepository.TryAppendPrivateAsync(botKey, firstReceipt);
        }

        Assert.NotNull(first);
        Assert.Equal(TelegramConversationAppendDisposition.Inserted, first!.Disposition);

        await TelegramConversationPrivateTestSupport.ArchiveConversationAsync(
            this.fixture,
            first.ConversationId,
            firstBindAt.AddSeconds(2)
        );

        // Same inbox replay against archived history returns original ids and rolls back any new conversation.
        await using (
            var scope = TelegramConversationPrivateTestSupport.CreateAppendScope(
                this.fixture,
                new FixedTimeProvider(firstBindAt.AddSeconds(3))
            )
        )
        {
            var replay = await scope.AppendRepository.TryAppendPrivateAsync(botKey, firstReceipt);
            Assert.NotNull(replay);
            Assert.Equal(TelegramConversationAppendDisposition.SameInbox, replay!.Disposition);
            Assert.Equal(first.MessageId, replay.MessageId);
            Assert.Equal(first.ConversationId, replay.ConversationId);
        }

        // Duplicate update replay against archived history also leaves no empty conversation.
        var (_, _, dupReceipt, dupBindAt) =
            await TelegramConversationPrivateTestSupport.ReceiveClaimAndBindAsync(
                this.fixture,
                botKey,
                sender.TelegramUserId,
                firstMessageId,
                firstText
            );
        await using (
            var scope = TelegramConversationPrivateTestSupport.CreateAppendScope(
                this.fixture,
                new FixedTimeProvider(dupBindAt.AddSeconds(4))
            )
        )
        {
            var duplicate = await scope.AppendRepository.TryAppendPrivateAsync(botKey, dupReceipt);
            Assert.NotNull(duplicate);
            Assert.Equal(
                TelegramConversationAppendDisposition.DuplicateUpdate,
                duplicate!.Disposition
            );
            Assert.Equal(first.MessageId, duplicate.MessageId);
            Assert.Equal(first.ConversationId, duplicate.ConversationId);
        }

        // Conflicting update with tampered text returns null and leaves no empty conversation.
        var (_, _, conflictReceipt, conflictBindAt) =
            await TelegramConversationPrivateTestSupport.ReceiveClaimAndBindAsync(
                this.fixture,
                botKey,
                sender.TelegramUserId,
                firstMessageId,
                "tampered text"
            );
        await using (
            var scope = TelegramConversationPrivateTestSupport.CreateAppendScope(
                this.fixture,
                new FixedTimeProvider(conflictBindAt.AddSeconds(5))
            )
        )
        {
            Assert.Null(
                await scope.AppendRepository.TryAppendPrivateAsync(botKey, conflictReceipt)
            );
        }

        Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadConversationsByUserAsync(
                this.fixture,
                sender.UserId!.Value
            )
        );
        Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                this.fixture,
                botKey
            )
        );

        // New message opens a fresh active conversation.
        var (_, _, newReceipt, newBindAt) =
            await TelegramConversationPrivateTestSupport.ReceiveClaimAndBindAsync(
                this.fixture,
                botKey,
                sender.TelegramUserId,
                firstMessageId + 1L,
                "after archive"
            );
        TelegramConversationAppendReceipt? fresh;
        await using (
            var scope = TelegramConversationPrivateTestSupport.CreateAppendScope(
                this.fixture,
                new FixedTimeProvider(newBindAt.AddSeconds(6))
            )
        )
        {
            fresh = await scope.AppendRepository.TryAppendPrivateAsync(botKey, newReceipt);
        }

        Assert.NotNull(fresh);
        Assert.Equal(TelegramConversationAppendDisposition.Inserted, fresh!.Disposition);
        Assert.NotEqual(first.ConversationId, fresh.ConversationId);

        var allConversations =
            await TelegramConversationPrivateTestSupport.LoadConversationsByUserAsync(
                this.fixture,
                sender.UserId.Value
            );
        Assert.Equal(2, allConversations.Count);
        Assert.Equal(
            2,
            (
                await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                    this.fixture,
                    botKey
                )
            ).Count
        );
    }

    [Fact]
    public async Task Private_append_fails_closed_on_ambiguous_mixed_unknown_or_archived_identity_and_conflict()
    {
        var botKey = TelegramInboxTestHarness.UniqueBotKey("priv-fail");
        var otherBotKey = TelegramInboxTestHarness.UniqueBotKey("priv-fail-other");

        // 1. Ambiguous: two active conversations both matching (botKey, chatId).
        var ambigSender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramConversationPrivateDatabaseTests.baseTime
        );
        var ambigC1 = await TelegramConversationPrivateTestSupport.SeedConversationAsync(
            this.fixture,
            ambigSender.UserId!.Value,
            ambigSender.IdentityId!.Value,
            TelegramConversationPrivateDatabaseTests.baseTime
        );
        var ambigC2 = await TelegramConversationPrivateTestSupport.SeedConversationAsync(
            this.fixture,
            ambigSender.UserId.Value,
            ambigSender.IdentityId.Value,
            TelegramConversationPrivateDatabaseTests.baseTime
        );
        await TelegramConversationPrivateTestSupport.SeedMessageAsync(
            this.fixture,
            ambigSender.UserId.Value,
            ambigC1,
            null,
            "User",
            "Text",
            "m1",
            botKey,
            ambigSender.TelegramUserId,
            1_600_001L,
            TelegramConversationPrivateDatabaseTests.baseTime
        );
        await TelegramConversationPrivateTestSupport.SeedMessageAsync(
            this.fixture,
            ambigSender.UserId.Value,
            ambigC2,
            null,
            "User",
            "Text",
            "m2",
            botKey,
            ambigSender.TelegramUserId,
            1_600_002L,
            TelegramConversationPrivateDatabaseTests.baseTime
        );
        var (_, _, ambigReceipt, ambigBindAt) =
            await TelegramConversationPrivateTestSupport.ReceiveClaimAndBindAsync(
                this.fixture,
                botKey,
                ambigSender.TelegramUserId,
                1_600_003L,
                "ambiguous"
            );
        await using (
            var scope = TelegramConversationPrivateTestSupport.CreateAppendScope(
                this.fixture,
                new FixedTimeProvider(ambigBindAt.AddSeconds(1))
            )
        )
        {
            Assert.Null(await scope.AppendRepository.TryAppendPrivateAsync(botKey, ambigReceipt));
        }

        Assert.Equal(
            2,
            (
                await TelegramConversationPrivateTestSupport.LoadConversationsByUserAsync(
                    this.fixture,
                    ambigSender.UserId.Value
                )
            ).Count
        );
        Assert.Equal(
            2,
            (
                await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                    this.fixture,
                    botKey
                )
            ).Count
        );

        // 2. Mixed: matching (botKey, chatId) + another bot.
        await this.AssertMixedHistoryRejectedAsync(
            botKey,
            otherBotKey,
            otherChatOffset: 0L,
            unknownTuple: false
        );

        // 3. Mixed: matching (botKey, chatId) + another chatId.
        await this.AssertMixedHistoryRejectedAsync(
            botKey,
            botKey,
            otherChatOffset: 77L,
            unknownTuple: false
        );

        // 4. Mixed: matching (botKey, chatId) + unknown (NULL tuple) User message.
        await this.AssertMixedHistoryRejectedAsync(
            botKey,
            otherBotKey: null,
            otherChatOffset: 0L,
            unknownTuple: true
        );

        // 5. Archived identity rejected by brew.user_identity FOR NO KEY UPDATE even with resolver override.
        var archivedIdSender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramConversationPrivateDatabaseTests.baseTime
        );
        var (_, _, archivedIdReceipt, archivedIdBindAt) =
            await TelegramConversationPrivateTestSupport.ReceiveClaimAndBindAsync(
                this.fixture,
                botKey,
                archivedIdSender.TelegramUserId,
                1_600_901L,
                "archived identity"
            );
        await using (var db = this.fixture.CreateRuntimeContext())
        {
            var identity = await db.Set<UserIdentityRow>()
                .SingleAsync(row => row.Id == archivedIdSender.IdentityId!.Value);
            identity.ArchivedAt = archivedIdBindAt.AddSeconds(1);
            identity.ConcurrencyVersion += 1L;
            await db.SaveChangesAsync();
        }

        await using (
            var scope = TelegramConversationPrivateTestSupport.CreateAppendScope(
                this.fixture,
                new FixedTimeProvider(archivedIdBindAt.AddSeconds(2)),
                new SequenceIdentityResolver(
                    new TelegramIdentityLink(
                        archivedIdSender.UserId!.Value,
                        archivedIdSender.IdentityId!.Value
                    )
                )
            )
        )
        {
            Assert.Null(
                await scope.AppendRepository.TryAppendPrivateAsync(botKey, archivedIdReceipt)
            );
        }

        Assert.Empty(
            await TelegramConversationPrivateTestSupport.LoadConversationsByUserAsync(
                this.fixture,
                archivedIdSender.UserId.Value
            )
        );

        // 6. Conflict on inbox_id with no matching active conversation leaves no new conversation.
        var conflictSender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramConversationPrivateDatabaseTests.baseTime
        );
        var unrelatedConversationId =
            await TelegramConversationPrivateTestSupport.SeedConversationAsync(
                this.fixture,
                conflictSender.UserId!.Value,
                conflictSender.IdentityId!.Value,
                TelegramConversationPrivateDatabaseTests.baseTime
            );
        var (conflictInboxId, _, conflictReceipt, conflictBindAt) =
            await TelegramConversationPrivateTestSupport.ReceiveClaimAndBindAsync(
                this.fixture,
                botKey,
                conflictSender.TelegramUserId,
                1_600_950L,
                "inbox conflict"
            );
        await TelegramConversationPrivateTestSupport.SeedMessageAsync(
            this.fixture,
            conflictSender.UserId.Value,
            unrelatedConversationId,
            conflictInboxId,
            "Assistant",
            "Text",
            "existing assistant row holding inbox_id",
            null,
            null,
            null,
            conflictBindAt
        );
        await using (
            var scope = TelegramConversationPrivateTestSupport.CreateAppendScope(
                this.fixture,
                new FixedTimeProvider(conflictBindAt.AddSeconds(1))
            )
        )
        {
            Assert.Null(
                await scope.AppendRepository.TryAppendPrivateAsync(botKey, conflictReceipt)
            );
        }

        Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadConversationsByUserAsync(
                this.fixture,
                conflictSender.UserId.Value
            )
        );
    }

    [Fact]
    public async Task Private_append_expired_lease_or_revocation_after_identity_lock_wait_leaves_no_conversation_or_message()
    {
        // Case A: Revocation during FOR NO KEY UPDATE wait.
        var botKey = TelegramInboxTestHarness.UniqueBotKey("priv-lockwait");
        var revokedSender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramConversationPrivateDatabaseTests.baseTime
        );
        var (_, _, revokedReceipt, revokedBindAt) =
            await TelegramConversationPrivateTestSupport.ReceiveClaimAndBindAsync(
                this.fixture,
                botKey,
                revokedSender.TelegramUserId,
                1_700_001L,
                "revoked during lock wait"
            );

        await using (var lockerDb = this.fixture.CreateRuntimeContext())
        await using (var lockerTx = await lockerDb.Database.BeginTransactionAsync())
        {
            await lockerDb.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM brew.user_identity WHERE id = {revokedSender.IdentityId!.Value} FOR UPDATE"
            );

            var lockStarted = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            var inspector = new SelectionSqlInspector(onIdentityLock: lockStarted);

            await using var scope = TelegramConversationPrivateTestSupport.CreateAppendScope(
                this.fixture,
                new FixedTimeProvider(revokedBindAt.AddSeconds(1)),
                interceptor: inspector
            );
            var appendTask = scope.AppendRepository.TryAppendPrivateAsync(botKey, revokedReceipt);

            await lockStarted.Task.WaitAsync(TelegramConversationPrivateDatabaseTests.syncTimeout);
            await TelegramConversationPrivateTestSupport.RevokeSenderAccessAsync(
                this.fixture,
                revokedSender.AccessId!.Value,
                revokedBindAt.AddSeconds(2)
            );
            await lockerTx.RollbackAsync();

            var result = await appendTask.WaitAsync(
                TelegramConversationPrivateDatabaseTests.syncTimeout
            );
            Assert.Null(result);
            Assert.Empty(scope.DbContext.ChangeTracker.Entries());
            Assert.Null(scope.DbContext.Database.CurrentTransaction);
        }

        Assert.Empty(
            await TelegramConversationPrivateTestSupport.LoadConversationsByUserAsync(
                this.fixture,
                revokedSender.UserId!.Value
            )
        );
        Assert.Empty(
            await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                this.fixture,
                botKey
            )
        );

        // Case B: Lease expires during FOR NO KEY UPDATE wait.
        var expiredSender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramConversationPrivateDatabaseTests.baseTime
        );
        var (_, _, expiredReceipt, expiredBindAt) =
            await TelegramConversationPrivateTestSupport.ReceiveClaimAndBindAsync(
                this.fixture,
                botKey,
                expiredSender.TelegramUserId,
                1_700_002L,
                "expired during lock wait",
                TimeSpan.FromSeconds(30)
            );

        var expiryClock = new ScriptedTimeProvider(
            expiredBindAt.AddSeconds(1), // initial lock check
            expiredBindAt.AddSeconds(2), // post-resolve check
            expiredReceipt.Fence.LeaseUntil // after identity lock wait (expired)
        );
        await using (var lockerDb = this.fixture.CreateRuntimeContext())
        await using (var lockerTx = await lockerDb.Database.BeginTransactionAsync())
        {
            await lockerDb.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM brew.user_identity WHERE id = {expiredSender.IdentityId!.Value} FOR UPDATE"
            );

            var lockStarted = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            var inspector = new SelectionSqlInspector(onIdentityLock: lockStarted);

            await using var scope = TelegramConversationPrivateTestSupport.CreateAppendScope(
                this.fixture,
                expiryClock,
                interceptor: inspector
            );
            var appendTask = scope.AppendRepository.TryAppendPrivateAsync(botKey, expiredReceipt);

            await lockStarted.Task.WaitAsync(TelegramConversationPrivateDatabaseTests.syncTimeout);
            await lockerTx.RollbackAsync();

            var result = await appendTask.WaitAsync(
                TelegramConversationPrivateDatabaseTests.syncTimeout
            );
            Assert.Null(result);
            Assert.Empty(scope.DbContext.ChangeTracker.Entries());
            Assert.Null(scope.DbContext.Database.CurrentTransaction);
        }

        Assert.Empty(
            await TelegramConversationPrivateTestSupport.LoadConversationsByUserAsync(
                this.fixture,
                expiredSender.UserId!.Value
            )
        );
        Assert.Empty(
            await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
                this.fixture,
                botKey
            )
        );
    }

    private async Task AssertMixedHistoryRejectedAsync(
        string botKey,
        string? otherBotKey,
        long otherChatOffset,
        bool unknownTuple
    )
    {
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            TelegramConversationPrivateDatabaseTests.baseTime
        );
        var conversationId = await TelegramConversationPrivateTestSupport.SeedConversationAsync(
            this.fixture,
            sender.UserId!.Value,
            sender.IdentityId!.Value,
            TelegramConversationPrivateDatabaseTests.baseTime
        );
        await TelegramConversationPrivateTestSupport.SeedMessageAsync(
            this.fixture,
            sender.UserId.Value,
            conversationId,
            null,
            "User",
            "Text",
            "matching origin",
            botKey,
            sender.TelegramUserId,
            TelegramInboxTestHarness.NextUpdateId(),
            TelegramConversationPrivateDatabaseTests.baseTime
        );
        await TelegramConversationPrivateTestSupport.SeedMessageAsync(
            this.fixture,
            sender.UserId.Value,
            conversationId,
            null,
            "User",
            "Text",
            "other origin",
            unknownTuple ? null : otherBotKey,
            unknownTuple ? null : sender.TelegramUserId + otherChatOffset,
            unknownTuple ? null : TelegramInboxTestHarness.NextUpdateId(),
            TelegramConversationPrivateDatabaseTests.baseTime.AddSeconds(1)
        );

        var (_, _, receipt, bindAt) =
            await TelegramConversationPrivateTestSupport.ReceiveClaimAndBindAsync(
                this.fixture,
                botKey,
                sender.TelegramUserId,
                TelegramInboxTestHarness.NextUpdateId(),
                "new message into mixed"
            );
        await using (
            var scope = TelegramConversationPrivateTestSupport.CreateAppendScope(
                this.fixture,
                new FixedTimeProvider(bindAt.AddSeconds(1))
            )
        )
        {
            Assert.Null(await scope.AppendRepository.TryAppendPrivateAsync(botKey, receipt));
        }

        Assert.Single(
            await TelegramConversationPrivateTestSupport.LoadConversationsByUserAsync(
                this.fixture,
                sender.UserId.Value
            )
        );
        Assert.Equal(
            2,
            (
                await TelegramConversationPrivateTestSupport.LoadMessagesByConversationAsync(
                    this.fixture,
                    conversationId
                )
            ).Count
        );
    }

    private sealed class SelectionSqlInspector(TaskCompletionSource? onIdentityLock = null)
        : DbCommandInterceptor
    {
        private int sawUserIdentityLock;
        private int sawSelectionQuery;
        private int selectionLoadedContent;

        public bool SawUserIdentityLock => Volatile.Read(ref this.sawUserIdentityLock) != 0;
        public bool SawSelectionQuery => Volatile.Read(ref this.sawSelectionQuery) != 0;
        public bool SelectionLoadedContent => Volatile.Read(ref this.selectionLoadedContent) != 0;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            var sql = command.CommandText;
            if (
                sql.Contains("FROM brew.user_identity", StringComparison.OrdinalIgnoreCase)
                && sql.Contains("FOR NO KEY UPDATE", StringComparison.OrdinalIgnoreCase)
            )
            {
                Interlocked.Exchange(ref this.sawUserIdentityLock, 1);
                onIdentityLock?.TrySetResult();
            }
            else if (
                sql.Contains("FROM brew.conversation AS c", StringComparison.OrdinalIgnoreCase)
                && sql.Contains("LIMIT 2", StringComparison.OrdinalIgnoreCase)
            )
            {
                Interlocked.Exchange(ref this.sawSelectionQuery, 1);
                if (
                    sql.Contains(".text", StringComparison.OrdinalIgnoreCase)
                    || sql.Contains("raw_transcript", StringComparison.OrdinalIgnoreCase)
                )
                {
                    Interlocked.Exchange(ref this.selectionLoadedContent, 1);
                }
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
