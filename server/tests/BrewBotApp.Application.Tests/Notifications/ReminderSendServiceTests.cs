using BrewBotApp.Application.Notifications;
using Xunit;

namespace BrewBotApp.Application.Tests.Notifications;

public sealed class ReminderSendServiceTests
{
    private static readonly DateTimeOffset baseNow = new(2026, 12, 29, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SendAsync_PreparedClaim_SubmitsPermitValuesAndFinalizes()
    {
        var clock = new MutableTimeProvider(baseNow);
        var claim = CreateClaim(
            body: "forged-body",
            chatId: 999999L,
            leaseUntil: baseNow.AddMinutes(5)
        );
        var permit = new ReminderSendPreparedPermit(
            claim.Scope,
            claim.DeliveryId,
            claim.IdentityId,
            123456L,
            claim.DeliveryKey,
            "persisted-immutable-body",
            Guid.NewGuid(),
            baseNow.AddMinutes(5),
            claim.ConcurrencyVersion + 1L,
            claim.Attempts,
            claim.NotificationIds
        );

        var repo = new FakeReminderSendRepository
        {
            PrepareHandler = (_, _) => Task.FromResult(ReminderSendPrepareResult.Prepared(permit)),
            FinalizeHandler = (p, outcome, _) =>
            {
                Assert.Equal(permit.PermitNonce, p.PermitNonce);
                Assert.Equal(ReminderSendTransportOutcomeKind.Sent, outcome.Kind);
                Assert.Equal(4242L, outcome.ExternalMessageId);
                return Task.FromResult(
                    ReminderSendResult.Sent(p.DeliveryId, p.ConcurrencyVersion + 1L, baseNow, 4242L)
                );
            },
        };

        ReminderSendTransportRequest? capturedRequest = null;
        var transport = new FakeReminderSendTransport(
            (req, _) =>
            {
                capturedRequest = req;
                return Task.FromResult(ReminderSendTransportResult.Sent(4242L));
            }
        );

        var service = new ReminderSendService(repo, clock);
        var result = await service.SendAsync(claim, transport);

        Assert.Equal(ReminderSendStatus.Sent, result.Status);
        Assert.True(result.TransportAttempted);
        Assert.Equal(4242L, result.ExternalMessageId);
        Assert.NotNull(capturedRequest);
        Assert.Equal(123456L, capturedRequest!.TelegramChatId);
        Assert.Equal("persisted-immutable-body", capturedRequest.Body);
        Assert.Equal(claim.DeliveryKey, capturedRequest.IdempotencyKey);
        Assert.Equal(1, repo.PrepareCalls);
        Assert.Equal(1, repo.FinalizeCalls);
    }

    [Fact]
    public async Task SendAsync_CancelledBeforeIo_ThrowsWithoutCallingTransport()
    {
        var clock = new MutableTimeProvider(baseNow);
        var claim = CreateClaim(leaseUntil: baseNow.AddMinutes(5));
        var permit = CreatePermit(claim);
        using var cts = new CancellationTokenSource();

        var repo = new FakeReminderSendRepository
        {
            PrepareHandler = (_, _) =>
            {
                cts.Cancel();
                return Task.FromResult(ReminderSendPrepareResult.Prepared(permit));
            },
        };

        var transportCalls = 0;
        var transport = new FakeReminderSendTransport(
            (_, _) =>
            {
                transportCalls++;
                return Task.FromResult(ReminderSendTransportResult.Sent(1L));
            }
        );

        var service = new ReminderSendService(repo, clock);

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            service.SendAsync(claim, transport, cts.Token)
        );
        Assert.Equal(0, transportCalls);
        Assert.Equal(0, repo.FinalizeCalls);
    }

    [Fact]
    public async Task SendAsync_LeaseExpiredBeforeIo_ReturnsStaleClaimWithoutCallingTransport()
    {
        var clock = new MutableTimeProvider(baseNow);
        var claim = CreateClaim(leaseUntil: baseNow.AddMinutes(5));
        var permit = CreatePermit(claim);

        var repo = new FakeReminderSendRepository
        {
            PrepareHandler = (_, _) =>
            {
                clock.SetUtcNow(baseNow.AddMinutes(5));
                return Task.FromResult(ReminderSendPrepareResult.Prepared(permit));
            },
        };

        var transportCalls = 0;
        var transport = new FakeReminderSendTransport(
            (_, _) =>
            {
                transportCalls++;
                return Task.FromResult(ReminderSendTransportResult.Sent(1L));
            }
        );

        var service = new ReminderSendService(repo, clock);
        var result = await service.SendAsync(claim, transport);

        Assert.Equal(ReminderSendStatus.StaleClaim, result.Status);
        Assert.False(result.TransportAttempted);
        Assert.Equal("LeaseUntil", result.Field);
        Assert.Equal(0, transportCalls);
        Assert.Equal(0, repo.FinalizeCalls);
    }

    [Fact]
    public async Task SendAsync_ProviderFault_PropagatesWithoutSwallowingOrFinalizing()
    {
        var clock = new MutableTimeProvider(baseNow);
        var claim = CreateClaim(leaseUntil: baseNow.AddMinutes(5));
        var permit = CreatePermit(claim);

        var repo = new FakeReminderSendRepository
        {
            PrepareHandler = (_, _) => Task.FromResult(ReminderSendPrepareResult.Prepared(permit)),
        };

        var transport = new FakeReminderSendTransport(
            (_, _) => throw new InvalidOperationException("Simulated transport outage")
        );

        var service = new ReminderSendService(repo, clock);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SendAsync(claim, transport)
        );
        Assert.Equal("Simulated transport outage", ex.Message);
        Assert.Equal(0, repo.FinalizeCalls);
    }

    [Fact]
    public async Task SendAsync_AmbiguousOutcome_FinalizesOnceWithNoBlindSecondSend()
    {
        var clock = new MutableTimeProvider(baseNow);
        var claim = CreateClaim(leaseUntil: baseNow.AddMinutes(5));
        var permit = CreatePermit(claim);

        var repo = new FakeReminderSendRepository
        {
            PrepareHandler = (_, _) => Task.FromResult(ReminderSendPrepareResult.Prepared(permit)),
            FinalizeHandler = (p, outcome, _) =>
            {
                Assert.Equal(ReminderSendTransportOutcomeKind.Ambiguous, outcome.Kind);
                return Task.FromResult(
                    ReminderSendResult.Ambiguous(
                        p.DeliveryId,
                        p.ConcurrencyVersion + 1L,
                        outcome.ErrorCode!
                    )
                );
            },
        };

        var transportCalls = 0;
        var transport = new FakeReminderSendTransport(
            (_, _) =>
            {
                transportCalls++;
                return Task.FromResult(ReminderSendTransportResult.Ambiguous("gateway_timeout"));
            }
        );

        var service = new ReminderSendService(repo, clock);
        var result = await service.SendAsync(claim, transport);

        Assert.Equal(ReminderSendStatus.Ambiguous, result.Status);
        Assert.Equal("gateway_timeout", result.ErrorCode);
        Assert.Equal(1, transportCalls);
        Assert.Equal(1, repo.FinalizeCalls);
    }

    [Fact]
    public void Policy_NormalizesErrorCodesAndHandlesBackoffOverflow()
    {
        Assert.Equal(
            ReminderSendPolicy.TransientFallbackErrorCode,
            ReminderSendPolicy.NormalizeErrorCode(
                "secret token=abc123",
                ReminderSendPolicy.TransientFallbackErrorCode
            )
        );
        Assert.Equal(
            ReminderSendPolicy.TransientFallbackErrorCode,
            ReminderSendPolicy.NormalizeErrorCode(
                "123456:ABC-DEF1234ghIkl-zyx57W2v1u123ew11",
                ReminderSendPolicy.TransientFallbackErrorCode
            )
        );
        Assert.Equal(
            ReminderSendPolicy.TransientFallbackErrorCode,
            ReminderSendPolicy.NormalizeErrorCode(
                "arbitrary_unknown_code",
                ReminderSendPolicy.TransientFallbackErrorCode
            )
        );
        Assert.Equal(
            "telegram_429",
            ReminderSendPolicy.NormalizeErrorCode(
                "  telegram_429  ",
                ReminderSendPolicy.TransientFallbackErrorCode
            )
        );
        Assert.True(ReminderSendPolicy.ComputeRetryBackoff(1) > TimeSpan.Zero);
        Assert.False(
            ReminderSendPolicy.TryComputeRetryNotBefore(DateTimeOffset.MaxValue, 1, out _)
        );
    }

    private static ClaimedReminderDelivery CreateClaim(
        string body = "Reminder body",
        long chatId = 123456L,
        DateTimeOffset? leaseUntil = null
    )
    {
        var userId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        return new ClaimedReminderDelivery(
            new ReminderReconciliationScope(userId, planId, sessionId),
            Guid.NewGuid(),
            Guid.NewGuid(),
            chatId,
            "deliv-key-1",
            ReminderDispatchDeliveryKinds.Single,
            body,
            Guid.NewGuid(),
            leaseUntil ?? baseNow.AddMinutes(5),
            2L,
            1,
            baseNow,
            [Guid.NewGuid()]
        );
    }

    private static ReminderSendPreparedPermit CreatePermit(ClaimedReminderDelivery claim) =>
        new(
            claim.Scope,
            claim.DeliveryId,
            claim.IdentityId,
            claim.TelegramChatId,
            claim.DeliveryKey,
            claim.Body,
            Guid.NewGuid(),
            claim.LeaseUntilUtc,
            claim.ConcurrencyVersion + 1L,
            claim.Attempts,
            claim.NotificationIds
        );

    private sealed class MutableTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset currentUtc = initialUtc;

        public override DateTimeOffset GetUtcNow() => this.currentUtc;

        public void SetUtcNow(DateTimeOffset utc) => this.currentUtc = utc;
    }

    private sealed class FakeReminderSendRepository : IReminderSendRepository
    {
        public int PrepareCalls { get; private set; }
        public int FinalizeCalls { get; private set; }

        public Func<
            ClaimedReminderDelivery,
            CancellationToken,
            Task<ReminderSendPrepareResult>
        >? PrepareHandler { get; init; }

        public Func<
            ReminderSendPreparedPermit,
            ReminderSendTransportResult,
            CancellationToken,
            Task<ReminderSendResult>
        >? FinalizeHandler { get; init; }

        public Task<ReminderSendPrepareResult> PrepareAsync(
            ClaimedReminderDelivery claim,
            CancellationToken cancellationToken = default
        )
        {
            this.PrepareCalls++;
            return this.PrepareHandler!(claim, cancellationToken);
        }

        public Task<ReminderSendResult> FinalizeAsync(
            ReminderSendPreparedPermit permit,
            ReminderSendTransportResult outcome,
            CancellationToken cancellationToken = default
        )
        {
            this.FinalizeCalls++;
            return this.FinalizeHandler!(permit, outcome, cancellationToken);
        }
    }

    private sealed class FakeReminderSendTransport(
        Func<
            ReminderSendTransportRequest,
            CancellationToken,
            Task<ReminderSendTransportResult>
        > handler
    ) : IReminderSendTransport
    {
        public Task<ReminderSendTransportResult> SendAsync(
            ReminderSendTransportRequest request,
            CancellationToken cancellationToken = default
        ) => handler(request, cancellationToken);
    }
}
