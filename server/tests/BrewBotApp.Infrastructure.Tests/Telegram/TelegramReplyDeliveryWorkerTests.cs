using BrewBotApp.Infrastructure.Telegram;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.Telegram;

public sealed class TelegramReplyDeliveryWorkerTests
{
    private const string botKey = "bot-primary-secret-key";
    private const long telegramUserId = 987654321L;
    private const long telegramOutputMessageId = 70001L;
    private const string replyText = "Статус варки: пауза 65C, осталось 12 мин.";
    private const long postgresMicrosecondTicks = 10L;

    private static readonly Guid messageId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid otherMessageId = Guid.Parse(
        "22222222-2222-2222-2222-222222222222"
    );
    private static readonly Guid inboxId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid leaseToken1 = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid leaseToken2 = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly DateTimeOffset baseUtc = new(2026, 12, 30, 15, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan leaseDuration = TimeSpan.FromSeconds(30);

    [Fact]
    public void Constructor_NullDependencies_ThrowsArgumentNullException()
    {
        var scopeFactory = new RecordingScopeFactory(new FakeDeliveryStore());
        var sender = new FakePlainTextSender();
        var clock = new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc);

        Assert.Throws<ArgumentNullException>(() =>
            new TelegramReplyDeliveryWorker(null!, sender, clock)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new TelegramReplyDeliveryWorker(scopeFactory, null!, clock)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new TelegramReplyDeliveryWorker(scopeFactory, sender, null!)
        );
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" bot")]
    [InlineData("bot ")]
    [InlineData("bot\0key")]
    public async Task TryDeliverAsync_InvalidBotKey_ThrowsArgumentExceptionWithoutCallingPorts(
        string? invalidBotKey
    )
    {
        var store = new FakeDeliveryStore();
        var scopeFactory = new RecordingScopeFactory(store);
        var sender = new FakePlainTextSender();
        var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(
            scopeFactory,
            sender,
            new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc)
        );

        await Assert.ThrowsAsync<ArgumentException>(() =>
            worker.TryDeliverAsync(
                invalidBotKey!,
                TelegramReplyDeliveryWorkerTests.messageId,
                TelegramReplyDeliveryWorkerTests.leaseDuration
            )
        );

        Assert.Equal(0, scopeFactory.CreatedCount);
        Assert.Empty(store.Events);
        Assert.Empty(sender.Requests);
    }

    [Fact]
    public async Task TryDeliverAsync_EmptyMessageIdOrShortLeaseOrPreCancelled_ThrowsWithoutCallingPorts()
    {
        var store = new FakeDeliveryStore();
        var scopeFactory = new RecordingScopeFactory(store);
        var sender = new FakePlainTextSender();
        var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(
            scopeFactory,
            sender,
            new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc)
        );

        await Assert.ThrowsAsync<ArgumentException>(() =>
            worker.TryDeliverAsync(
                TelegramReplyDeliveryWorkerTests.botKey,
                Guid.Empty,
                TelegramReplyDeliveryWorkerTests.leaseDuration
            )
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            worker.TryDeliverAsync(
                TelegramReplyDeliveryWorkerTests.botKey,
                TelegramReplyDeliveryWorkerTests.messageId,
                TimeSpan.Zero
            )
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            worker.TryDeliverAsync(
                TelegramReplyDeliveryWorkerTests.botKey,
                TelegramReplyDeliveryWorkerTests.messageId,
                TimeSpan.FromTicks(TelegramReplyDeliveryWorkerTests.postgresMicrosecondTicks - 1L)
            )
        );

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            worker.TryDeliverAsync(
                TelegramReplyDeliveryWorkerTests.botKey,
                TelegramReplyDeliveryWorkerTests.messageId,
                TelegramReplyDeliveryWorkerTests.leaseDuration,
                cts.Token
            )
        );

        Assert.Equal(0, scopeFactory.CreatedCount);
        Assert.Empty(store.Events);
        Assert.Empty(sender.Requests);
    }

    [Fact]
    public async Task TryDeliverAsync_Success_UsesDisposedFreshScopesBeforeSenderAndMarksSent()
    {
        var timeline = new List<string>();
        var clock = new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc);
        var fence = TelegramReplyDeliveryWorkerTests.CreateFence();
        var snapshot = TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence);
        var store = new FakeDeliveryStore(timeline)
        {
            OnTryClaim = (_, _, _, _) => fence,
            OnReadForSend = (_, _, _) =>
                new TelegramReplyDeliveryReadResult(
                    TelegramReplyDeliveryReadStatus.Ready,
                    snapshot
                ),
            OnTryMarkSent = (_, _, _, _) => true,
        };
        var scopeFactory = new RecordingScopeFactory(store, timeline);
        var sender = new FakePlainTextSender(timeline)
        {
            OnSend = (_, _) =>
            {
                Assert.Equal(0, scopeFactory.ActiveScopeCount);
                return new TelegramPlainTextSendResult(
                    TelegramPlainTextSendStatus.Sent,
                    TelegramReplyDeliveryWorkerTests.telegramOutputMessageId
                );
            },
        };
        var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(scopeFactory, sender, clock);

        var outcome = await worker.TryDeliverAsync(
            TelegramReplyDeliveryWorkerTests.botKey,
            TelegramReplyDeliveryWorkerTests.messageId,
            TelegramReplyDeliveryWorkerTests.leaseDuration
        );

        Assert.Equal(TelegramReplyDeliveryOutcome.Sent, outcome);
        Assert.Equal(3, scopeFactory.CreatedCount);
        Assert.Equal(3, scopeFactory.DisposedCount);
        Assert.Equal(0, scopeFactory.ActiveScopeCount);
        Assert.Equal(
            [
                "scope1:open",
                "store:claim",
                "scope1:dispose",
                "scope2:open",
                "store:read",
                "scope2:dispose",
                "sender:send",
                "scope3:open",
                "store:mark-sent",
                "scope3:dispose",
            ],
            timeline
        );

        var request = Assert.Single(sender.Requests);
        Assert.Equal(TelegramReplyDeliveryWorkerTests.botKey, request.BotKey);
        Assert.Equal(TelegramReplyDeliveryWorkerTests.telegramUserId, request.ChatId);
        Assert.Equal(TelegramReplyDeliveryWorkerTests.inboxId, request.CorrelationId);
        Assert.Equal(TelegramReplyDeliveryWorkerTests.replyText, request.PlainText);
        Assert.Null(request.ParseMode);
        Assert.True(request.DisableLinkPreviews);
        Assert.Equal(
            TelegramReplyDeliveryWorkerTests.telegramOutputMessageId,
            Assert.Single(store.MarkSentCalls).TelegramMessageId
        );
        Assert.Empty(store.SuppressCalls);
        Assert.Empty(store.ReleaseCalls);
    }

    [Fact]
    public void ContractTypes_ToString_RedactBotTokenRouteAndBody()
    {
        var fence = TelegramReplyDeliveryWorkerTests.CreateFence();
        var snapshot = TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence);
        var readResult = new TelegramReplyDeliveryReadResult(
            TelegramReplyDeliveryReadStatus.Ready,
            snapshot
        );
        var sendRequest = new TelegramPlainTextSendRequest(
            TelegramReplyDeliveryWorkerTests.botKey,
            TelegramReplyDeliveryWorkerTests.telegramUserId,
            TelegramReplyDeliveryWorkerTests.replyText
        )
        {
            CorrelationId = TelegramReplyDeliveryWorkerTests.inboxId,
        };

        var texts = new[] { snapshot.ToString(), readResult.ToString(), sendRequest.ToString() };
        foreach (var text in texts)
        {
            Assert.DoesNotContain(TelegramReplyDeliveryWorkerTests.botKey, text);
            Assert.DoesNotContain(TelegramReplyDeliveryWorkerTests.leaseToken1.ToString(), text);
            Assert.DoesNotContain(
                TelegramReplyDeliveryWorkerTests.telegramUserId.ToString(
                    System.Globalization.CultureInfo.InvariantCulture
                ),
                text
            );
            Assert.DoesNotContain(TelegramReplyDeliveryWorkerTests.replyText, text);
        }

        Assert.DoesNotContain(
            TelegramReplyDeliveryWorkerTests.inboxId.ToString(),
            sendRequest.ToString()
        );
    }

    [Fact]
    public async Task TryDeliverAsync_ClaimReturnsNullOrMalformedFence_ReturnsUnavailableWithoutReadOrSend()
    {
        var badFences = new TelegramReplyDeliveryLeaseFence?[]
        {
            null,
            TelegramReplyDeliveryWorkerTests.CreateFence(
                msgId: TelegramReplyDeliveryWorkerTests.otherMessageId
            ),
            TelegramReplyDeliveryWorkerTests.CreateFence(version: 0L),
            TelegramReplyDeliveryWorkerTests.CreateFence(version: long.MaxValue),
            TelegramReplyDeliveryWorkerTests.CreateFence(token: Guid.Empty),
            TelegramReplyDeliveryWorkerTests.CreateFence(
                leaseUntil: new DateTimeOffset(2026, 12, 30, 18, 0, 30, TimeSpan.FromHours(3))
            ),
        };

        foreach (var badFence in badFences)
        {
            var store = new FakeDeliveryStore { OnTryClaim = (_, _, _, _) => badFence };
            var scopeFactory = new RecordingScopeFactory(store);
            var sender = new FakePlainTextSender();
            var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(
                scopeFactory,
                sender,
                new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc)
            );

            var outcome = await worker.TryDeliverAsync(
                TelegramReplyDeliveryWorkerTests.botKey,
                TelegramReplyDeliveryWorkerTests.messageId,
                TelegramReplyDeliveryWorkerTests.leaseDuration
            );

            Assert.Equal(TelegramReplyDeliveryOutcome.Unavailable, outcome);
            Assert.Equal(1, scopeFactory.CreatedCount);
            Assert.Equal(1, scopeFactory.DisposedCount);
            Assert.Equal(["store:claim"], store.Events);
            Assert.Empty(sender.Requests);
        }
    }

    [Fact]
    public async Task TryDeliverAsync_AccessLost_SuppressesWithFreshDisposedScopeAndNeverSends()
    {
        var timeline = new List<string>();
        var clock = new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc);
        var fence = TelegramReplyDeliveryWorkerTests.CreateFence();
        var store = new FakeDeliveryStore(timeline)
        {
            OnTryClaim = (_, _, _, _) => fence,
            OnReadForSend = (_, _, _) =>
                new TelegramReplyDeliveryReadResult(
                    TelegramReplyDeliveryReadStatus.AccessLost,
                    null
                ),
            OnTrySuppress = (_, _, _) => true,
        };
        var scopeFactory = new RecordingScopeFactory(store, timeline);
        var sender = new FakePlainTextSender(timeline);
        var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(scopeFactory, sender, clock);

        var outcome = await worker.TryDeliverAsync(
            TelegramReplyDeliveryWorkerTests.botKey,
            TelegramReplyDeliveryWorkerTests.messageId,
            TelegramReplyDeliveryWorkerTests.leaseDuration
        );

        Assert.Equal(TelegramReplyDeliveryOutcome.Suppressed, outcome);
        Assert.Equal(
            [
                "scope1:open",
                "store:claim",
                "scope1:dispose",
                "scope2:open",
                "store:read",
                "scope2:dispose",
                "scope3:open",
                "store:suppress",
                "scope3:dispose",
            ],
            timeline
        );
        Assert.Single(store.SuppressCalls);
        Assert.Equal(TelegramReplyDeliveryWorkerTests.botKey, store.SuppressCalls[0].BotKey);
        Assert.Equal(fence, store.SuppressCalls[0].Fence);
        Assert.Empty(sender.Requests);
        Assert.Empty(store.MarkSentCalls);
        Assert.Empty(store.ReleaseCalls);
    }

    [Fact]
    public async Task TryDeliverAsync_AccessLostSuppressDenied_ReturnsUnavailable()
    {
        var fence = TelegramReplyDeliveryWorkerTests.CreateFence();
        var store = new FakeDeliveryStore
        {
            OnTryClaim = (_, _, _, _) => fence,
            OnReadForSend = (_, _, _) =>
                new TelegramReplyDeliveryReadResult(
                    TelegramReplyDeliveryReadStatus.AccessLost,
                    null
                ),
            OnTrySuppress = (_, _, _) => false,
        };
        var scopeFactory = new RecordingScopeFactory(store);
        var sender = new FakePlainTextSender();
        var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(
            scopeFactory,
            sender,
            new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc)
        );

        var outcome = await worker.TryDeliverAsync(
            TelegramReplyDeliveryWorkerTests.botKey,
            TelegramReplyDeliveryWorkerTests.messageId,
            TelegramReplyDeliveryWorkerTests.leaseDuration
        );

        Assert.Equal(TelegramReplyDeliveryOutcome.Unavailable, outcome);
        Assert.Single(store.SuppressCalls);
        Assert.Empty(sender.Requests);
    }

    [Fact]
    public async Task TryDeliverAsync_ReadUnavailableOrMalformedResult_DoesNotSendOrFinalize()
    {
        var fence = TelegramReplyDeliveryWorkerTests.CreateFence();
        var validSnapshot = TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence);
        var badResults = new TelegramReplyDeliveryReadResult?[]
        {
            null,
            new TelegramReplyDeliveryReadResult(TelegramReplyDeliveryReadStatus.Unavailable, null),
            new TelegramReplyDeliveryReadResult(
                TelegramReplyDeliveryReadStatus.Unavailable,
                validSnapshot
            ),
            new TelegramReplyDeliveryReadResult(
                TelegramReplyDeliveryReadStatus.AccessLost,
                validSnapshot
            ),
            new TelegramReplyDeliveryReadResult((TelegramReplyDeliveryReadStatus)99, null),
            new TelegramReplyDeliveryReadResult(TelegramReplyDeliveryReadStatus.Ready, null),
        };

        foreach (var badResult in badResults)
        {
            var store = new FakeDeliveryStore
            {
                OnTryClaim = (_, _, _, _) => fence,
                OnReadForSend = (_, _, _) => badResult!,
            };
            var scopeFactory = new RecordingScopeFactory(store);
            var sender = new FakePlainTextSender();
            var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(
                scopeFactory,
                sender,
                new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc)
            );

            var outcome = await worker.TryDeliverAsync(
                TelegramReplyDeliveryWorkerTests.botKey,
                TelegramReplyDeliveryWorkerTests.messageId,
                TelegramReplyDeliveryWorkerTests.leaseDuration
            );

            Assert.Equal(TelegramReplyDeliveryOutcome.Unavailable, outcome);
            Assert.Equal(["store:claim", "store:read"], store.Events);
            Assert.Empty(sender.Requests);
            Assert.Equal(2, scopeFactory.DisposedCount);
        }
    }

    [Fact]
    public async Task TryDeliverAsync_MalformedReadySnapshots_DoesNotSendOrFinalize()
    {
        var fence = TelegramReplyDeliveryWorkerTests.CreateFence();
        var badSnapshots = new[]
        {
            TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence, bot: "other-bot"),
            TelegramReplyDeliveryWorkerTests.CreateSnapshot(
                fence,
                bot: TelegramReplyDeliveryWorkerTests.botKey.ToUpperInvariant()
            ),
            TelegramReplyDeliveryWorkerTests.CreateSnapshot(
                fence,
                bot: $" {TelegramReplyDeliveryWorkerTests.botKey}"
            ),
            TelegramReplyDeliveryWorkerTests.CreateSnapshot(
                TelegramReplyDeliveryWorkerTests.CreateFence(
                    msgId: TelegramReplyDeliveryWorkerTests.otherMessageId
                )
            ),
            TelegramReplyDeliveryWorkerTests.CreateSnapshot(
                TelegramReplyDeliveryWorkerTests.CreateFence(version: fence.Version + 1L)
            ),
            TelegramReplyDeliveryWorkerTests.CreateSnapshot(
                TelegramReplyDeliveryWorkerTests.CreateFence(
                    token: TelegramReplyDeliveryWorkerTests.leaseToken2
                )
            ),
            TelegramReplyDeliveryWorkerTests.CreateSnapshot(
                TelegramReplyDeliveryWorkerTests.CreateFence(
                    leaseUntil: fence.LeaseUntil.AddTicks(
                        TelegramReplyDeliveryWorkerTests.postgresMicrosecondTicks
                    )
                )
            ),
            TelegramReplyDeliveryWorkerTests.CreateSnapshot(
                TelegramReplyDeliveryWorkerTests.CreateFence(
                    leaseUntil: fence.LeaseUntil.ToOffset(TimeSpan.FromHours(1))
                )
            ),
            TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence, snapshotFence: null!),
            TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence, inbox: Guid.Empty),
            TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence, chatId: 0L, senderUserId: 0L),
            TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence, chatId: -1L, senderUserId: -1L),
            TelegramReplyDeliveryWorkerTests.CreateSnapshot(
                fence,
                chatId: TelegramReplyDeliveryWorkerTests.telegramUserId,
                senderUserId: TelegramReplyDeliveryWorkerTests.telegramUserId + 1L
            ),
            TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence, text: null!),
            TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence, text: ""),
            TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence, text: " \t\r\n "),
            TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence, text: "ok\0bad"),
            TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence, text: new string('a', 4097)),
            TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence, text: "bad\uD83D"),
            TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence, text: "bad\uDE00"),
            TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence, text: "\uDE00\uD83D"),
        };

        foreach (var badSnapshot in badSnapshots)
        {
            var store = new FakeDeliveryStore
            {
                OnTryClaim = (_, _, _, _) => fence,
                OnReadForSend = (_, _, _) =>
                    new TelegramReplyDeliveryReadResult(
                        TelegramReplyDeliveryReadStatus.Ready,
                        badSnapshot
                    ),
            };
            var scopeFactory = new RecordingScopeFactory(store);
            var sender = new FakePlainTextSender();
            var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(
                scopeFactory,
                sender,
                new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc)
            );

            var outcome = await worker.TryDeliverAsync(
                TelegramReplyDeliveryWorkerTests.botKey,
                TelegramReplyDeliveryWorkerTests.messageId,
                TelegramReplyDeliveryWorkerTests.leaseDuration
            );

            Assert.Equal(TelegramReplyDeliveryOutcome.Unavailable, outcome);
            Assert.Equal(["store:claim", "store:read"], store.Events);
            Assert.Empty(sender.Requests);
        }
    }

    [Fact]
    public async Task TryDeliverAsync_PlainTextAt4096Utf16UnitsWithSurrogatePairAndSubMicrosecondFence_Succeeds()
    {
        var text4096 = new string('x', 4094) + "\uD83C\uDF7A";
        Assert.Equal(4096, text4096.Length);

        var claimFence = TelegramReplyDeliveryWorkerTests.CreateFence(
            leaseUntil: TelegramReplyDeliveryWorkerTests.baseUtc.AddSeconds(30).AddTicks(7L)
        );
        var snapshotFence = TelegramReplyDeliveryWorkerTests.CreateFence(
            leaseUntil: TelegramReplyDeliveryWorkerTests.baseUtc.AddSeconds(30).AddTicks(2L)
        );
        var snapshot = TelegramReplyDeliveryWorkerTests.CreateSnapshot(
            snapshotFence,
            text: text4096
        );
        var store = new FakeDeliveryStore
        {
            OnTryClaim = (_, _, _, _) => claimFence,
            OnReadForSend = (_, _, _) =>
                new TelegramReplyDeliveryReadResult(
                    TelegramReplyDeliveryReadStatus.Ready,
                    snapshot
                ),
            OnTryMarkSent = (_, _, _, _) => true,
        };
        var sender = new FakePlainTextSender
        {
            OnSend = (_, _) =>
                new TelegramPlainTextSendResult(
                    TelegramPlainTextSendStatus.Sent,
                    TelegramReplyDeliveryWorkerTests.telegramOutputMessageId
                ),
        };
        var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(
            new RecordingScopeFactory(store),
            sender,
            new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc)
        );

        var outcome = await worker.TryDeliverAsync(
            TelegramReplyDeliveryWorkerTests.botKey,
            TelegramReplyDeliveryWorkerTests.messageId,
            TelegramReplyDeliveryWorkerTests.leaseDuration
        );

        Assert.Equal(TelegramReplyDeliveryOutcome.Sent, outcome);
        Assert.Equal(text4096, Assert.Single(sender.Requests).PlainText);
    }

    [Theory]
    [InlineData(-10L, true)]
    [InlineData(0L, false)]
    [InlineData(10L, false)]
    public async Task TryDeliverAsync_FenceExpiryBoundaryBeforeSender_EnforcesStrictMicrosecondDeadline(
        long ticksDeltaFromLeaseUntil,
        bool shouldSend
    )
    {
        var leaseUntil = TelegramReplyDeliveryWorkerTests.baseUtc.AddSeconds(30);
        var clock = new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc);
        var fence = TelegramReplyDeliveryWorkerTests.CreateFence(leaseUntil: leaseUntil);
        var snapshot = TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence);
        var store = new FakeDeliveryStore
        {
            OnTryClaim = (_, _, _, _) => fence,
            OnReadForSend = (_, _, _) =>
                new TelegramReplyDeliveryReadResult(
                    TelegramReplyDeliveryReadStatus.Ready,
                    snapshot
                ),
            OnTryMarkSent = (_, _, _, _) => true,
        };
        var scopeFactory = new RecordingScopeFactory(store)
        {
            OnScopeDisposing = scopeNumber =>
            {
                if (scopeNumber == 2)
                {
                    clock.Now = leaseUntil.AddTicks(ticksDeltaFromLeaseUntil);
                }
            },
        };
        var sender = new FakePlainTextSender
        {
            OnSend = (_, _) =>
                new TelegramPlainTextSendResult(
                    TelegramPlainTextSendStatus.Sent,
                    TelegramReplyDeliveryWorkerTests.telegramOutputMessageId
                ),
        };
        var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(scopeFactory, sender, clock);

        var outcome = await worker.TryDeliverAsync(
            TelegramReplyDeliveryWorkerTests.botKey,
            TelegramReplyDeliveryWorkerTests.messageId,
            TelegramReplyDeliveryWorkerTests.leaseDuration
        );

        if (shouldSend)
        {
            Assert.Equal(TelegramReplyDeliveryOutcome.Sent, outcome);
            Assert.Single(sender.Requests);
        }
        else
        {
            Assert.Equal(TelegramReplyDeliveryOutcome.Unavailable, outcome);
            Assert.Empty(sender.Requests);
            Assert.Empty(store.MarkSentCalls);
            Assert.Empty(store.ReleaseCalls);
        }
    }

    [Fact]
    public async Task TryDeliverAsync_ExpiryDuringReadDisposalSubMicrosecondTruncation_DoesNotSendOrSuppress()
    {
        var truncatedDeadline = TelegramReplyDeliveryWorkerTests.baseUtc.AddSeconds(30);
        var fence = TelegramReplyDeliveryWorkerTests.CreateFence(
            leaseUntil: truncatedDeadline.AddTicks(7L)
        );
        var clock = new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc);
        var store = new FakeDeliveryStore
        {
            OnTryClaim = (_, _, _, _) => fence,
            OnReadForSend = (_, _, _) =>
                new TelegramReplyDeliveryReadResult(
                    TelegramReplyDeliveryReadStatus.AccessLost,
                    null
                ),
            OnTrySuppress = (_, _, _) => true,
        };
        var scopeFactory = new RecordingScopeFactory(store)
        {
            OnScopeDisposing = scopeNumber =>
            {
                if (scopeNumber == 2)
                {
                    clock.Now = truncatedDeadline.AddTicks(3L);
                }
            },
        };
        var sender = new FakePlainTextSender();
        var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(scopeFactory, sender, clock);

        var outcome = await worker.TryDeliverAsync(
            TelegramReplyDeliveryWorkerTests.botKey,
            TelegramReplyDeliveryWorkerTests.messageId,
            TelegramReplyDeliveryWorkerTests.leaseDuration
        );

        Assert.Equal(TelegramReplyDeliveryOutcome.Unavailable, outcome);
        Assert.Empty(store.SuppressCalls);
        Assert.Empty(sender.Requests);
    }

    [Fact]
    public async Task TryDeliverAsync_ExpiryDuringClaimDisposal_DoesNotReadOrSend()
    {
        var leaseUntil = TelegramReplyDeliveryWorkerTests.baseUtc.AddSeconds(30);
        var fence = TelegramReplyDeliveryWorkerTests.CreateFence(leaseUntil: leaseUntil);
        var clock = new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc);
        var store = new FakeDeliveryStore { OnTryClaim = (_, _, _, _) => fence };
        var scopeFactory = new RecordingScopeFactory(store)
        {
            OnScopeDisposing = scopeNumber =>
            {
                if (scopeNumber == 1)
                {
                    clock.Now = leaseUntil;
                }
            },
        };
        var sender = new FakePlainTextSender();
        var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(scopeFactory, sender, clock);

        var outcome = await worker.TryDeliverAsync(
            TelegramReplyDeliveryWorkerTests.botKey,
            TelegramReplyDeliveryWorkerTests.messageId,
            TelegramReplyDeliveryWorkerTests.leaseDuration
        );

        Assert.Equal(TelegramReplyDeliveryOutcome.Unavailable, outcome);
        Assert.Equal(["store:claim"], store.Events);
        Assert.Empty(sender.Requests);
    }

    [Fact]
    public async Task TryDeliverAsync_NonUtcTimeProvider_DoesNotSend()
    {
        var fence = TelegramReplyDeliveryWorkerTests.CreateFence();
        var snapshot = TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence);
        var store = new FakeDeliveryStore
        {
            OnTryClaim = (_, _, _, _) => fence,
            OnReadForSend = (_, _, _) =>
                new TelegramReplyDeliveryReadResult(
                    TelegramReplyDeliveryReadStatus.Ready,
                    snapshot
                ),
        };
        var sender = new FakePlainTextSender();
        var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(
            new RecordingScopeFactory(store),
            sender,
            new MutableTimeProvider(
                TelegramReplyDeliveryWorkerTests.baseUtc.ToOffset(TimeSpan.FromHours(2))
            )
        );

        var outcome = await worker.TryDeliverAsync(
            TelegramReplyDeliveryWorkerTests.botKey,
            TelegramReplyDeliveryWorkerTests.messageId,
            TelegramReplyDeliveryWorkerTests.leaseDuration
        );

        Assert.Equal(TelegramReplyDeliveryOutcome.Unavailable, outcome);
        Assert.Empty(sender.Requests);
    }

    [Fact]
    public async Task TryDeliverAsync_CancellationDuringReadDisposal_PropagatesWithoutSendingOrSuppressing()
    {
        using var cts = new CancellationTokenSource();
        var fence = TelegramReplyDeliveryWorkerTests.CreateFence();
        var snapshot = TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence);
        var store = new FakeDeliveryStore
        {
            OnTryClaim = (_, _, _, _) => fence,
            OnReadForSend = (_, _, _) =>
                new TelegramReplyDeliveryReadResult(
                    TelegramReplyDeliveryReadStatus.Ready,
                    snapshot
                ),
        };
        var scopeFactory = new RecordingScopeFactory(store)
        {
            OnScopeDisposing = scopeNumber =>
            {
                if (scopeNumber == 2)
                {
                    cts.Cancel();
                }
            },
        };
        var sender = new FakePlainTextSender();
        var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(
            scopeFactory,
            sender,
            new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc)
        );

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            worker.TryDeliverAsync(
                TelegramReplyDeliveryWorkerTests.botKey,
                TelegramReplyDeliveryWorkerTests.messageId,
                TelegramReplyDeliveryWorkerTests.leaseDuration,
                cts.Token
            )
        );

        Assert.Empty(sender.Requests);
        Assert.Empty(store.MarkSentCalls);
        Assert.Empty(store.ReleaseCalls);
        Assert.Empty(store.SuppressCalls);
    }

    [Fact]
    public async Task TryDeliverAsync_RetryableNotSent_ReleasesWithFreshScope()
    {
        var timeline = new List<string>();
        var fence = TelegramReplyDeliveryWorkerTests.CreateFence();
        var snapshot = TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence);
        var store = new FakeDeliveryStore(timeline)
        {
            OnTryClaim = (_, _, _, _) => fence,
            OnReadForSend = (_, _, _) =>
                new TelegramReplyDeliveryReadResult(
                    TelegramReplyDeliveryReadStatus.Ready,
                    snapshot
                ),
            OnTryReleaseForRetry = (_, _, _) => true,
        };
        var scopeFactory = new RecordingScopeFactory(store, timeline);
        var sender = new FakePlainTextSender(timeline)
        {
            OnSend = (_, _) =>
                new TelegramPlainTextSendResult(TelegramPlainTextSendStatus.RetryableNotSent, null),
        };
        var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(
            scopeFactory,
            sender,
            new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc)
        );

        var outcome = await worker.TryDeliverAsync(
            TelegramReplyDeliveryWorkerTests.botKey,
            TelegramReplyDeliveryWorkerTests.messageId,
            TelegramReplyDeliveryWorkerTests.leaseDuration
        );

        Assert.Equal(TelegramReplyDeliveryOutcome.ReleasedForRetry, outcome);
        Assert.Equal(
            [
                "scope1:open",
                "store:claim",
                "scope1:dispose",
                "scope2:open",
                "store:read",
                "scope2:dispose",
                "sender:send",
                "scope3:open",
                "store:release",
                "scope3:dispose",
            ],
            timeline
        );
        Assert.Single(store.ReleaseCalls);
        Assert.Empty(store.MarkSentCalls);
        Assert.Single(sender.Requests);
    }

    [Fact]
    public async Task TryDeliverAsync_AmbiguousOrInvalidSendResults_NeverReleaseOrSendTwice()
    {
        var badResults = new TelegramPlainTextSendResult?[]
        {
            null,
            new TelegramPlainTextSendResult(TelegramPlainTextSendStatus.Ambiguous, null),
            new TelegramPlainTextSendResult(TelegramPlainTextSendStatus.Sent, null),
            new TelegramPlainTextSendResult(TelegramPlainTextSendStatus.Sent, 0L),
            new TelegramPlainTextSendResult(TelegramPlainTextSendStatus.Sent, -10L),
            new TelegramPlainTextSendResult(TelegramPlainTextSendStatus.RetryableNotSent, 123L),
            new TelegramPlainTextSendResult((TelegramPlainTextSendStatus)99, null),
        };

        foreach (var badResult in badResults)
        {
            var fence = TelegramReplyDeliveryWorkerTests.CreateFence();
            var snapshot = TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence);
            var store = new FakeDeliveryStore
            {
                OnTryClaim = (_, _, _, _) => fence,
                OnReadForSend = (_, _, _) =>
                    new TelegramReplyDeliveryReadResult(
                        TelegramReplyDeliveryReadStatus.Ready,
                        snapshot
                    ),
            };
            var sender = new FakePlainTextSender { OnSend = (_, _) => badResult! };
            var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(
                new RecordingScopeFactory(store),
                sender,
                new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc)
            );

            var outcome = await worker.TryDeliverAsync(
                TelegramReplyDeliveryWorkerTests.botKey,
                TelegramReplyDeliveryWorkerTests.messageId,
                TelegramReplyDeliveryWorkerTests.leaseDuration
            );

            Assert.Equal(TelegramReplyDeliveryOutcome.Ambiguous, outcome);
            Assert.Single(sender.Requests);
            Assert.Empty(store.MarkSentCalls);
            Assert.Empty(store.ReleaseCalls);
        }
    }

    [Fact]
    public async Task TryDeliverAsync_SenderThrowsOrNonCallerCanceled_ReturnsAmbiguousWithoutRelease()
    {
        var exceptions = new Exception[]
        {
            new InvalidOperationException("https://api.telegram.org/botSECRET/sendMessage"),
            new OperationCanceledException("secret-timeout-detail"),
        };

        foreach (var exception in exceptions)
        {
            var fence = TelegramReplyDeliveryWorkerTests.CreateFence();
            var snapshot = TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence);
            var store = new FakeDeliveryStore
            {
                OnTryClaim = (_, _, _, _) => fence,
                OnReadForSend = (_, _, _) =>
                    new TelegramReplyDeliveryReadResult(
                        TelegramReplyDeliveryReadStatus.Ready,
                        snapshot
                    ),
            };
            var sender = new FakePlainTextSender { OnSend = (_, _) => throw exception };
            var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(
                new RecordingScopeFactory(store),
                sender,
                new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc)
            );

            var outcome = await worker.TryDeliverAsync(
                TelegramReplyDeliveryWorkerTests.botKey,
                TelegramReplyDeliveryWorkerTests.messageId,
                TelegramReplyDeliveryWorkerTests.leaseDuration
            );

            Assert.Equal(TelegramReplyDeliveryOutcome.Ambiguous, outcome);
            Assert.Single(sender.Requests);
            Assert.Empty(store.MarkSentCalls);
            Assert.Empty(store.ReleaseCalls);
        }
    }

    [Fact]
    public async Task TryDeliverAsync_SenderThrowsCallerCanceled_PropagatesCleanExceptionWithoutSecretOrRelease()
    {
        using var cts = new CancellationTokenSource();
        var fence = TelegramReplyDeliveryWorkerTests.CreateFence();
        var snapshot = TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence);
        var store = new FakeDeliveryStore
        {
            OnTryClaim = (_, _, _, _) => fence,
            OnReadForSend = (_, _, _) =>
                new TelegramReplyDeliveryReadResult(
                    TelegramReplyDeliveryReadStatus.Ready,
                    snapshot
                ),
        };
        var sender = new FakePlainTextSender
        {
            OnSend = (_, _) =>
            {
                cts.Cancel();
                throw new OperationCanceledException(
                    "secret-bot-token-leak",
                    new InvalidOperationException("secret-inner-url")
                );
            },
        };
        var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(
            new RecordingScopeFactory(store),
            sender,
            new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc)
        );

        var thrown = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            worker.TryDeliverAsync(
                TelegramReplyDeliveryWorkerTests.botKey,
                TelegramReplyDeliveryWorkerTests.messageId,
                TelegramReplyDeliveryWorkerTests.leaseDuration,
                cts.Token
            )
        );

        Assert.DoesNotContain("secret-bot-token-leak", thrown.Message);
        Assert.Null(thrown.InnerException);
        Assert.Single(sender.Requests);
        Assert.Empty(store.MarkSentCalls);
        Assert.Empty(store.ReleaseCalls);
    }

    [Fact]
    public async Task TryDeliverAsync_LeaseExpiredDuringSend_DoesNotMarkSentOrRelease()
    {
        var leaseUntil = TelegramReplyDeliveryWorkerTests.baseUtc.AddSeconds(30);
        var sendStatuses = new[]
        {
            new TelegramPlainTextSendResult(
                TelegramPlainTextSendStatus.Sent,
                TelegramReplyDeliveryWorkerTests.telegramOutputMessageId
            ),
            new TelegramPlainTextSendResult(TelegramPlainTextSendStatus.RetryableNotSent, null),
        };

        foreach (var sendResult in sendStatuses)
        {
            var clock = new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc);
            var fence = TelegramReplyDeliveryWorkerTests.CreateFence(leaseUntil: leaseUntil);
            var snapshot = TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence);
            var store = new FakeDeliveryStore
            {
                OnTryClaim = (_, _, _, _) => fence,
                OnReadForSend = (_, _, _) =>
                    new TelegramReplyDeliveryReadResult(
                        TelegramReplyDeliveryReadStatus.Ready,
                        snapshot
                    ),
            };
            var sender = new FakePlainTextSender
            {
                OnSend = (_, _) =>
                {
                    clock.Now = leaseUntil;
                    return sendResult;
                },
            };
            var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(
                new RecordingScopeFactory(store),
                sender,
                clock
            );

            var outcome = await worker.TryDeliverAsync(
                TelegramReplyDeliveryWorkerTests.botKey,
                TelegramReplyDeliveryWorkerTests.messageId,
                TelegramReplyDeliveryWorkerTests.leaseDuration
            );

            Assert.Equal(TelegramReplyDeliveryOutcome.Ambiguous, outcome);
            Assert.Single(sender.Requests);
            Assert.Empty(store.MarkSentCalls);
            Assert.Empty(store.ReleaseCalls);
        }
    }

    [Fact]
    public async Task TryDeliverAsync_FinalizationReturnsFalseOrThrows_ReturnsAmbiguousWithoutSecondSend()
    {
        var markSentOutcomes = new Func<bool>[]
        {
            () => false,
            () => throw new InvalidOperationException("db-write-failed"),
            () => throw new OperationCanceledException("spurious-db-cancel"),
        };

        foreach (var markSentOutcome in markSentOutcomes)
        {
            var fence = TelegramReplyDeliveryWorkerTests.CreateFence();
            var snapshot = TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence);
            var store = new FakeDeliveryStore
            {
                OnTryClaim = (_, _, _, _) => fence,
                OnReadForSend = (_, _, _) =>
                    new TelegramReplyDeliveryReadResult(
                        TelegramReplyDeliveryReadStatus.Ready,
                        snapshot
                    ),
                OnTryMarkSent = (_, _, _, _) => markSentOutcome(),
            };
            var sender = new FakePlainTextSender
            {
                OnSend = (_, _) =>
                    new TelegramPlainTextSendResult(
                        TelegramPlainTextSendStatus.Sent,
                        TelegramReplyDeliveryWorkerTests.telegramOutputMessageId
                    ),
            };
            var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(
                new RecordingScopeFactory(store),
                sender,
                new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc)
            );

            var outcome = await worker.TryDeliverAsync(
                TelegramReplyDeliveryWorkerTests.botKey,
                TelegramReplyDeliveryWorkerTests.messageId,
                TelegramReplyDeliveryWorkerTests.leaseDuration
            );

            Assert.Equal(TelegramReplyDeliveryOutcome.Ambiguous, outcome);
            Assert.Single(sender.Requests);
            Assert.Empty(store.ReleaseCalls);
        }

        var releaseOutcomes = new Func<bool>[]
        {
            () => false,
            () => throw new InvalidOperationException("db-release-failed"),
        };

        foreach (var releaseOutcome in releaseOutcomes)
        {
            var fence = TelegramReplyDeliveryWorkerTests.CreateFence();
            var snapshot = TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence);
            var store = new FakeDeliveryStore
            {
                OnTryClaim = (_, _, _, _) => fence,
                OnReadForSend = (_, _, _) =>
                    new TelegramReplyDeliveryReadResult(
                        TelegramReplyDeliveryReadStatus.Ready,
                        snapshot
                    ),
                OnTryReleaseForRetry = (_, _, _) => releaseOutcome(),
            };
            var sender = new FakePlainTextSender
            {
                OnSend = (_, _) =>
                    new TelegramPlainTextSendResult(
                        TelegramPlainTextSendStatus.RetryableNotSent,
                        null
                    ),
            };
            var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(
                new RecordingScopeFactory(store),
                sender,
                new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc)
            );

            var outcome = await worker.TryDeliverAsync(
                TelegramReplyDeliveryWorkerTests.botKey,
                TelegramReplyDeliveryWorkerTests.messageId,
                TelegramReplyDeliveryWorkerTests.leaseDuration
            );

            Assert.Equal(TelegramReplyDeliveryOutcome.Ambiguous, outcome);
            Assert.Single(sender.Requests);
        }
    }

    [Fact]
    public async Task TryDeliverAsync_ReclaimAfterAmbiguousAttempt_RejectsStaleFenceAndAllowsNewClaim()
    {
        Assert.True(
            TelegramReplyDeliveryTransitions.TryCreatePending(
                TelegramReplyDeliveryWorkerTests.messageId,
                TelegramReplyDeliveryWorkerTests.baseUtc,
                out var initialState
            )
        );
        var clock = new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc);
        var state = initialState;
        var nextTokenIndex = 0;
        var claimedFences = new List<TelegramReplyDeliveryLeaseFence>();
        var tokens = new[]
        {
            TelegramReplyDeliveryWorkerTests.leaseToken1,
            TelegramReplyDeliveryWorkerTests.leaseToken2,
        };
        var store = new FakeDeliveryStore
        {
            OnTryClaim = (_, msgId, duration, _) =>
            {
                if (msgId != state.MessageId)
                {
                    return null;
                }

                var token = tokens[nextTokenIndex++];
                if (
                    !TelegramReplyDeliveryTransitions.TryClaim(
                        state,
                        token,
                        clock.Now,
                        clock.Now + duration,
                        out var updated,
                        out var fence
                    )
                )
                {
                    return null;
                }

                state = updated;
                claimedFences.Add(fence);
                return fence;
            },
            OnReadForSend = (key, fence, _) =>
            {
                if (
                    state.Status != TelegramReplyDeliveryStatus.Claimed
                    || state.Version != fence.Version
                    || state.LeaseToken != fence.LeaseToken
                    || clock.Now >= state.LeaseUntil
                )
                {
                    return new TelegramReplyDeliveryReadResult(
                        TelegramReplyDeliveryReadStatus.Unavailable,
                        null
                    );
                }

                return new TelegramReplyDeliveryReadResult(
                    TelegramReplyDeliveryReadStatus.Ready,
                    TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence, bot: key)
                );
            },
            OnTryMarkSent = (_, fence, outputId, _) =>
            {
                if (
                    !TelegramReplyDeliveryTransitions.TryMarkSent(
                        state,
                        fence,
                        outputId,
                        clock.Now,
                        out var updated
                    )
                )
                {
                    return false;
                }

                state = updated;
                return true;
            },
            OnTryReleaseForRetry = (_, fence, _) =>
            {
                if (
                    !TelegramReplyDeliveryTransitions.TryReleaseForRetry(
                        state,
                        fence,
                        clock.Now,
                        out var updated
                    )
                )
                {
                    return false;
                }

                state = updated;
                return true;
            },
        };
        var sendCount = 0;
        var sender = new FakePlainTextSender
        {
            OnSend = (_, _) =>
            {
                sendCount++;
                if (sendCount == 1)
                {
                    throw new InvalidOperationException("network-drop");
                }

                return new TelegramPlainTextSendResult(
                    TelegramPlainTextSendStatus.Sent,
                    TelegramReplyDeliveryWorkerTests.telegramOutputMessageId
                );
            },
        };
        var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(
            new RecordingScopeFactory(store),
            sender,
            clock
        );

        var firstOutcome = await worker.TryDeliverAsync(
            TelegramReplyDeliveryWorkerTests.botKey,
            TelegramReplyDeliveryWorkerTests.messageId,
            TelegramReplyDeliveryWorkerTests.leaseDuration
        );
        Assert.Equal(TelegramReplyDeliveryOutcome.Ambiguous, firstOutcome);
        Assert.Equal(TelegramReplyDeliveryStatus.Claimed, state.Status);
        var staleFence = new TelegramReplyDeliveryLeaseFence(
            state.MessageId,
            state.Version,
            state.LeaseToken!.Value,
            state.LeaseUntil!.Value
        );

        clock.Now = state.LeaseUntil.Value;
        var secondOutcome = await worker.TryDeliverAsync(
            TelegramReplyDeliveryWorkerTests.botKey,
            TelegramReplyDeliveryWorkerTests.messageId,
            TelegramReplyDeliveryWorkerTests.leaseDuration
        );
        Assert.Equal(TelegramReplyDeliveryOutcome.Sent, secondOutcome);
        Assert.Equal(TelegramReplyDeliveryStatus.Sent, state.Status);
        Assert.Equal(
            [
                TelegramReplyDeliveryWorkerTests.leaseToken1,
                TelegramReplyDeliveryWorkerTests.leaseToken2,
            ],
            claimedFences.Select(static fence => fence.LeaseToken)
        );
        Assert.Equal(2, sender.Requests.Count);
        Assert.All(
            sender.Requests,
            request => Assert.Equal(TelegramReplyDeliveryWorkerTests.inboxId, request.CorrelationId)
        );
        Assert.Equal(
            TelegramReplyDeliveryWorkerTests.telegramOutputMessageId,
            state.SentTelegramMessageId
        );
        Assert.False(
            TelegramReplyDeliveryTransitions.TryMarkSent(
                state,
                staleFence,
                TelegramReplyDeliveryWorkerTests.telegramOutputMessageId + 1L,
                clock.Now,
                out _
            )
        );
    }

    [Fact]
    public async Task TryDeliverAsync_CallerCanceledDuringClaimOrFinalization_PropagatesCleanException()
    {
        using var claimCts = new CancellationTokenSource();
        var claimStore = new FakeDeliveryStore
        {
            OnTryClaim = (_, _, _, _) =>
            {
                claimCts.Cancel();
                throw new OperationCanceledException(
                    "secret-claim-error",
                    new InvalidOperationException("secret-inner")
                );
            },
        };
        var claimWorker = TelegramReplyDeliveryWorkerTests.CreateWorker(
            new RecordingScopeFactory(claimStore),
            new FakePlainTextSender(),
            new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc)
        );

        var claimEx = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            claimWorker.TryDeliverAsync(
                TelegramReplyDeliveryWorkerTests.botKey,
                TelegramReplyDeliveryWorkerTests.messageId,
                TelegramReplyDeliveryWorkerTests.leaseDuration,
                claimCts.Token
            )
        );
        Assert.DoesNotContain("secret-claim-error", claimEx.Message);
        Assert.Null(claimEx.InnerException);

        using var finalizeCts = new CancellationTokenSource();
        var fence = TelegramReplyDeliveryWorkerTests.CreateFence();
        var snapshot = TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence);
        var finalizeStore = new FakeDeliveryStore
        {
            OnTryClaim = (_, _, _, _) => fence,
            OnReadForSend = (_, _, _) =>
                new TelegramReplyDeliveryReadResult(
                    TelegramReplyDeliveryReadStatus.Ready,
                    snapshot
                ),
            OnTryMarkSent = (_, _, _, _) =>
            {
                finalizeCts.Cancel();
                throw new OperationCanceledException(
                    "secret-finalize-error",
                    new InvalidOperationException("secret-inner")
                );
            },
        };
        var finalizeSender = new FakePlainTextSender
        {
            OnSend = (_, _) =>
                new TelegramPlainTextSendResult(
                    TelegramPlainTextSendStatus.Sent,
                    TelegramReplyDeliveryWorkerTests.telegramOutputMessageId
                ),
        };
        var finalizeWorker = TelegramReplyDeliveryWorkerTests.CreateWorker(
            new RecordingScopeFactory(finalizeStore),
            finalizeSender,
            new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc)
        );

        var finalizeEx = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            finalizeWorker.TryDeliverAsync(
                TelegramReplyDeliveryWorkerTests.botKey,
                TelegramReplyDeliveryWorkerTests.messageId,
                TelegramReplyDeliveryWorkerTests.leaseDuration,
                finalizeCts.Token
            )
        );
        Assert.DoesNotContain("secret-finalize-error", finalizeEx.Message);
        Assert.Null(finalizeEx.InnerException);
    }

    [Fact]
    public async Task TryDeliverAsync_WithRealSenderValidReceipt_SendsSinglePostAndMarksSent()
    {
        const string syntheticToken = "100001:synthetic-worker_token-A1";
        var fence = TelegramReplyDeliveryWorkerTests.CreateFence();
        var snapshot = TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence);
        var store = new FakeDeliveryStore
        {
            OnTryClaim = (_, _, _, _) => fence,
            OnReadForSend = (_, _, _) =>
                new TelegramReplyDeliveryReadResult(
                    TelegramReplyDeliveryReadStatus.Ready,
                    snapshot
                ),
            OnTryMarkSent = (_, _, _, _) => true,
        };
        var scopeFactory = new RecordingScopeFactory(store);
        var sendCount = 0;
        string? capturedUri = null;
        string? capturedBody = null;
        string[]? capturedHeaders = null;
        using var sender = new TelegramPlainTextSender(
            TelegramReplyDeliveryWorkerTests.botKey,
            syntheticToken,
            TimeSpan.FromSeconds(10),
            new ComposedTestHandler(
                async (request, token) =>
                {
                    Assert.Equal(0, scopeFactory.ActiveScopeCount);
                    sendCount++;
                    capturedUri = request.RequestUri?.AbsoluteUri;
                    capturedHeaders = request.Headers.Select(header => header.Key).ToArray();
                    capturedBody = await request.Content!.ReadAsStringAsync(token);
                    var json = TelegramReplyDeliveryWorkerTests.FormatReceiptJson(
                        TelegramReplyDeliveryWorkerTests.telegramOutputMessageId,
                        TelegramReplyDeliveryWorkerTests.telegramUserId
                    );
                    return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                    {
                        Content = new StringContent(
                            json,
                            System.Text.Encoding.UTF8,
                            "application/json"
                        ),
                    };
                }
            )
        );
        var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(
            scopeFactory,
            sender,
            new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc)
        );

        var outcome = await worker.TryDeliverAsync(
            TelegramReplyDeliveryWorkerTests.botKey,
            TelegramReplyDeliveryWorkerTests.messageId,
            TelegramReplyDeliveryWorkerTests.leaseDuration
        );

        Assert.Equal(TelegramReplyDeliveryOutcome.Sent, outcome);
        Assert.Equal(1, sendCount);
        Assert.Equal($"https://api.telegram.org/bot{syntheticToken}/sendMessage", capturedUri);
        Assert.Empty(capturedHeaders!);
        Assert.Contains(
            $"\"chat_id\":{TelegramReplyDeliveryWorkerTests.telegramUserId}",
            capturedBody
        );
        Assert.Contains("\"link_preview_options\":{\"is_disabled\":true}", capturedBody);
        Assert.DoesNotContain("parse_mode", capturedBody);
        Assert.DoesNotContain(TelegramReplyDeliveryWorkerTests.inboxId.ToString(), capturedBody);
        Assert.Equal(
            TelegramReplyDeliveryWorkerTests.telegramOutputMessageId,
            Assert.Single(store.MarkSentCalls).TelegramMessageId
        );
        Assert.Empty(store.ReleaseCalls);
        Assert.Empty(store.SuppressCalls);
    }

    [Theory]
    [InlineData("http-500")]
    [InlineData("wrong-chat")]
    [InlineData("fault")]
    public async Task TryDeliverAsync_WithRealSenderAmbiguousFailure_DoesNotReleaseOrMarkSent(
        string failureKind
    )
    {
        const string syntheticToken = "100001:synthetic-worker_token-A1";
        var fence = TelegramReplyDeliveryWorkerTests.CreateFence();
        var snapshot = TelegramReplyDeliveryWorkerTests.CreateSnapshot(fence);
        var store = new FakeDeliveryStore
        {
            OnTryClaim = (_, _, _, _) => fence,
            OnReadForSend = (_, _, _) =>
                new TelegramReplyDeliveryReadResult(
                    TelegramReplyDeliveryReadStatus.Ready,
                    snapshot
                ),
            OnTryMarkSent = (_, _, _, _) => true,
            OnTryReleaseForRetry = (_, _, _) => true,
        };
        var scopeFactory = new RecordingScopeFactory(store);
        var sendCount = 0;
        using var sender = new TelegramPlainTextSender(
            TelegramReplyDeliveryWorkerTests.botKey,
            syntheticToken,
            TimeSpan.FromSeconds(10),
            new ComposedTestHandler(
                (_, _) =>
                {
                    Assert.Equal(0, scopeFactory.ActiveScopeCount);
                    sendCount++;
                    return failureKind switch
                    {
                        "http-500" => Task.FromResult(
                            new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError)
                            {
                                Content = new StringContent(
                                    TelegramReplyDeliveryWorkerTests.FormatReceiptJson(
                                        TelegramReplyDeliveryWorkerTests.telegramOutputMessageId,
                                        TelegramReplyDeliveryWorkerTests.telegramUserId
                                    )
                                ),
                            }
                        ),
                        "wrong-chat" => Task.FromResult(
                            new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                            {
                                Content = new StringContent(
                                    TelegramReplyDeliveryWorkerTests.FormatReceiptJson(
                                        TelegramReplyDeliveryWorkerTests.telegramOutputMessageId,
                                        TelegramReplyDeliveryWorkerTests.telegramUserId + 1L
                                    )
                                ),
                            }
                        ),
                        "fault" => Task.FromException<HttpResponseMessage>(
                            new HttpRequestException($"secret {syntheticToken}")
                        ),
                        _ => throw new ArgumentOutOfRangeException(nameof(failureKind)),
                    };
                }
            )
        );
        var worker = TelegramReplyDeliveryWorkerTests.CreateWorker(
            scopeFactory,
            sender,
            new MutableTimeProvider(TelegramReplyDeliveryWorkerTests.baseUtc)
        );

        var outcome = await worker.TryDeliverAsync(
            TelegramReplyDeliveryWorkerTests.botKey,
            TelegramReplyDeliveryWorkerTests.messageId,
            TelegramReplyDeliveryWorkerTests.leaseDuration
        );

        Assert.Equal(TelegramReplyDeliveryOutcome.Ambiguous, outcome);
        Assert.Equal(1, sendCount);
        Assert.Empty(store.MarkSentCalls);
        Assert.Empty(store.ReleaseCalls);
        Assert.Empty(store.SuppressCalls);
    }

    private sealed class ComposedTestHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> onSend
    ) : HttpMessageHandler
    {
        private readonly Func<
            HttpRequestMessage,
            CancellationToken,
            Task<HttpResponseMessage>
        > onSend = onSend;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) => this.onSend(request, cancellationToken);
    }

    private static string FormatReceiptJson(long telegramMessageId, long chatId) =>
        System.Text.Json.JsonSerializer.Serialize(
            new
            {
                ok = true,
                result = new
                {
                    message_id = telegramMessageId,
                    chat = new { type = "private", id = chatId },
                },
            }
        );

    private static TelegramReplyDeliveryWorker CreateWorker(
        IServiceScopeFactory scopeFactory,
        ITelegramPlainTextSender sender,
        TimeProvider timeProvider
    ) => new(scopeFactory, sender, timeProvider);

    private static TelegramReplyDeliveryLeaseFence CreateFence(
        Guid? msgId = null,
        long version = 2L,
        Guid? token = null,
        DateTimeOffset? leaseUntil = null
    ) =>
        new(
            msgId ?? TelegramReplyDeliveryWorkerTests.messageId,
            version,
            token ?? TelegramReplyDeliveryWorkerTests.leaseToken1,
            leaseUntil ?? TelegramReplyDeliveryWorkerTests.baseUtc.AddSeconds(30)
        );

    private static TelegramReplyDeliverySnapshot CreateSnapshot(
        TelegramReplyDeliveryLeaseFence fence,
        string bot = TelegramReplyDeliveryWorkerTests.botKey,
        Guid? inbox = null,
        long chatId = TelegramReplyDeliveryWorkerTests.telegramUserId,
        long senderUserId = TelegramReplyDeliveryWorkerTests.telegramUserId,
        string text = TelegramReplyDeliveryWorkerTests.replyText
    ) =>
        new(
            bot,
            fence,
            inbox ?? TelegramReplyDeliveryWorkerTests.inboxId,
            chatId,
            senderUserId,
            text
        );

    private static TelegramReplyDeliverySnapshot CreateSnapshot(
        TelegramReplyDeliveryLeaseFence _,
        TelegramReplyDeliveryLeaseFence snapshotFence
    ) =>
        new(
            TelegramReplyDeliveryWorkerTests.botKey,
            snapshotFence,
            TelegramReplyDeliveryWorkerTests.inboxId,
            TelegramReplyDeliveryWorkerTests.telegramUserId,
            TelegramReplyDeliveryWorkerTests.telegramUserId,
            TelegramReplyDeliveryWorkerTests.replyText
        );

    private sealed class MutableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => this.Now;
    }

    private sealed class RecordingScopeFactory(
        ITelegramReplyDeliveryStore store,
        List<string>? timeline = null
    ) : IServiceScopeFactory
    {
        private readonly ITelegramReplyDeliveryStore store = store;
        private readonly List<string>? timeline = timeline;

        public int CreatedCount { get; private set; }

        public int DisposedCount { get; private set; }

        public int ActiveScopeCount { get; private set; }

        public Action<int>? OnScopeDisposing { get; set; }

        public IServiceScope CreateScope()
        {
            this.CreatedCount++;
            this.ActiveScopeCount++;
            var number = this.CreatedCount;
            this.timeline?.Add($"scope{number}:open");
            return new RecordingScope(this, number, this.store);
        }

        private sealed class RecordingScope(
            RecordingScopeFactory owner,
            int number,
            ITelegramReplyDeliveryStore store
        ) : IServiceScope, IAsyncDisposable
        {
            private readonly RecordingScopeFactory owner = owner;
            private readonly int number = number;
            private readonly IServiceProvider serviceProvider = new SingleServiceProvider(store);
            private bool disposed;

            public IServiceProvider ServiceProvider => this.serviceProvider;

            public void Dispose()
            {
                this.DisposeCore();
            }

            public ValueTask DisposeAsync()
            {
                this.DisposeCore();
                return ValueTask.CompletedTask;
            }

            private void DisposeCore()
            {
                if (this.disposed)
                {
                    return;
                }

                this.disposed = true;
                this.owner.OnScopeDisposing?.Invoke(this.number);
                this.owner.ActiveScopeCount--;
                this.owner.DisposedCount++;
                this.owner.timeline?.Add($"scope{this.number}:dispose");
            }
        }

        private sealed class SingleServiceProvider(ITelegramReplyDeliveryStore store)
            : IServiceProvider
        {
            private readonly ITelegramReplyDeliveryStore store = store;

            public object? GetService(Type serviceType) =>
                serviceType == typeof(ITelegramReplyDeliveryStore) ? this.store : null;
        }
    }

    private sealed class FakeDeliveryStore(List<string>? timeline = null)
        : ITelegramReplyDeliveryStore
    {
        private readonly List<string>? timeline = timeline;

        public List<string> Events { get; } = [];

        public List<(string BotKey, TelegramReplyDeliveryLeaseFence Fence)> SuppressCalls { get; } =
        [];

        public List<(
            string BotKey,
            TelegramReplyDeliveryLeaseFence Fence,
            long TelegramMessageId
        )> MarkSentCalls { get; } = [];

        public List<(string BotKey, TelegramReplyDeliveryLeaseFence Fence)> ReleaseCalls { get; } =
        [];

        public Func<
            string,
            Guid,
            TimeSpan,
            CancellationToken,
            TelegramReplyDeliveryLeaseFence?
        >? OnTryClaim { get; set; }

        public Func<
            string,
            TelegramReplyDeliveryLeaseFence,
            CancellationToken,
            TelegramReplyDeliveryReadResult
        >? OnReadForSend { get; set; }

        public Func<
            string,
            TelegramReplyDeliveryLeaseFence,
            CancellationToken,
            bool
        >? OnTrySuppress { get; set; }

        public Func<
            string,
            TelegramReplyDeliveryLeaseFence,
            long,
            CancellationToken,
            bool
        >? OnTryMarkSent { get; set; }

        public Func<
            string,
            TelegramReplyDeliveryLeaseFence,
            CancellationToken,
            bool
        >? OnTryReleaseForRetry { get; set; }

        public Task<TelegramReplyDeliveryLeaseFence?> TryClaimAsync(
            string botKey,
            Guid messageId,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken = default
        )
        {
            this.Record("store:claim");
            return Task.FromResult(
                this.OnTryClaim?.Invoke(botKey, messageId, leaseDuration, cancellationToken)
            );
        }

        public Task<TelegramReplyDeliveryReadResult> ReadForSendAsync(
            string botKey,
            TelegramReplyDeliveryLeaseFence fence,
            CancellationToken cancellationToken = default
        )
        {
            this.Record("store:read");
            return Task.FromResult(
                this.OnReadForSend is not null
                    ? this.OnReadForSend(botKey, fence, cancellationToken)
                    : new TelegramReplyDeliveryReadResult(
                        TelegramReplyDeliveryReadStatus.Unavailable,
                        null
                    )
            );
        }

        public Task<bool> TrySuppressAsync(
            string botKey,
            TelegramReplyDeliveryLeaseFence fence,
            CancellationToken cancellationToken = default
        )
        {
            this.Record("store:suppress");
            this.SuppressCalls.Add((botKey, fence));
            return Task.FromResult(
                this.OnTrySuppress?.Invoke(botKey, fence, cancellationToken) ?? false
            );
        }

        public Task<bool> TryMarkSentAsync(
            string botKey,
            TelegramReplyDeliveryLeaseFence fence,
            long telegramMessageId,
            CancellationToken cancellationToken = default
        )
        {
            this.Record("store:mark-sent");
            this.MarkSentCalls.Add((botKey, fence, telegramMessageId));
            return Task.FromResult(
                this.OnTryMarkSent?.Invoke(botKey, fence, telegramMessageId, cancellationToken)
                    ?? false
            );
        }

        public Task<bool> TryReleaseForRetryAsync(
            string botKey,
            TelegramReplyDeliveryLeaseFence fence,
            CancellationToken cancellationToken = default
        )
        {
            this.Record("store:release");
            this.ReleaseCalls.Add((botKey, fence));
            return Task.FromResult(
                this.OnTryReleaseForRetry?.Invoke(botKey, fence, cancellationToken) ?? false
            );
        }

        private void Record(string evt)
        {
            this.Events.Add(evt);
            this.timeline?.Add(evt);
        }
    }

    private sealed class FakePlainTextSender(List<string>? timeline = null)
        : ITelegramPlainTextSender
    {
        private readonly List<string>? timeline = timeline;

        public List<TelegramPlainTextSendRequest> Requests { get; } = [];

        public Func<
            TelegramPlainTextSendRequest,
            CancellationToken,
            TelegramPlainTextSendResult
        >? OnSend { get; set; }

        public Task<TelegramPlainTextSendResult> SendPlainTextAsync(
            TelegramPlainTextSendRequest request,
            CancellationToken cancellationToken = default
        )
        {
            this.timeline?.Add("sender:send");
            this.Requests.Add(request);
            return Task.FromResult(
                this.OnSend is not null
                    ? this.OnSend(request, cancellationToken)
                    : new TelegramPlainTextSendResult(TelegramPlainTextSendStatus.Ambiguous, null)
            );
        }
    }
}
