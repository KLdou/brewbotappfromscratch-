using System.Text;
using System.Text.Json;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Infrastructure.Telegram;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class TelegramDispatchDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private static readonly DateTimeOffset baseTime = new(2026, 12, 31, 2, 0, 0, TimeSpan.Zero);

    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Candidate_reader_filters_bot_leases_terminal_states_whitespace_slash_and_paginates_tied_timestamps()
    {
        var clock = new AdjustableTimeProvider(baseTime);
        var botA = TelegramInboxTestHarness.UniqueBotKey("disp-a");
        var botB = TelegramInboxTestHarness.UniqueBotKey("disp-b");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            baseTime
        );

        var tiedAt = baseTime.AddSeconds(-60);
        var slash1 = await SeedInboxAsync(
            botA,
            sender.TelegramUserId,
            "{\"message_id\":1,\"text\":\"/status\"}",
            "Received",
            tiedAt
        );
        var slashLeadingWs = await SeedInboxAsync(
            botA,
            sender.TelegramUserId,
            "{\"message_id\":2,\"text\":\"\\u00A0\\u2003\\u0085/unknown\"}",
            "Received",
            tiedAt
        );
        var expiredClaim = await SeedInboxAsync(
            botA,
            sender.TelegramUserId,
            "{\"message_id\":3,\"text\":\"/timers\"}",
            "Claimed",
            baseTime.AddSeconds(-50),
            leaseOwner: Guid.NewGuid(),
            leaseUntil: baseTime.AddSeconds(-1),
            attempts: 1
        );

        // Excluded rows: live lease, terminal, ordinary text, non-string text, other bot.
        await SeedInboxAsync(
            botA,
            sender.TelegramUserId,
            "{\"message_id\":4,\"text\":\"/status\"}",
            "Claimed",
            tiedAt,
            leaseOwner: Guid.NewGuid(),
            leaseUntil: baseTime.AddMinutes(2),
            attempts: 1
        );
        await SeedInboxAsync(
            botA,
            sender.TelegramUserId,
            "{\"message_id\":5,\"text\":\"/status\"}",
            "Processed",
            tiedAt,
            verifiedUserId: sender.UserId,
            attempts: 1
        );
        await SeedInboxAsync(
            botA,
            sender.TelegramUserId,
            "{\"message_id\":6,\"text\":\"/status\"}",
            "Failed",
            tiedAt
        );
        await SeedInboxAsync(
            botA,
            sender.TelegramUserId,
            "{\"message_id\":7,\"text\":\"hello /status\"}",
            "Received",
            tiedAt
        );
        await SeedInboxAsync(
            botA,
            sender.TelegramUserId,
            "{\"message_id\":8,\"text\":\"   \"}",
            "Received",
            tiedAt
        );
        await SeedInboxAsync(
            botA,
            sender.TelegramUserId,
            "{\"message_id\":9,\"text\":42}",
            "Received",
            tiedAt
        );
        await SeedInboxAsync(
            botB,
            sender.TelegramUserId,
            "{\"message_id\":10,\"text\":\"/status\"}",
            "Received",
            tiedAt
        );

        await using var provider = BuildDispatchProvider(
            clock,
            new DelegateSender(
                (_, _) =>
                    Task.FromResult(
                        new TelegramPlainTextSendResult(TelegramPlainTextSendStatus.Sent, 1L)
                    )
            )
        );

        IReadOnlyList<TelegramDispatchCandidate> page1;
        await using (var scope = provider.CreateAsyncScope())
        {
            var reader =
                scope.ServiceProvider.GetRequiredService<ITelegramDispatchCandidateReader>();
            page1 = await reader.ReadInboxCandidatesAsync(botA, baseTime, 2, null);
        }

        Assert.Equal(2, page1.Count);
        var expectedTied = new[] { slash1, slashLeadingWs }.OrderBy(id => id).ToArray();
        Assert.Equal(expectedTied, page1.Select(c => c.WorkId).ToArray());

        IReadOnlyList<TelegramDispatchCandidate> page2;
        await using (var scope = provider.CreateAsyncScope())
        {
            var reader =
                scope.ServiceProvider.GetRequiredService<ITelegramDispatchCandidateReader>();
            var cursor = new TelegramDispatchCursor(page1[^1].CreatedAtUtc, page1[^1].QueueId);
            page2 = await reader.ReadInboxCandidatesAsync(botA, baseTime, 2, cursor);
        }

        var single = Assert.Single(page2);
        Assert.Equal(expiredClaim, single.WorkId);
    }

    [Fact]
    public async Task Reply_candidate_reader_filters_bot_ownership_processed_inbox_leases_terminal_states_and_returns_message_id()
    {
        var clock = new AdjustableTimeProvider(baseTime);
        var botA = TelegramInboxTestHarness.UniqueBotKey("disp-rep-a");
        var botB = TelegramInboxTestHarness.UniqueBotKey("disp-rep-b");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            baseTime
        );
        var otherSender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            baseTime
        );
        var convA = await TelegramConversationPrivateTestSupport.SeedConversationAsync(
            this.fixture,
            sender.UserId!.Value,
            sender.IdentityId!.Value,
            baseTime
        );
        var convB = await TelegramConversationPrivateTestSupport.SeedConversationAsync(
            this.fixture,
            otherSender.UserId!.Value,
            otherSender.IdentityId!.Value,
            baseTime
        );

        var tiedAt = baseTime.AddSeconds(-40);
        var (outbox1, msg1) = await SeedProcessedReplyOutboxAsync(
            botA,
            sender.UserId!.Value,
            sender.TelegramUserId,
            convA,
            101L,
            "Pending",
            tiedAt
        );
        var (outbox2, msg2) = await SeedProcessedReplyOutboxAsync(
            botA,
            sender.UserId!.Value,
            sender.TelegramUserId,
            convA,
            102L,
            "Claimed",
            tiedAt,
            leaseToken: Guid.NewGuid(),
            leaseUntil: baseTime.AddSeconds(-1),
            attempts: 1
        );

        // Excluded: live Claimed, terminal Sent, terminal Suppressed, other bot.
        await SeedProcessedReplyOutboxAsync(
            botA,
            sender.UserId!.Value,
            sender.TelegramUserId,
            convA,
            103L,
            "Claimed",
            tiedAt,
            leaseToken: Guid.NewGuid(),
            leaseUntil: baseTime.AddMinutes(2),
            attempts: 1
        );
        await SeedProcessedReplyOutboxAsync(
            botA,
            sender.UserId!.Value,
            sender.TelegramUserId,
            convA,
            104L,
            "Sent",
            tiedAt,
            attempts: 1,
            sentTelegramMessageId: 901L
        );
        await SeedProcessedReplyOutboxAsync(
            botA,
            sender.UserId!.Value,
            sender.TelegramUserId,
            convA,
            105L,
            "Suppressed",
            tiedAt,
            attempts: 1
        );
        await SeedProcessedReplyOutboxAsync(
            botB,
            otherSender.UserId!.Value,
            otherSender.TelegramUserId,
            convB,
            106L,
            "Pending",
            tiedAt
        );

        await using var provider = BuildDispatchProvider(
            clock,
            new DelegateSender(
                (_, _) =>
                    Task.FromResult(
                        new TelegramPlainTextSendResult(TelegramPlainTextSendStatus.Sent, 1L)
                    )
            )
        );

        IReadOnlyList<TelegramDispatchCandidate> page1;
        await using (var scope = provider.CreateAsyncScope())
        {
            var reader =
                scope.ServiceProvider.GetRequiredService<ITelegramDispatchCandidateReader>();
            page1 = await reader.ReadReplyCandidatesAsync(botA, baseTime, 1, null);
        }

        var expected = new[] { (outbox1, msg1), (outbox2, msg2) }
            .OrderBy(item => item.Item1)
            .ToArray();
        var first = Assert.Single(page1);
        Assert.Equal(expected[0].Item1, first.QueueId);
        Assert.Equal(expected[0].Item2, first.WorkId);

        IReadOnlyList<TelegramDispatchCandidate> page2;
        await using (var scope = provider.CreateAsyncScope())
        {
            var reader =
                scope.ServiceProvider.GetRequiredService<ITelegramDispatchCandidateReader>();
            var cursor = new TelegramDispatchCursor(first.CreatedAtUtc, first.QueueId);
            page2 = await reader.ReadReplyCandidatesAsync(botA, baseTime, 2, cursor);
        }

        var second = Assert.Single(page2);
        Assert.Equal(expected[1].Item1, second.QueueId);
        Assert.Equal(expected[1].Item2, second.WorkId);
    }

    private async Task<(Guid OutboxId, Guid MessageId)> SeedProcessedReplyOutboxAsync(
        string botKey,
        Guid ownerUserId,
        long telegramUserId,
        Guid conversationId,
        long telegramMessageId,
        string outboxStatus,
        DateTimeOffset createdAt,
        Guid? leaseToken = null,
        DateTimeOffset? leaseUntil = null,
        int attempts = 0,
        long? sentTelegramMessageId = null
    )
    {
        var inboxId = await SeedInboxAsync(
            botKey,
            telegramUserId,
            $"{{\"message_id\":{telegramMessageId},\"text\":\"/unknown\"}}",
            "Processed",
            createdAt,
            verifiedUserId: ownerUserId,
            attempts: 1
        );
        var messageId = await TelegramConversationPrivateTestSupport.SeedMessageAsync(
            this.fixture,
            ownerUserId,
            conversationId,
            inboxId,
            "User",
            "Text",
            "/unknown",
            botKey,
            telegramUserId,
            telegramMessageId,
            createdAt
        );
        var outboxId = Guid.NewGuid();
        var updatedAt =
            outboxStatus == "Claimed" && leaseUntil.HasValue
                ? leaseUntil.Value.AddSeconds(-1)
                : createdAt;
        await using var db = this.fixture.CreateRuntimeContext();
        db.Set<TelegramReplyOutboxRow>()
            .Add(
                new TelegramReplyOutboxRow
                {
                    Id = outboxId,
                    UserId = ownerUserId,
                    MessageId = messageId,
                    PlainText = "Ответ",
                    Status = outboxStatus,
                    Attempts = attempts,
                    LeaseToken = leaseToken,
                    LeaseUntil = leaseUntil,
                    SentTelegramMessageId = sentTelegramMessageId,
                    CreatedAt = createdAt,
                    UpdatedAt = updatedAt,
                    ConcurrencyVersion = 1L,
                }
            );
        await db.SaveChangesAsync();
        return (outboxId, messageId);
    }

    [Fact]
    public async Task Composed_private_update_receiver_to_dispatch_pass_handles_retry_duplicate_and_persists_single_assistant_sent_reply()
    {
        var clock = new AdjustableTimeProvider(baseTime);
        var botKey = TelegramInboxTestHarness.UniqueBotKey("disp-e2e");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            baseTime
        );

        var attempts = 0;
        var sentRequests = new List<TelegramPlainTextSendRequest>();
        var fakeSender = new DelegateSender(
            (req, _) =>
            {
                sentRequests.Add(req);
                attempts++;
                return Task.FromResult(
                    attempts == 1
                        ? new TelegramPlainTextSendResult(
                            TelegramPlainTextSendStatus.RetryableNotSent,
                            null
                        )
                        : new TelegramPlainTextSendResult(
                            TelegramPlainTextSendStatus.Sent,
                            880_001L
                        )
                );
            }
        );

        await using var provider = BuildDispatchProvider(clock, fakeSender);
        var receiver = provider.GetRequiredService<TelegramPrivateTextUpdateReceiver>();
        var runner = provider.GetRequiredService<TelegramDispatchPassRunner>();

        var update1 = BuildPrivateUpdateJson(
            TelegramInboxTestHarness.NextUpdateId(),
            501L,
            sender.TelegramUserId,
            "/unknown"
        );
        var updateDup = BuildPrivateUpdateJson(
            TelegramInboxTestHarness.NextUpdateId(),
            501L,
            sender.TelegramUserId,
            "/unknown"
        );
        var ordinaryUpdate = BuildPrivateUpdateJson(
            TelegramInboxTestHarness.NextUpdateId(),
            502L,
            sender.TelegramUserId,
            "not a command"
        );

        var r1 = await receiver.TryReceiveAsync(botKey, update1);
        var rDup = await receiver.TryReceiveAsync(botKey, updateDup);
        var rOrd = await receiver.TryReceiveAsync(botKey, ordinaryUpdate);
        Assert.NotNull(r1);
        Assert.NotNull(rDup);
        Assert.NotNull(rOrd);

        clock.Set(clock.GetUtcNow().AddSeconds(1));
        var pass1 = await runner.RunPassAsync(
            new TelegramDispatchPassRequest(
                botKey,
                InboxBatchSize: 10,
                ReplyBatchSize: 10,
                TimeSpan.FromMinutes(2),
                TimeSpan.FromMinutes(2)
            )
        );
        Assert.Equal(2, pass1.Inbox.Discovered);
        Assert.Equal(2, pass1.Inbox.Staged);
        Assert.Equal(1, pass1.Reply.Discovered);
        Assert.Equal(1, pass1.Reply.ReleasedForRetry);

        clock.Set(clock.GetUtcNow().AddSeconds(1));
        var pass2 = await runner.RunPassAsync(
            new TelegramDispatchPassRequest(
                botKey,
                InboxBatchSize: 10,
                ReplyBatchSize: 10,
                TimeSpan.FromMinutes(2),
                TimeSpan.FromMinutes(2),
                pass1.NextInboxCursor,
                pass1.NextReplyCursor
            )
        );
        Assert.Equal(0, pass2.Inbox.Discovered);
        Assert.Equal(1, pass2.Reply.Discovered);
        Assert.Equal(1, pass2.Reply.Sent);
        Assert.Equal(2, sentRequests.Count);
        Assert.Equal(sentRequests[0].PlainText, sentRequests[1].PlainText);

        var messages = await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
            this.fixture,
            botKey
        );
        var userMessages = messages.Where(m => m.Role == "User").ToArray();
        var assistantMessages = messages.Where(m => m.Role == "Assistant").ToArray();
        Assert.Single(userMessages);
        var assistant = Assert.Single(assistantMessages);
        Assert.Equal(sentRequests[1].PlainText, assistant.Text);

        var ordinaryInbox = await TelegramInboxTestHarness.ReloadInboxAsNoTrackingAsync(
            this.fixture,
            rOrd.InboxId
        );
        Assert.Equal("Received", ordinaryInbox.Status);

        await using var db = this.fixture.CreateRuntimeContext();
        var outbox = await db.Set<TelegramReplyOutboxRow>()
            .AsNoTracking()
            .SingleAsync(o => o.MessageId == userMessages[0].Id);
        Assert.Equal("Sent", outbox.Status);
        Assert.Equal(880_001L, outbox.SentTelegramMessageId);
        Assert.Equal(2, outbox.Attempts);
    }

    [Fact]
    public async Task Ordinary_candidate_reader_filters_slash_blank_unicode_whitespace_bot_leases_terminal_states_and_paginates_tied_timestamps()
    {
        var clock = new AdjustableTimeProvider(baseTime);
        var botA = TelegramInboxTestHarness.UniqueBotKey("disp-ord-a");
        var botB = TelegramInboxTestHarness.UniqueBotKey("disp-ord-b");
        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            baseTime
        );

        var tiedAt = baseTime.AddSeconds(-60);
        var ordinary1 = await SeedInboxAsync(
            botA,
            sender.TelegramUserId,
            "{\"message_id\":201,\"text\":\"hello world\"}",
            "Received",
            tiedAt
        );
        var ordinaryUnicode = await SeedInboxAsync(
            botA,
            sender.TelegramUserId,
            "{\"message_id\":202,\"text\":\"\\u00A0\\u2003\\u0085hello /status\\u202F\"}",
            "Received",
            tiedAt
        );
        var expiredClaim = await SeedInboxAsync(
            botA,
            sender.TelegramUserId,
            "{\"message_id\":203,\"text\":\"expired ordinary\"}",
            "Claimed",
            baseTime.AddSeconds(-50),
            leaseOwner: Guid.NewGuid(),
            leaseUntil: baseTime.AddSeconds(-1),
            attempts: 1
        );

        // Slash rows (must be excluded from ordinary, included in slash).
        var slash1 = await SeedInboxAsync(
            botA,
            sender.TelegramUserId,
            "{\"message_id\":204,\"text\":\"/status\"}",
            "Received",
            tiedAt
        );
        var slashUnicode = await SeedInboxAsync(
            botA,
            sender.TelegramUserId,
            "{\"message_id\":205,\"text\":\"\\u00A0\\u2003\\u0085/timers\"}",
            "Received",
            tiedAt
        );

        // Excluded rows: blank, all Unicode whitespace, non-string/null/missing text, live lease, terminal, other bot.
        await SeedInboxAsync(
            botA,
            sender.TelegramUserId,
            "{\"message_id\":206,\"text\":\"\"}",
            "Received",
            tiedAt
        );
        await SeedInboxAsync(
            botA,
            sender.TelegramUserId,
            "{\"message_id\":207,\"text\":\"\\u0009\\u000A\\u00A0\\u2003\\u3000\"}",
            "Received",
            tiedAt
        );
        await SeedInboxAsync(
            botA,
            sender.TelegramUserId,
            "{\"message_id\":208,\"text\":42}",
            "Received",
            tiedAt
        );
        await SeedInboxAsync(
            botA,
            sender.TelegramUserId,
            "{\"message_id\":209,\"text\":null}",
            "Received",
            tiedAt
        );
        await SeedInboxAsync(
            botA,
            sender.TelegramUserId,
            "{\"message_id\":210}",
            "Received",
            tiedAt
        );
        await SeedInboxAsync(
            botA,
            sender.TelegramUserId,
            "{\"message_id\":211,\"text\":\"live lease\"}",
            "Claimed",
            tiedAt,
            leaseOwner: Guid.NewGuid(),
            leaseUntil: baseTime.AddMinutes(2),
            attempts: 1
        );
        await SeedInboxAsync(
            botA,
            sender.TelegramUserId,
            "{\"message_id\":212,\"text\":\"processed\"}",
            "Processed",
            tiedAt,
            verifiedUserId: sender.UserId,
            attempts: 1
        );
        await SeedInboxAsync(
            botA,
            sender.TelegramUserId,
            "{\"message_id\":213,\"text\":\"failed\"}",
            "Failed",
            tiedAt
        );
        await SeedInboxAsync(
            botB,
            sender.TelegramUserId,
            "{\"message_id\":214,\"text\":\"wrong bot\"}",
            "Received",
            tiedAt
        );

        await using var provider = BuildOrdinaryRuntimeProvider(
            clock,
            botToken: $"{TelegramInboxTestHarness.NextSenderId()}:synthetic_ord_filter-01",
            webhookSecret: "Pg_Ord_Filter_Secret-01",
            new DelegateSender(
                (_, _) =>
                    Task.FromResult(
                        new TelegramPlainTextSendResult(TelegramPlainTextSendStatus.Sent, 1L)
                    )
            ),
            new DelegateDiscoveryModel(_ => throw new InvalidOperationException("unused")),
            new DelegateTurnModel((_, _) => throw new InvalidOperationException("unused"))
        );

        IReadOnlyList<TelegramDispatchCandidate> page1;
        await using (var scope = provider.CreateAsyncScope())
        {
            var reader =
                scope.ServiceProvider.GetRequiredService<ITelegramOrdinaryTextCandidateReader>();
            page1 = await reader.ReadOrdinaryInboxCandidatesAsync(botA, baseTime, 2, null);
        }

        Assert.Equal(2, page1.Count);
        var expectedTied = new[] { ordinary1, ordinaryUnicode }.OrderBy(id => id).ToArray();
        Assert.Equal(expectedTied, page1.Select(c => c.WorkId).ToArray());
        Assert.All(page1, c => Assert.Equal(c.QueueId, c.WorkId));

        IReadOnlyList<TelegramDispatchCandidate> page2;
        await using (var scope = provider.CreateAsyncScope())
        {
            var reader =
                scope.ServiceProvider.GetRequiredService<ITelegramOrdinaryTextCandidateReader>();
            var cursor = new TelegramDispatchCursor(page1[^1].CreatedAtUtc, page1[^1].QueueId);
            page2 = await reader.ReadOrdinaryInboxCandidatesAsync(botA, baseTime, 2, cursor);
        }

        var single = Assert.Single(page2);
        Assert.Equal(expiredClaim, single.WorkId);
        Assert.Equal(expiredClaim, single.QueueId);

        // Existing slash lane remains completely disjoint and unchanged.
        IReadOnlyList<TelegramDispatchCandidate> slashRows;
        await using (var scope = provider.CreateAsyncScope())
        {
            var slashReader =
                scope.ServiceProvider.GetRequiredService<ITelegramDispatchCandidateReader>();
            slashRows = await slashReader.ReadInboxCandidatesAsync(botA, baseTime, 10, null);
        }

        Assert.Equal(
            new[] { slash1, slashUnicode }.OrderBy(id => id).ToArray(),
            slashRows.Select(c => c.WorkId).ToArray()
        );
    }

    [Fact]
    public async Task Composed_ordinary_text_runtime_stages_metered_reply_delivers_single_assistant_and_does_not_duplicate_usage_on_webhook_replay()
    {
        var clock = new AdjustableTimeProvider(baseTime);
        var botId = TelegramInboxTestHarness.NextSenderId();
        var botToken = $"{botId}:synthetic_pg_ordinary_token-01";
        var botKey = $"telegram:{botId}";
        const string webhookSecret = "Pg_Ord_E2E_Secret-01_Az9";

        var sender = await TelegramInboxTestHarness.SeedSenderAsync(
            this.fixture,
            TelegramInboxTestHarness.NextSenderId(),
            baseTime
        );

        var discoveryCalls = 0;
        var turnCalls = 0;
        var sentRequests = new List<TelegramPlainTextSendRequest>();

        await using var provider = BuildOrdinaryRuntimeProvider(
            clock,
            botToken,
            webhookSecret,
            new DelegateSender(
                (req, _) =>
                {
                    sentRequests.Add(req);
                    return Task.FromResult(
                        new TelegramPlainTextSendResult(TelegramPlainTextSendStatus.Sent, 990_001L)
                    );
                }
            ),
            new DelegateDiscoveryModel(_ =>
            {
                discoveryCalls++;
                return Task.FromResult(
                    new InventoryDomainDiscoveryResult(
                        SelectedDomain: "inventory",
                        FinalText: null,
                        Usage: new InventoryTokenUsage(30, 10, InventoryTokenUsageKind.Actual)
                    )
                );
            }),
            new DelegateTurnModel(
                (_, _) =>
                {
                    turnCalls++;
                    return Task.FromResult(
                        new InventoryTurnModelStepResult(
                            Proposal: null,
                            FinalText: "На складе достаточно солода.",
                            Usage: new InventoryTokenUsage(50, 15, InventoryTokenUsageKind.Actual)
                        )
                    );
                }
            )
        );

        var slashRuntime = provider.GetRequiredService<ITelegramRuntime>();
        var ordinaryRuntime = provider.GetRequiredService<ITelegramOrdinaryTextRuntime>();

        var originalJson = BuildPrivateUpdateJson(
            TelegramInboxTestHarness.NextUpdateId(),
            601L,
            sender.TelegramUserId,
            "Сколько солода осталось?"
        );
        var replayJson = BuildPrivateUpdateJson(
            TelegramInboxTestHarness.NextUpdateId(),
            601L,
            sender.TelegramUserId,
            "Сколько солода осталось?"
        );

        using (var s1 = new MemoryStream(originalJson.ToArray()))
        {
            Assert.Equal(
                TelegramRuntimeReceiveOutcome.Stored,
                await slashRuntime.ReceiveAsync(webhookSecret, s1)
            );
        }

        using (var s2 = new MemoryStream(replayJson.ToArray()))
        {
            Assert.Equal(
                TelegramRuntimeReceiveOutcome.Stored,
                await slashRuntime.ReceiveAsync(webhookSecret, s2)
            );
        }

        // Slash/reply runtime ignores ordinary private text before ordinary runtime runs.
        clock.Set(clock.GetUtcNow().AddSeconds(1));
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Healthy,
            await slashRuntime.DispatchOnceAsync()
        );
        Assert.Empty(sentRequests);
        Assert.Equal(0, discoveryCalls);
        Assert.Equal(0, turnCalls);

        // Ordinary runtime processes original update (1 per call) then duplicate replay.
        clock.Set(clock.GetUtcNow().AddSeconds(1));
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Healthy,
            await ordinaryRuntime.DispatchOnceAsync()
        );
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Healthy,
            await ordinaryRuntime.DispatchOnceAsync()
        );
        Assert.Empty(sentRequests);
        Assert.Equal(1, discoveryCalls);
        Assert.Equal(1, turnCalls);

        // Reply lane delivers the single staged reply via fake successful send.
        clock.Set(clock.GetUtcNow().AddSeconds(1));
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Healthy,
            await slashRuntime.DispatchOnceAsync()
        );
        var sent = Assert.Single(sentRequests);
        Assert.Equal("На складе достаточно солода.", sent.PlainText);

        var messages = await TelegramConversationPrivateTestSupport.LoadMessagesByBotAsync(
            this.fixture,
            botKey
        );
        Assert.Single(messages, m => m.Role == "User");
        var assistant = Assert.Single(messages, m => m.Role == "Assistant");
        Assert.Equal("На складе достаточно солода.", assistant.Text);

        await using var db = this.fixture.CreateRuntimeContext();
        var inboxRows = await db.Set<TelegramInboxRow>()
            .AsNoTracking()
            .Where(i => i.BotKey == botKey)
            .ToListAsync();
        Assert.Equal(2, inboxRows.Count);
        Assert.All(inboxRows, r => Assert.Equal("Processed", r.Status));

        var reservations = await db.Set<AiQuotaReservationRow>()
            .AsNoTracking()
            .Where(q => q.UserId == sender.UserId!.Value)
            .ToListAsync();
        Assert.Equal(2, reservations.Count);
        Assert.Equal(105L, reservations.Sum(q => q.ChargedUnits ?? 0L));
    }

    private static ReadOnlyMemory<byte> BuildPrivateUpdateJson(
        long updateId,
        long messageId,
        long userId,
        string text
    )
    {
        var json = JsonSerializer.Serialize(
            new
            {
                update_id = updateId,
                message = new
                {
                    message_id = messageId,
                    chat = new { id = userId, type = "private" },
                    from = new { id = userId, is_bot = false },
                    text,
                },
            }
        );
        return Encoding.UTF8.GetBytes(json);
    }

    private async Task<Guid> SeedInboxAsync(
        string botKey,
        long telegramUserId,
        string rawUpdateJson,
        string status,
        DateTimeOffset createdAt,
        Guid? verifiedUserId = null,
        Guid? leaseOwner = null,
        DateTimeOffset? leaseUntil = null,
        int attempts = 0
    )
    {
        var inboxId = Guid.NewGuid();
        using var payload = JsonDocument.Parse(rawUpdateJson);
        await using var db = this.fixture.CreateRuntimeContext();
        db.Set<TelegramInboxRow>()
            .Add(
                new TelegramInboxRow
                {
                    Id = inboxId,
                    BotKey = botKey,
                    UpdateId = TelegramInboxTestHarness.NextUpdateId(),
                    TelegramUserId = telegramUserId,
                    VerifiedUserId = verifiedUserId,
                    ChatId = telegramUserId,
                    Status = status,
                    RawUpdate = payload,
                    LeaseOwner = leaseOwner,
                    LeaseUntil = leaseUntil,
                    Attempts = attempts,
                    ErrorCode = null,
                    CreatedAt = createdAt,
                    UpdatedAt = createdAt,
                    ConcurrencyVersion = 1L,
                }
            );
        await db.SaveChangesAsync();
        return inboxId;
    }

    private ServiceProvider BuildDispatchProvider(
        TimeProvider clock,
        ITelegramPlainTextSender sender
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
        services.AddScoped(sp => new BrewBotDbContext(
            options,
            sp.GetRequiredService<TimeProvider>()
        ));
        services.AddTelegramSlashReads();
        services.AddSingleton(sender);
        services.AddTelegramDispatch();
        return services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
    }

    private ServiceProvider BuildOrdinaryRuntimeProvider(
        TimeProvider clock,
        string botToken,
        string webhookSecret,
        ITelegramPlainTextSender sender,
        IInventoryDomainDiscoveryModel discoveryModel,
        IInventoryTextTurnModel turnModel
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
        services.AddScoped(sp => new BrewBotDbContext(
            options,
            sp.GetRequiredService<TimeProvider>()
        ));
        services.AddSingleton(discoveryModel);
        services.AddSingleton(turnModel);
        services.AddTelegramRuntime(
            botToken,
            webhookSecret,
            new TelegramOrdinaryTextSettings(
                maxModelSteps: 4,
                maxToolCalls: 2,
                turnTokenBudget: 1000,
                dailyTokenLimit: 2500
            )
        );
        services.Replace(ServiceDescriptor.Singleton(sender));
        return services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
    }

    private sealed class DelegateDiscoveryModel(
        Func<InventoryDomainDiscoveryRequest, Task<InventoryDomainDiscoveryResult>> handler
    ) : IInventoryDomainDiscoveryModel
    {
        public Task<InventoryDomainDiscoveryResult> SelectDomainAsync(
            InventoryDomainDiscoveryRequest request,
            CancellationToken cancellationToken = default
        ) => handler(request);
    }

    private sealed class DelegateTurnModel(
        Func<
            InventoryTurnModelRequest,
            CancellationToken,
            Task<InventoryTurnModelStepResult>
        > handler
    ) : IInventoryTextTurnModel
    {
        public Task<InventoryTurnModelStepResult> StepAsync(
            InventoryTurnModelRequest request,
            CancellationToken cancellationToken = default
        ) => handler(request, cancellationToken);
    }

    private sealed class AdjustableTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        private long utcTicks = initialUtcNow.UtcTicks;

        public void Set(DateTimeOffset value) =>
            Interlocked.Exchange(ref this.utcTicks, value.UtcTicks);

        public override DateTimeOffset GetUtcNow() =>
            new(Interlocked.Read(ref this.utcTicks), TimeSpan.Zero);
    }

    private sealed class DelegateSender(
        Func<
            TelegramPlainTextSendRequest,
            CancellationToken,
            Task<TelegramPlainTextSendResult>
        > handler
    ) : ITelegramPlainTextSender
    {
        public Task<TelegramPlainTextSendResult> SendPlainTextAsync(
            TelegramPlainTextSendRequest request,
            CancellationToken cancellationToken = default
        ) => handler(request, cancellationToken);
    }
}
