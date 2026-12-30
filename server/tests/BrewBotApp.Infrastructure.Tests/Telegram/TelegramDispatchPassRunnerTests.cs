using System.Reflection;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Communication.BrewDay;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Infrastructure.Telegram;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BrewBotApp.Infrastructure.Tests.Telegram;

public sealed class TelegramDispatchPassRunnerTests
{
    private const string botKey = "brew-dispatch-bot";
    private const long senderUserId = 770123L;
    private const long telegramMessageId = 99001L;
    private const string unusedConnectionString =
        "Host=localhost;Database=unused_dispatch_test;Username=unused";

    private static readonly Guid userA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid identityA = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid conversationId = Guid.Parse(
        "33333333-3333-3333-3333-333333333333"
    );
    private static readonly Guid inbox1 = Guid.Parse("44444444-4444-4444-4444-444444444401");
    private static readonly Guid inbox2 = Guid.Parse("44444444-4444-4444-4444-444444444402");
    private static readonly Guid inbox3 = Guid.Parse("44444444-4444-4444-4444-444444444403");
    private static readonly Guid outbox1 = Guid.Parse("55555555-5555-5555-5555-555555555501");
    private static readonly Guid outbox2 = Guid.Parse("55555555-5555-5555-5555-555555555502");
    private static readonly Guid outbox3 = Guid.Parse("55555555-5555-5555-5555-555555555503");
    private static readonly Guid msg1 = Guid.Parse("66666666-6666-6666-6666-666666666601");
    private static readonly Guid msg2 = Guid.Parse("66666666-6666-6666-6666-666666666602");
    private static readonly Guid msg3 = Guid.Parse("66666666-6666-6666-6666-666666666603");
    private static readonly DateTimeOffset baseUtc = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan leaseDuration = TimeSpan.FromSeconds(30);

    [Fact]
    public void Contracts_are_internal_and_expose_only_bounded_metadata()
    {
        Assert.False(typeof(ITelegramDispatchCandidateReader).IsPublic);
        Assert.False(typeof(TelegramDispatchCandidate).IsPublic);
        Assert.False(typeof(TelegramDispatchCursor).IsPublic);
        Assert.False(typeof(TelegramDispatchPassRequest).IsPublic);
        Assert.False(typeof(TelegramDispatchInboxCounts).IsPublic);
        Assert.False(typeof(TelegramDispatchReplyCounts).IsPublic);
        Assert.False(typeof(TelegramDispatchPassResult).IsPublic);
        Assert.False(typeof(TelegramDispatchPassRunner).IsPublic);
        Assert.False(typeof(TelegramDispatchServiceCollectionExtensions).IsPublic);
        Assert.False(typeof(TelegramDispatchCandidateReader).IsPublic);

        var candidateProps = typeof(TelegramDispatchCandidate)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => p.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(["CreatedAtUtc", "QueueId", "WorkId"], candidateProps);
    }

    [Fact]
    public void DotNetWhitespaceChars_matches_all_bmp_char_IsWhiteSpace_codepoints()
    {
        var expected = new string(
            Enumerable
                .Range(0, char.MaxValue + 1)
                .Select(i => (char)i)
                .Where(char.IsWhiteSpace)
                .ToArray()
        );
        Assert.Equal(TelegramDispatchCandidateReader.DotNetWhitespaceChars, expected);
        Assert.Equal(25, TelegramDispatchCandidateReader.DotNetWhitespaceChars.Length);
    }

    [Fact]
    public async Task RunPassAsync_validates_inputs_and_cancellation_before_discovery()
    {
        var harness = new DispatchHarness(baseUtc);
        var runner = harness.CreateRunner();

        await Assert.ThrowsAsync<ArgumentNullException>(() => runner.RunPassAsync(null!));

        foreach (var badBot in new string[] { "", "   ", " bot", "bot ", "bot\0x" })
        {
            await Assert.ThrowsAsync<ArgumentException>(() =>
                runner.RunPassAsync(CreateRequest(botKey: badBot))
            );
        }

        foreach (var badSize in new[] { -1, 0, 33, 100 })
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                runner.RunPassAsync(CreateRequest(inboxBatchSize: badSize))
            );
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                runner.RunPassAsync(CreateRequest(replyBatchSize: badSize))
            );
        }

        foreach (
            var badLease in new[]
            {
                TimeSpan.Zero,
                TimeSpan.FromTicks(9),
                TimeSpan.FromSeconds(-1),
                TimeSpan.MaxValue,
            }
        )
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                runner.RunPassAsync(CreateRequest(inboxLease: badLease))
            );
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                runner.RunPassAsync(CreateRequest(replyLease: badLease))
            );
        }

        await Assert.ThrowsAsync<ArgumentException>(() =>
            runner.RunPassAsync(
                CreateRequest(inboxAfter: new TelegramDispatchCursor(baseUtc, Guid.Empty))
            )
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            runner.RunPassAsync(
                CreateRequest(
                    replyAfter: new TelegramDispatchCursor(
                        new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.FromHours(1)),
                        outbox1
                    )
                )
            )
        );

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            runner.RunPassAsync(CreateRequest(), cts.Token)
        );

        Assert.Equal(0, harness.InboxDiscoveryCalls);
        Assert.Equal(0, harness.ReplyDiscoveryCalls);
        Assert.Empty(harness.Events);
    }

    [Fact]
    public async Task RunPassAsync_runs_inbox_then_reply_with_fresh_cutoff_disposes_discovery_scopes_and_passes_message_id()
    {
        var harness = new DispatchHarness(baseUtc);
        var inboxCandidate = new TelegramDispatchCandidate(inbox1, inbox1, baseUtc.AddSeconds(-10));
        harness.OnReadInbox = (_, cutoff, limit, after, _) =>
        {
            Assert.Equal(baseUtc, cutoff);
            Assert.Equal(2, limit);
            Assert.Null(after);
            harness.Clock.Advance(TimeSpan.FromSeconds(5));
            return Task.FromResult<IReadOnlyList<TelegramDispatchCandidate>>([inboxCandidate]);
        };
        harness.OnReadReply = (_, cutoff, limit, after, _) =>
        {
            Assert.Equal(baseUtc.AddSeconds(5), cutoff);
            Assert.Equal(3, limit);
            Assert.Null(after);
            return Task.FromResult<IReadOnlyList<TelegramDispatchCandidate>>([
                new TelegramDispatchCandidate(outbox1, msg1, baseUtc.AddSeconds(5)),
            ]);
        };
        harness.InboxClaimResult[inbox1] = true;
        harness.ReplyOutcomeByMessage[msg1] = TelegramReplyDeliveryOutcome.Sent;

        var result = await harness
            .CreateRunner()
            .RunPassAsync(CreateRequest(inboxBatchSize: 2, replyBatchSize: 3));

        Assert.Equal(1, result.Inbox.Discovered);
        Assert.Equal(1, result.Inbox.Staged);
        Assert.Equal(0, result.Inbox.Unavailable);
        Assert.Equal(0, result.Inbox.Failed);
        Assert.Equal(0, result.Inbox.SkippedDuplicates);
        Assert.False(result.Inbox.DiscoveryFailed);
        Assert.Null(result.NextInboxCursor);

        Assert.Equal(1, result.Reply.Discovered);
        Assert.Equal(1, result.Reply.Sent);
        Assert.Equal(0, result.Reply.Unavailable);
        Assert.Equal(0, result.Reply.Failed);
        Assert.Equal(0, result.Reply.SkippedDuplicates);
        Assert.False(result.Reply.DiscoveryFailed);
        Assert.Null(result.NextReplyCursor);

        Assert.Equal([msg1], harness.DeliveredMessageIds);
        Assert.DoesNotContain(outbox1, harness.DeliveredMessageIds);

        var routerCall = Assert.Single(harness.RouterCalls);
        Assert.Null(routerCall.Target);
        Assert.True(routerCall.InventoryGroupEnabled);

        var inboxDiscoverDispose = harness.Events.IndexOf("dispose:reader:inbox");
        var inboxClaimStart = harness.Events.IndexOf($"inbox:claim:{inbox1}");
        var replyDiscoverDispose = harness.Events.IndexOf("dispose:reader:reply");
        var replyClaimStart = harness.Events.IndexOf($"reply:claim:{msg1}");
        Assert.True(inboxDiscoverDispose >= 0 && inboxClaimStart > inboxDiscoverDispose);
        Assert.True(
            replyDiscoverDispose > inboxClaimStart && replyClaimStart > replyDiscoverDispose
        );
    }

    [Fact]
    public async Task RunPassAsync_handles_independent_capacity_cursor_advance_and_short_page_wrap()
    {
        var harness = new DispatchHarness(baseUtc);
        var incomingInboxCursor = new TelegramDispatchCursor(baseUtc.AddSeconds(-30), inbox1);
        var incomingReplyCursor = new TelegramDispatchCursor(baseUtc.AddSeconds(-20), outbox1);

        var cInbox = new TelegramDispatchCandidate(inbox2, inbox2, baseUtc.AddSeconds(-5));
        var cReply = new TelegramDispatchCandidate(outbox2, msg2, baseUtc.AddSeconds(-4));
        harness.OnReadInbox = (_, _, limit, after, _) =>
        {
            Assert.Equal(1, limit);
            Assert.Equal(incomingInboxCursor, after);
            return Task.FromResult<IReadOnlyList<TelegramDispatchCandidate>>([cInbox]);
        };
        harness.OnReadReply = (_, _, limit, after, _) =>
        {
            Assert.Equal(2, limit);
            Assert.Equal(incomingReplyCursor, after);
            return Task.FromResult<IReadOnlyList<TelegramDispatchCandidate>>([cReply]);
        };
        harness.InboxClaimResult[inbox2] = false;
        harness.ReplyOutcomeByMessage[msg2] = TelegramReplyDeliveryOutcome.Ambiguous;

        var result = await harness
            .CreateRunner()
            .RunPassAsync(
                CreateRequest(
                    inboxBatchSize: 1,
                    replyBatchSize: 2,
                    inboxAfter: incomingInboxCursor,
                    replyAfter: incomingReplyCursor
                )
            );

        Assert.Equal(
            new TelegramDispatchCursor(cInbox.CreatedAtUtc, cInbox.QueueId),
            result.NextInboxCursor
        );
        Assert.Null(result.NextReplyCursor);
        Assert.Equal(1, result.Inbox.Unavailable);
        Assert.Equal(1, result.Reply.Ambiguous);
    }

    [Fact]
    public async Task RunPassAsync_isolates_item_and_discovery_failures_deduplicates_work_and_bounds_excess_rows()
    {
        var harness = new DispatchHarness(baseUtc);
        harness.OnReadInbox = (_, _, _, _, _) =>
            throw new InvalidOperationException("simulated inbox discovery failure");
        harness.OnReadReply = (_, _, _, _, _) =>
            Task.FromResult<IReadOnlyList<TelegramDispatchCandidate>>([
                new TelegramDispatchCandidate(outbox1, msg1, baseUtc.AddSeconds(-3)),
                new TelegramDispatchCandidate(outbox2, msg1, baseUtc.AddSeconds(-2)),
                new TelegramDispatchCandidate(outbox3, msg3, baseUtc.AddSeconds(-1)),
            ]);
        harness.ReplyOutcomeByMessage[msg1] = TelegramReplyDeliveryOutcome.Suppressed;
        harness.ReplyThrowByMessage[msg3] = new InvalidOperationException("boom");

        var incomingInboxCursor = new TelegramDispatchCursor(baseUtc.AddSeconds(-50), inbox1);
        var result = await harness
            .CreateRunner()
            .RunPassAsync(
                CreateRequest(inboxBatchSize: 2, replyBatchSize: 2, inboxAfter: incomingInboxCursor)
            );

        Assert.True(result.Inbox.DiscoveryFailed);
        Assert.Equal(0, result.Inbox.Discovered);
        Assert.Equal(incomingInboxCursor, result.NextInboxCursor);

        Assert.False(result.Reply.DiscoveryFailed);
        Assert.Equal(2, result.Reply.Discovered);
        Assert.Equal(1, result.Reply.Suppressed);
        Assert.Equal(1, result.Reply.SkippedDuplicates);
        Assert.Equal(0, result.Reply.Failed);
        Assert.Equal(
            new TelegramDispatchCursor(baseUtc.AddSeconds(-2), outbox2),
            result.NextReplyCursor
        );
        Assert.Equal([msg1], harness.DeliveredMessageIds);
    }

    [Fact]
    public async Task RunPassAsync_tallies_all_reply_outcomes_and_continues_after_item_failures()
    {
        var harness = new DispatchHarness(baseUtc);
        var c1 = new TelegramDispatchCandidate(inbox1, inbox1, baseUtc.AddSeconds(-10));
        var c2 = new TelegramDispatchCandidate(inbox2, inbox2, baseUtc.AddSeconds(-9));
        var c3 = new TelegramDispatchCandidate(inbox3, inbox3, baseUtc.AddSeconds(-8));
        harness.OnReadInbox = (_, _, _, _, _) =>
            Task.FromResult<IReadOnlyList<TelegramDispatchCandidate>>([
                c1,
                new TelegramDispatchCandidate(Guid.Empty, inbox3, baseUtc.AddSeconds(-9)),
                c2,
                c3,
            ]);
        harness.InboxThrowById[inbox1] = new InvalidOperationException("inbox item boom");
        harness.InboxClaimResult[inbox2] = false;
        harness.InboxClaimResult[inbox3] = true;

        var m4 = Guid.Parse("66666666-6666-6666-6666-666666666604");
        var m5 = Guid.Parse("66666666-6666-6666-6666-666666666605");
        var m6 = Guid.Parse("66666666-6666-6666-6666-666666666606");
        harness.OnReadReply = (_, _, _, _, _) =>
            Task.FromResult<IReadOnlyList<TelegramDispatchCandidate>>([
                new TelegramDispatchCandidate(Guid.NewGuid(), msg1, baseUtc.AddSeconds(-6)),
                new TelegramDispatchCandidate(Guid.NewGuid(), msg2, baseUtc.AddSeconds(-5)),
                new TelegramDispatchCandidate(Guid.NewGuid(), msg3, baseUtc.AddSeconds(-4)),
                new TelegramDispatchCandidate(Guid.NewGuid(), m4, baseUtc.AddSeconds(-3)),
                new TelegramDispatchCandidate(Guid.NewGuid(), m5, baseUtc.AddSeconds(-2)),
                new TelegramDispatchCandidate(Guid.NewGuid(), m6, baseUtc.AddSeconds(-1)),
            ]);
        harness.ReplyOutcomeByMessage[msg1] = TelegramReplyDeliveryOutcome.Sent;
        harness.ReplyOutcomeByMessage[msg2] = TelegramReplyDeliveryOutcome.Suppressed;
        harness.ReplyOutcomeByMessage[msg3] = TelegramReplyDeliveryOutcome.ReleasedForRetry;
        harness.ReplyOutcomeByMessage[m4] = TelegramReplyDeliveryOutcome.Ambiguous;
        harness.ReplyOutcomeByMessage[m5] = TelegramReplyDeliveryOutcome.Unavailable;
        harness.ReplyThrowByMessage[m6] = new InvalidOperationException("delivery boom");

        var result = await harness
            .CreateRunner()
            .RunPassAsync(CreateRequest(inboxBatchSize: 4, replyBatchSize: 6));

        Assert.Equal(4, result.Inbox.Discovered);
        Assert.Equal(1, result.Inbox.Staged);
        Assert.Equal(1, result.Inbox.Unavailable);
        Assert.Equal(2, result.Inbox.Failed);
        Assert.Equal(
            new TelegramDispatchCursor(c3.CreatedAtUtc, c3.QueueId),
            result.NextInboxCursor
        );

        Assert.Equal(6, result.Reply.Discovered);
        Assert.Equal(1, result.Reply.Sent);
        Assert.Equal(1, result.Reply.Suppressed);
        Assert.Equal(1, result.Reply.ReleasedForRetry);
        Assert.Equal(1, result.Reply.Ambiguous);
        Assert.Equal(1, result.Reply.Unavailable);
        Assert.Equal(1, result.Reply.Failed);
        Assert.Equal(
            new TelegramDispatchCursor(baseUtc.AddSeconds(-1), result.NextReplyCursor!.QueueId),
            result.NextReplyCursor
        );
    }

    [Fact]
    public async Task RunPassAsync_preserves_reply_cursor_when_reply_discovery_fails()
    {
        var harness = new DispatchHarness(baseUtc);
        harness.OnReadInbox = (_, _, _, _, _) =>
            Task.FromResult<IReadOnlyList<TelegramDispatchCandidate>>([]);
        harness.OnReadReply = (_, _, _, _, _) =>
            throw new InvalidOperationException("simulated reply discovery failure");
        var incomingReplyCursor = new TelegramDispatchCursor(baseUtc.AddSeconds(-20), outbox2);

        var result = await harness
            .CreateRunner()
            .RunPassAsync(CreateRequest(replyAfter: incomingReplyCursor));

        Assert.False(result.Inbox.DiscoveryFailed);
        Assert.True(result.Reply.DiscoveryFailed);
        Assert.Equal(incomingReplyCursor, result.NextReplyCursor);
    }

    [Fact]
    public async Task RunPassAsync_propagates_cancellation_during_processing()
    {
        using var cts = new CancellationTokenSource();
        var harness = new DispatchHarness(baseUtc);
        harness.OnReadInbox = (_, _, _, _, _) =>
            Task.FromResult<IReadOnlyList<TelegramDispatchCandidate>>([
                new TelegramDispatchCandidate(inbox1, inbox1, baseUtc.AddSeconds(-2)),
                new TelegramDispatchCandidate(inbox2, inbox2, baseUtc.AddSeconds(-1)),
            ]);
        harness.InboxClaimAction = (id, _) =>
        {
            if (id == inbox1)
            {
                cts.Cancel();
                throw new OperationCanceledException(cts.Token);
            }
        };

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            harness.CreateRunner().RunPassAsync(CreateRequest(inboxBatchSize: 2), cts.Token)
        );
        Assert.Equal(0, harness.ReplyDiscoveryCalls);
    }

    [Fact]
    public async Task AddTelegramDispatch_requires_slash_scopes_and_non_scoped_sender_and_registers_no_real_transport_or_model()
    {
        Assert.Throws<ArgumentNullException>(() =>
            TelegramDispatchServiceCollectionExtensions.AddTelegramDispatch(null!)
        );

        var noSlash = new ServiceCollection();
        noSlash.AddSingleton<ITelegramPlainTextSender>(new FakeSender());
        Assert.Throws<InvalidOperationException>(() => noSlash.AddTelegramDispatch());

        var noSender = new ServiceCollection();
        noSender.AddSingleton<TimeProvider>(new MutableClock(baseUtc));
        noSender.AddBrewBotApplication();
        noSender.AddBrewBotPersistence(unusedConnectionString);
        noSender.AddTelegramSlashReads();
        Assert.Throws<InvalidOperationException>(() => noSender.AddTelegramDispatch());

        var scopedSender = new ServiceCollection();
        scopedSender.AddSingleton<TimeProvider>(new MutableClock(baseUtc));
        scopedSender.AddBrewBotApplication();
        scopedSender.AddBrewBotPersistence(unusedConnectionString);
        scopedSender.AddTelegramSlashReads();
        scopedSender.AddScoped<ITelegramPlainTextSender, FakeSender>();
        Assert.Throws<InvalidOperationException>(() => scopedSender.AddTelegramDispatch());

        var valid = new ServiceCollection();
        valid.AddSingleton<TimeProvider>(new MutableClock(baseUtc));
        valid.AddBrewBotApplication();
        valid.AddBrewBotPersistence(unusedConnectionString);
        valid.AddTelegramSlashReads();
        valid.AddSingleton<ITelegramPlainTextSender>(new FakeSender());
        valid.AddTelegramDispatch();
        valid.AddTelegramDispatch();

        Assert.DoesNotContain(valid, d => d.ImplementationType == typeof(TelegramPlainTextSender));
        Assert.DoesNotContain(valid, d => d.ServiceType == typeof(IInventoryTextTurnModel));
        Assert.DoesNotContain(
            valid,
            d =>
                d.ServiceType.FullName?.Contains("IHostedService", StringComparison.Ordinal) == true
        );

        await using var provider = valid.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        Assert.Same(
            provider.GetRequiredService<TelegramDispatchPassRunner>(),
            provider.GetRequiredService<TelegramDispatchPassRunner>()
        );
        Assert.Same(
            provider.GetRequiredService<TelegramReplyDeliveryWorker>(),
            provider.GetRequiredService<TelegramReplyDeliveryWorker>()
        );

        await using var scope1 = provider.CreateAsyncScope();
        await using var scope2 = provider.CreateAsyncScope();
        var reader1 = scope1.ServiceProvider.GetRequiredService<ITelegramDispatchCandidateReader>();
        var reader2 = scope2.ServiceProvider.GetRequiredService<ITelegramDispatchCandidateReader>();
        Assert.IsType<TelegramDispatchCandidateReader>(reader1);
        Assert.NotSame(reader1, reader2);
    }

    private static TelegramDispatchPassRequest CreateRequest(
        string botKey = botKey,
        int inboxBatchSize = 2,
        int replyBatchSize = 2,
        TimeSpan? inboxLease = null,
        TimeSpan? replyLease = null,
        TelegramDispatchCursor? inboxAfter = null,
        TelegramDispatchCursor? replyAfter = null
    ) =>
        new(
            botKey,
            inboxBatchSize,
            replyBatchSize,
            inboxLease ?? leaseDuration,
            replyLease ?? leaseDuration,
            inboxAfter,
            replyAfter
        );

    private sealed record RouterCall(BrewDayReadTarget? Target, bool InventoryGroupEnabled);

    private sealed class MutableClock(DateTimeOffset nowUtc) : TimeProvider
    {
        private DateTimeOffset current = nowUtc;

        public void Advance(TimeSpan by) => this.current = this.current.Add(by);

        public override DateTimeOffset GetUtcNow() => this.current;
    }

    private sealed class FakeSender : ITelegramPlainTextSender
    {
        public Func<
            TelegramPlainTextSendRequest,
            CancellationToken,
            Task<TelegramPlainTextSendResult>
        >? Handler { get; set; }

        public Task<TelegramPlainTextSendResult> SendPlainTextAsync(
            TelegramPlainTextSendRequest request,
            CancellationToken cancellationToken = default
        ) =>
            this.Handler is not null
                ? this.Handler(request, cancellationToken)
                : Task.FromResult(
                    new TelegramPlainTextSendResult(TelegramPlainTextSendStatus.Sent, 1001L)
                );
    }

    private sealed class DispatchHarness
    {
        public DispatchHarness(DateTimeOffset initialUtc)
        {
            this.Clock = new MutableClock(initialUtc);
        }

        public MutableClock Clock { get; }
        public List<string> Events { get; } = [];
        public List<Guid> DeliveredMessageIds { get; } = [];
        public List<RouterCall> RouterCalls { get; } = [];
        public int InboxDiscoveryCalls { get; private set; }
        public int ReplyDiscoveryCalls { get; private set; }

        public Func<
            string,
            DateTimeOffset,
            int,
            TelegramDispatchCursor?,
            CancellationToken,
            Task<IReadOnlyList<TelegramDispatchCandidate>>
        >? OnReadInbox { get; set; }
        public Func<
            string,
            DateTimeOffset,
            int,
            TelegramDispatchCursor?,
            CancellationToken,
            Task<IReadOnlyList<TelegramDispatchCandidate>>
        >? OnReadReply { get; set; }
        public Dictionary<Guid, bool> InboxClaimResult { get; } = [];
        public Dictionary<Guid, Exception> InboxThrowById { get; } = [];
        public Action<Guid, CancellationToken>? InboxClaimAction { get; set; }
        public Dictionary<Guid, TelegramReplyDeliveryOutcome> ReplyOutcomeByMessage { get; } = [];
        public Dictionary<Guid, Exception> ReplyThrowByMessage { get; } = [];

        public TelegramDispatchPassRunner CreateRunner()
        {
            var scopeFactory = new RecordingScopeFactory(this);
            var slashExecutor = new TelegramSlashExecutor(scopeFactory);
            var slashProcessor = new TelegramPrivateSlashProcessor(scopeFactory, slashExecutor);
            var sender = new FakeSender
            {
                Handler = (request, ct) =>
                {
                    if (
                        this.ReplyOutcomeByMessage.TryGetValue(
                            this.FindMessageIdForInbox(request.CorrelationId),
                            out var outcome
                        )
                    )
                    {
                        return Task.FromResult(
                            outcome switch
                            {
                                TelegramReplyDeliveryOutcome.Sent =>
                                    new TelegramPlainTextSendResult(
                                        TelegramPlainTextSendStatus.Sent,
                                        50001L
                                    ),
                                TelegramReplyDeliveryOutcome.ReleasedForRetry =>
                                    new TelegramPlainTextSendResult(
                                        TelegramPlainTextSendStatus.RetryableNotSent,
                                        null
                                    ),
                                _ => new TelegramPlainTextSendResult(
                                    TelegramPlainTextSendStatus.Ambiguous,
                                    null
                                ),
                            }
                        );
                    }

                    return Task.FromResult(
                        new TelegramPlainTextSendResult(TelegramPlainTextSendStatus.Sent, 50001L)
                    );
                },
            };
            var deliveryWorker = new TelegramReplyDeliveryWorker(scopeFactory, sender, this.Clock);
            return new TelegramDispatchPassRunner(
                scopeFactory,
                slashProcessor,
                deliveryWorker,
                this.Clock
            );
        }

        private Guid FindMessageIdForInbox(Guid inboxCorrelationId)
        {
            return this.DeliveredMessageIds.LastOrDefault(Guid.Empty);
        }

        private sealed class RecordingScopeFactory(DispatchHarness harness) : IServiceScopeFactory
        {
            public IServiceScope CreateScope()
            {
                var provider = new RecordingServiceProvider(harness);
                return new RecordingScope(provider, harness);
            }
        }

        private sealed class RecordingScope(
            RecordingServiceProvider provider,
            DispatchHarness harness
        ) : IServiceScope, IAsyncDisposable
        {
            public IServiceProvider ServiceProvider => provider;

            public void Dispose()
            {
                foreach (var tag in provider.ResolvedTags)
                {
                    harness.Events.Add($"dispose:{tag}");
                }
            }

            public ValueTask DisposeAsync()
            {
                this.Dispose();
                return ValueTask.CompletedTask;
            }
        }

        private sealed class RecordingServiceProvider(DispatchHarness harness) : IServiceProvider
        {
            public List<string> ResolvedTags { get; } = [];

            public object? GetService(Type serviceType)
            {
                if (serviceType == typeof(ITelegramDispatchCandidateReader))
                {
                    return new FakeCandidateReader(harness, this.ResolvedTags);
                }

                if (serviceType == typeof(ITelegramInboxClaimRepository))
                {
                    return new FakeClaimRepository(harness);
                }

                if (serviceType == typeof(ITelegramInboxBindRepository))
                {
                    return new FakeBindRepository();
                }

                if (serviceType == typeof(ITelegramConversationAppendRepository))
                {
                    return new FakeAppendRepository();
                }

                if (serviceType == typeof(ITelegramSlashReplyStagingStore))
                {
                    return new FakeStagingStore();
                }

                if (serviceType == typeof(ITelegramInboxBoundReader))
                {
                    return new FakeBoundReader();
                }

                if (serviceType == typeof(TelegramSlashReadActorContext))
                {
                    return new TelegramSlashReadActorContext();
                }

                if (serviceType == typeof(ITelegramSlashDispatcher))
                {
                    return new FakeDispatcher(harness);
                }

                if (serviceType == typeof(ITelegramReplyDeliveryStore))
                {
                    return new FakeDeliveryStore(harness);
                }

                return null;
            }
        }

        private sealed class FakeCandidateReader(DispatchHarness harness, List<string> tags)
            : ITelegramDispatchCandidateReader
        {
            public Task<IReadOnlyList<TelegramDispatchCandidate>> ReadInboxCandidatesAsync(
                string botKey,
                DateTimeOffset nowUtc,
                int limit,
                TelegramDispatchCursor? after,
                CancellationToken cancellationToken = default
            )
            {
                tags.Add("reader:inbox");
                harness.InboxDiscoveryCalls++;
                return harness.OnReadInbox is not null
                    ? harness.OnReadInbox(botKey, nowUtc, limit, after, cancellationToken)
                    : Task.FromResult<IReadOnlyList<TelegramDispatchCandidate>>([]);
            }

            public Task<IReadOnlyList<TelegramDispatchCandidate>> ReadReplyCandidatesAsync(
                string botKey,
                DateTimeOffset nowUtc,
                int limit,
                TelegramDispatchCursor? after,
                CancellationToken cancellationToken = default
            )
            {
                tags.Add("reader:reply");
                harness.ReplyDiscoveryCalls++;
                return harness.OnReadReply is not null
                    ? harness.OnReadReply(botKey, nowUtc, limit, after, cancellationToken)
                    : Task.FromResult<IReadOnlyList<TelegramDispatchCandidate>>([]);
            }
        }

        private sealed class FakeClaimRepository(DispatchHarness harness)
            : ITelegramInboxClaimRepository
        {
            public Task<TelegramInboxLeaseFence?> TryClaimAsync(
                string botKey,
                Guid inboxId,
                TimeSpan leaseDuration,
                CancellationToken cancellationToken = default
            )
            {
                harness.Events.Add($"inbox:claim:{inboxId}");
                harness.InboxClaimAction?.Invoke(inboxId, cancellationToken);
                if (harness.InboxThrowById.TryGetValue(inboxId, out var ex))
                {
                    throw ex;
                }

                if (harness.InboxClaimResult.TryGetValue(inboxId, out var allowed) && allowed)
                {
                    return Task.FromResult<TelegramInboxLeaseFence?>(
                        new TelegramInboxLeaseFence(
                            inboxId,
                            Guid.NewGuid(),
                            2L,
                            harness.Clock.GetUtcNow().Add(leaseDuration)
                        )
                    );
                }

                return Task.FromResult<TelegramInboxLeaseFence?>(null);
            }
        }

        private sealed class FakeBindRepository : ITelegramInboxBindRepository
        {
            public Task<TelegramInboxBindReceipt?> TryBindAsync(
                string botKey,
                TelegramInboxLeaseFence claimFence,
                CancellationToken cancellationToken = default
            )
            {
                var refreshed = new TelegramInboxLeaseFence(
                    claimFence.InboxId,
                    claimFence.LeaseToken,
                    claimFence.ConcurrencyVersion + 1L,
                    claimFence.LeaseUntil
                );
                return Task.FromResult<TelegramInboxBindReceipt?>(
                    new TelegramInboxBindReceipt(refreshed, userA, identityA)
                );
            }
        }

        private sealed class FakeAppendRepository : ITelegramConversationAppendRepository
        {
            public Task<TelegramConversationAppendReceipt?> TryAppendAsync(
                string botKey,
                TelegramInboxBindReceipt receipt,
                Guid conversationId,
                CancellationToken cancellationToken = default
            ) =>
                Task.FromResult<TelegramConversationAppendReceipt?>(
                    new TelegramConversationAppendReceipt(
                        msg1,
                        conversationId,
                        TelegramConversationAppendDisposition.Inserted
                    )
                );

            public Task<TelegramConversationAppendReceipt?> TryAppendPrivateAsync(
                string botKey,
                TelegramInboxBindReceipt receipt,
                CancellationToken cancellationToken = default
            ) =>
                Task.FromResult<TelegramConversationAppendReceipt?>(
                    new TelegramConversationAppendReceipt(
                        msg1,
                        conversationId,
                        TelegramConversationAppendDisposition.Inserted
                    )
                );
        }

        private sealed class FakeBoundReader : ITelegramInboxBoundReader
        {
            public Task<TelegramInboxBoundMessage?> TryReadAsync(
                string botKey,
                TelegramInboxBindReceipt receipt,
                CancellationToken cancellationToken = default
            ) =>
                Task.FromResult<TelegramInboxBoundMessage?>(
                    new TelegramInboxBoundMessage(
                        new TelegramSlashMessage(
                            receipt.Fence.InboxId,
                            senderUserId,
                            senderUserId,
                            receipt.VerifiedOwnerUserId,
                            "/unknown"
                        )
                        {
                            VerifiedBotKey = botKey,
                        },
                        telegramMessageId
                    )
                );
        }

        private sealed class FakeDispatcher(DispatchHarness harness) : ITelegramSlashDispatcher
        {
            public Task<BrewDaySlashRouteResult?> DispatchAsync(
                TelegramSlashMessage message,
                BrewDayReadTarget? target,
                bool inventoryGroupEnabled,
                CancellationToken cancellationToken = default
            )
            {
                harness.RouterCalls.Add(new RouterCall(target, inventoryGroupEnabled));
                return Task.FromResult<BrewDaySlashRouteResult?>(
                    BrewDaySlashRouteResult.UnsupportedSlashCommand(message.CorrelationId)
                );
            }
        }

        private sealed class FakeStagingStore : ITelegramSlashReplyStagingStore
        {
            public Task<bool> TryStageAsync(
                string botKey,
                TelegramInboxBindReceipt bindReceipt,
                TelegramConversationAppendReceipt appendReceipt,
                string plainText,
                CancellationToken cancellationToken = default
            ) => Task.FromResult(true);

            public Task<bool> TryCompleteDuplicateAsync(
                string botKey,
                TelegramInboxBindReceipt bindReceipt,
                TelegramConversationAppendReceipt appendReceipt,
                CancellationToken cancellationToken = default
            ) => Task.FromResult(true);
        }

        private sealed class FakeDeliveryStore(DispatchHarness harness)
            : ITelegramReplyDeliveryStore
        {
            public Task<TelegramReplyDeliveryLeaseFence?> TryClaimAsync(
                string botKey,
                Guid messageId,
                TimeSpan leaseDuration,
                CancellationToken cancellationToken = default
            )
            {
                harness.Events.Add($"reply:claim:{messageId}");
                harness.DeliveredMessageIds.Add(messageId);
                if (harness.ReplyThrowByMessage.TryGetValue(messageId, out var ex))
                {
                    throw ex;
                }

                if (
                    harness.ReplyOutcomeByMessage.TryGetValue(messageId, out var outcome)
                    && outcome == TelegramReplyDeliveryOutcome.Unavailable
                )
                {
                    return Task.FromResult<TelegramReplyDeliveryLeaseFence?>(null);
                }

                return Task.FromResult<TelegramReplyDeliveryLeaseFence?>(
                    new TelegramReplyDeliveryLeaseFence(
                        messageId,
                        2L,
                        Guid.NewGuid(),
                        harness.Clock.GetUtcNow().Add(leaseDuration)
                    )
                );
            }

            public Task<TelegramReplyDeliveryReadResult> ReadForSendAsync(
                string botKey,
                TelegramReplyDeliveryLeaseFence fence,
                CancellationToken cancellationToken = default
            )
            {
                if (
                    harness.ReplyOutcomeByMessage.TryGetValue(fence.MessageId, out var outcome)
                    && outcome == TelegramReplyDeliveryOutcome.Suppressed
                )
                {
                    return Task.FromResult(
                        new TelegramReplyDeliveryReadResult(
                            TelegramReplyDeliveryReadStatus.AccessLost,
                            null
                        )
                    );
                }

                return Task.FromResult(
                    new TelegramReplyDeliveryReadResult(
                        TelegramReplyDeliveryReadStatus.Ready,
                        new TelegramReplyDeliverySnapshot(
                            botKey,
                            fence,
                            inbox1,
                            senderUserId,
                            senderUserId,
                            "Reply text"
                        )
                    )
                );
            }

            public Task<bool> TrySuppressAsync(
                string botKey,
                TelegramReplyDeliveryLeaseFence fence,
                CancellationToken cancellationToken = default
            ) => Task.FromResult(true);

            public Task<bool> TryMarkSentAsync(
                string botKey,
                TelegramReplyDeliveryLeaseFence fence,
                long telegramMessageId,
                CancellationToken cancellationToken = default
            ) => Task.FromResult(true);

            public Task<bool> TryReleaseForRetryAsync(
                string botKey,
                TelegramReplyDeliveryLeaseFence fence,
                CancellationToken cancellationToken = default
            ) => Task.FromResult(true);
        }
    }
}
