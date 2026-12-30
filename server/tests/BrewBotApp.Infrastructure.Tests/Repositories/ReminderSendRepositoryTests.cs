using BrewBotApp.Application.Notifications;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class ReminderSendRepositoryTests
{
    private static readonly DateTimeOffset baseNow = new(2026, 12, 29, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SendAsync_ValidClaim_MarksDeliveryAndNotificationsSentAndClearsLease()
    {
        var clock = new MutableTimeProvider(baseNow);
        await using var harness = CreateHarness(clock);
        var (scope, _) = SeedDueSessionStep(harness.Session, baseNow);

        var workerId = Guid.NewGuid();
        var claimResult = await harness.DispatchRepository.TryClaimAsync(
            scope,
            workerId,
            TimeSpan.FromMinutes(5)
        );
        Assert.True(claimResult.IsClaimed);
        var claim = claimResult.Claim!;

        var sentCalls = 0;
        var transport = new DelegateTransport(
            (req, _) =>
            {
                sentCalls++;
                Assert.Equal(claim.TelegramChatId, req.TelegramChatId);
                Assert.Equal(claim.DeliveryKey, req.IdempotencyKey);
                Assert.Equal(claim.Body, req.Body);
                return Task.FromResult(ReminderSendTransportResult.Sent(777001L));
            }
        );

        var result = await harness.SendService.SendAsync(claim, transport);

        Assert.Equal(ReminderSendStatus.Sent, result.Status);
        Assert.Equal(1, sentCalls);
        Assert.Equal(777001L, result.ExternalMessageId);
        Assert.Equal(baseNow, result.SentAtUtc);

        var delivery = Assert.Single(harness.Session.Deliveries);
        Assert.Equal(ReminderDispatchDeliveryStatuses.Sent, delivery.Status);
        Assert.Equal(baseNow, delivery.SentAt);
        Assert.Equal(777001L, delivery.TelegramMessageId);
        Assert.Null(delivery.LeaseOwner);
        Assert.Null(delivery.LeaseUntil);
        Assert.Null(delivery.ErrorCode);

        var updatedNotification = harness.Session.Notifications.Single(n =>
            n.Id == claim.NotificationIds[0]
        );
        Assert.Equal("Sent", updatedNotification.Status);
    }

    [Fact]
    public async Task SendAsync_ConstantClock_SecondIdenticalClaimCannotSubmit()
    {
        var clock = new MutableTimeProvider(baseNow);
        await using var harness = CreateHarness(clock);
        var (scope, _) = SeedDueSessionStep(harness.Session, baseNow);

        var claim = (
            await harness.DispatchRepository.TryClaimAsync(
                scope,
                Guid.NewGuid(),
                TimeSpan.FromMinutes(5)
            )
        ).Claim!;

        var prepare1 = await harness.SendRepository.PrepareAsync(claim);
        Assert.True(prepare1.IsPrepared);
        Assert.NotEqual(claim.LeaseOwner, prepare1.Permit!.PermitNonce);
        Assert.Equal(claim.ConcurrencyVersion + 1L, prepare1.Permit.ConcurrencyVersion);

        var transportCalls = 0;
        var transport = new DelegateTransport(
            (_, _) =>
            {
                transportCalls++;
                return Task.FromResult(ReminderSendTransportResult.Sent(1L));
            }
        );

        var secondAttempt = await harness.SendService.SendAsync(claim, transport);

        Assert.Equal(ReminderSendStatus.StaleClaim, secondAttempt.Status);
        Assert.False(secondAttempt.TransportAttempted);
        Assert.Equal(0, transportCalls);
    }

    [Fact]
    public async Task SendAsync_DeniedIdentityBeforeSend_SuppressesDeliveryWithoutCallingTransport()
    {
        var clock = new MutableTimeProvider(baseNow);
        await using var harness = CreateHarness(clock);
        var (scope, _) = SeedDueSessionStep(harness.Session, baseNow);

        var claim = (
            await harness.DispatchRepository.TryClaimAsync(
                scope,
                Guid.NewGuid(),
                TimeSpan.FromMinutes(5)
            )
        ).Claim!;

        harness.Session.TelegramAccess[0].Allowed = false;

        var transportCalls = 0;
        var transport = new DelegateTransport(
            (_, _) =>
            {
                transportCalls++;
                return Task.FromResult(ReminderSendTransportResult.Sent(1L));
            }
        );

        var result = await harness.SendService.SendAsync(claim, transport);

        Assert.Equal(ReminderSendStatus.Suppressed, result.Status);
        Assert.False(result.TransportAttempted);
        Assert.Equal(0, transportCalls);

        var delivery = Assert.Single(harness.Session.Deliveries);
        Assert.Equal(ReminderDispatchDeliveryStatuses.Cancelled, delivery.Status);
        Assert.Null(delivery.LeaseOwner);
        Assert.Null(delivery.LeaseUntil);
    }

    [Fact]
    public async Task SendAsync_AcknowledgedBeforeSend_SuppressesObsoleteEnvelope()
    {
        var clock = new MutableTimeProvider(baseNow);
        await using var harness = CreateHarness(clock);
        var (scope, _) = SeedDueSessionStep(harness.Session, baseNow);

        var claim = (
            await harness.DispatchRepository.TryClaimAsync(
                scope,
                Guid.NewGuid(),
                TimeSpan.FromMinutes(5)
            )
        ).Claim!;

        var notification = harness.Session.Notifications.Single(n =>
            n.Id == claim.NotificationIds[0]
        );
        notification.Status = "Acknowledged";
        notification.AcknowledgedAt = baseNow;

        var transportCalls = 0;
        var transport = new DelegateTransport(
            (_, _) =>
            {
                transportCalls++;
                return Task.FromResult(ReminderSendTransportResult.Sent(1L));
            }
        );

        var result = await harness.SendService.SendAsync(claim, transport);

        Assert.Equal(ReminderSendStatus.Suppressed, result.Status);
        Assert.Equal(0, transportCalls);

        var delivery = Assert.Single(harness.Session.Deliveries);
        Assert.Equal(ReminderDispatchDeliveryStatuses.Cancelled, delivery.Status);
    }

    [Fact]
    public async Task SendAsync_TransientFailure_SchedulesBoundedRetryAndRetainsKey()
    {
        var clock = new MutableTimeProvider(baseNow);
        await using var harness = CreateHarness(clock);
        var (scope, _) = SeedDueSessionStep(harness.Session, baseNow);

        var claim = (
            await harness.DispatchRepository.TryClaimAsync(
                scope,
                Guid.NewGuid(),
                TimeSpan.FromMinutes(5)
            )
        ).Claim!;

        var transport = new DelegateTransport(
            (_, _) => Task.FromResult(ReminderSendTransportResult.TransientFailure("telegram_429"))
        );

        var result = await harness.SendService.SendAsync(claim, transport);

        Assert.Equal(ReminderSendStatus.RetryScheduled, result.Status);
        Assert.True(result.NotBeforeUtc.HasValue && result.NotBeforeUtc.Value > baseNow);
        Assert.Equal("telegram_429", result.ErrorCode);

        var delivery = Assert.Single(harness.Session.Deliveries);
        Assert.Equal(ReminderDispatchDeliveryStatuses.Retry, delivery.Status);
        Assert.Equal(claim.DeliveryKey, delivery.DeliveryKey);
        Assert.Equal(result.NotBeforeUtc, delivery.NotBefore);
        Assert.Equal("telegram_429", delivery.ErrorCode);
        Assert.Null(delivery.LeaseOwner);
        Assert.Null(delivery.LeaseUntil);
    }

    [Fact]
    public async Task SendAsync_PermanentFailure_MarksDeliveryAndNotificationFailed()
    {
        var clock = new MutableTimeProvider(baseNow);
        await using var harness = CreateHarness(clock);
        var (scope, _) = SeedDueSessionStep(harness.Session, baseNow);

        var claim = (
            await harness.DispatchRepository.TryClaimAsync(
                scope,
                Guid.NewGuid(),
                TimeSpan.FromMinutes(5)
            )
        ).Claim!;

        var transport = new DelegateTransport(
            (_, _) => Task.FromResult(ReminderSendTransportResult.PermanentFailure("chat_blocked"))
        );

        var result = await harness.SendService.SendAsync(claim, transport);

        Assert.Equal(ReminderSendStatus.Failed, result.Status);
        Assert.Equal("chat_blocked", result.ErrorCode);

        var delivery = Assert.Single(harness.Session.Deliveries);
        Assert.Equal(ReminderDispatchDeliveryStatuses.Failed, delivery.Status);
        Assert.Equal("chat_blocked", delivery.ErrorCode);
        var notification = harness.Session.Notifications.Single(n =>
            n.Id == claim.NotificationIds[0]
        );
        Assert.Equal("Failed", notification.Status);
    }

    [Fact]
    public async Task SendAsync_AmbiguousOutcome_RetainsLeaseForRecovery()
    {
        var clock = new MutableTimeProvider(baseNow);
        await using var harness = CreateHarness(clock);
        var (scope, _) = SeedDueSessionStep(harness.Session, baseNow);

        var claim = (
            await harness.DispatchRepository.TryClaimAsync(
                scope,
                Guid.NewGuid(),
                TimeSpan.FromMinutes(5)
            )
        ).Claim!;

        var transport = new DelegateTransport(
            (_, _) => Task.FromResult(ReminderSendTransportResult.Ambiguous("network_reset"))
        );

        var result = await harness.SendService.SendAsync(claim, transport);

        Assert.Equal(ReminderSendStatus.Ambiguous, result.Status);
        Assert.Equal("network_reset", result.ErrorCode);

        var delivery = Assert.Single(harness.Session.Deliveries);
        Assert.Equal(ReminderDispatchDeliveryStatuses.InFlight, delivery.Status);
        Assert.NotNull(delivery.LeaseOwner);
        Assert.Equal(claim.LeaseUntilUtc, delivery.LeaseUntil);
        Assert.Equal("network_reset", delivery.ErrorCode);
    }

    [Fact]
    public async Task SendAsync_FailedPreflightCommit_DoesNotCallTransport()
    {
        var clock = new MutableTimeProvider(baseNow);
        await using var harness = CreateHarness(clock);
        var (scope, _) = SeedDueSessionStep(harness.Session, baseNow);

        var claim = (
            await harness.DispatchRepository.TryClaimAsync(
                scope,
                Guid.NewGuid(),
                TimeSpan.FromMinutes(5)
            )
        ).Claim!;

        harness.Session.FlushFailure = new DbUpdateConcurrencyException("simulated conflict");

        var transportCalls = 0;
        var transport = new DelegateTransport(
            (_, _) =>
            {
                transportCalls++;
                return Task.FromResult(ReminderSendTransportResult.Sent(1L));
            }
        );

        var result = await harness.SendService.SendAsync(claim, transport);

        Assert.Equal(ReminderSendStatus.Conflict, result.Status);
        Assert.False(result.TransportAttempted);
        Assert.Equal(0, transportCalls);
    }

    [Fact]
    public async Task SendAsync_PrepareConcurrencyWithRollbackCleanupFailure_RethrowsOriginalWithoutCallingTransport()
    {
        var clock = new MutableTimeProvider(baseNow);
        await using var harness = CreateHarness(clock);
        var (scope, _) = SeedDueSessionStep(harness.Session, baseNow);

        var claim = (
            await harness.DispatchRepository.TryClaimAsync(
                scope,
                Guid.NewGuid(),
                TimeSpan.FromMinutes(5)
            )
        ).Claim!;

        var original = new DbUpdateConcurrencyException("simulated prepare conflict");
        var cleanup = new InvalidOperationException("simulated prepare rollback failure");
        harness.Session.FlushFailure = original;
        harness.Session.RollbackFailure = cleanup;

        var transportCalls = 0;
        var transport = new DelegateTransport(
            (_, _) =>
            {
                transportCalls++;
                return Task.FromResult(ReminderSendTransportResult.Sent(1L));
            }
        );

        var thrown = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            harness.SendService.SendAsync(claim, transport)
        );

        Assert.Same(original, thrown);
        Assert.True(EfUnitOfWork.HasCleanupFailure(thrown));
        Assert.Same(cleanup, thrown.Data[EfUnitOfWork.PersistenceCleanupFailureDataKey]);
        Assert.Equal(0, transportCalls);
        Assert.False(harness.DbContext.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task SendAsync_FinalizeCleanConcurrencyAfterTransport_ReturnsConflictWithTransportAttempted()
    {
        var clock = new MutableTimeProvider(baseNow);
        await using var harness = CreateHarness(clock);
        var (scope, _) = SeedDueSessionStep(harness.Session, baseNow);

        var claim = (
            await harness.DispatchRepository.TryClaimAsync(
                scope,
                Guid.NewGuid(),
                TimeSpan.FromMinutes(5)
            )
        ).Claim!;

        var transportCalls = 0;
        var transport = new DelegateTransport(
            (_, _) =>
            {
                transportCalls++;
                harness.Session.FlushFailure = new DbUpdateConcurrencyException(
                    "simulated finalize conflict"
                );
                return Task.FromResult(ReminderSendTransportResult.Sent(777L));
            }
        );

        var result = await harness.SendService.SendAsync(claim, transport);

        Assert.Equal(ReminderSendStatus.Conflict, result.Status);
        Assert.Equal("ConcurrencyVersion", result.Field);
        Assert.True(result.TransportAttempted);
        Assert.Equal(1, transportCalls);
        Assert.False(harness.DbContext.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task SendAsync_FinalizeConcurrencyAfterTransportWithDisposalCleanupFailure_RethrowsOriginalWithoutRetry()
    {
        var clock = new MutableTimeProvider(baseNow);
        await using var harness = CreateHarness(clock);
        var (scope, _) = SeedDueSessionStep(harness.Session, baseNow);

        var claim = (
            await harness.DispatchRepository.TryClaimAsync(
                scope,
                Guid.NewGuid(),
                TimeSpan.FromMinutes(5)
            )
        ).Claim!;

        var original = new DbUpdateConcurrencyException("simulated finalize conflict");
        var cleanup = new IOException("simulated finalize disposal failure");
        var transportCalls = 0;
        var transport = new DelegateTransport(
            (_, _) =>
            {
                transportCalls++;
                harness.Session.FlushFailure = original;
                harness.Session.DisposeTransactionFailure = cleanup;
                return Task.FromResult(ReminderSendTransportResult.Sent(888L));
            }
        );

        var thrown = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            harness.SendService.SendAsync(claim, transport)
        );

        Assert.Same(original, thrown);
        Assert.True(EfUnitOfWork.HasCleanupFailure(thrown));
        Assert.Same(cleanup, thrown.Data[EfUnitOfWork.PersistenceCleanupFailureDataKey]);
        Assert.Equal(1, transportCalls);
        Assert.False(harness.DbContext.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task FinalizeAsync_CancelledDuringIo_DoesNotResurrectDelivery()
    {
        var clock = new MutableTimeProvider(baseNow);
        await using var harness = CreateHarness(clock);
        var (scope, _) = SeedDueSessionStep(harness.Session, baseNow);

        var claim = (
            await harness.DispatchRepository.TryClaimAsync(
                scope,
                Guid.NewGuid(),
                TimeSpan.FromMinutes(5)
            )
        ).Claim!;

        var transport = new DelegateTransport(
            (_, _) =>
            {
                var delivery = Assert.Single(harness.Session.Deliveries);
                delivery.Status = ReminderDispatchDeliveryStatuses.Cancelled;
                delivery.LeaseOwner = null;
                delivery.LeaseUntil = null;
                delivery.ConcurrencyVersion++;
                return Task.FromResult(ReminderSendTransportResult.Sent(999L));
            }
        );

        var result = await harness.SendService.SendAsync(claim, transport);

        Assert.Equal(ReminderSendStatus.StaleClaim, result.Status);
        Assert.True(result.TransportAttempted);

        var deliveryAfter = Assert.Single(harness.Session.Deliveries);
        Assert.Equal(ReminderDispatchDeliveryStatuses.Cancelled, deliveryAfter.Status);
    }

    [Fact]
    public async Task DependencyInjection_ResolvesSendServiceWithoutTransportRegistration()
    {
        var services = new ServiceCollection();
        services.AddBrewBotApplication();
        services.AddBrewBotPersistence("Host=localhost;Database=brewbot_test;Username=test");

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        var service = scope.ServiceProvider.GetRequiredService<IReminderSendService>();
        var repository = scope.ServiceProvider.GetRequiredService<IReminderSendRepository>();

        Assert.IsType<ReminderSendService>(service);
        Assert.IsType<ReminderSendRepository>(repository);
    }

    [Fact]
    public void DependencyInjection_AddBrewBotApplicationAlone_DoesNotRegisterSendService()
    {
        var services = new ServiceCollection();
        services.AddBrewBotApplication();

        Assert.DoesNotContain(services, d => d.ServiceType == typeof(IReminderSendService));
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(IReminderSendRepository));
    }

    [Fact]
    public async Task PrepareAsync_WrongSameOwnerScope_RejectsStaleWithoutCancellingValidDelivery()
    {
        var clock = new MutableTimeProvider(baseNow);
        await using var harness = CreateHarness(clock);
        var (scope, _) = SeedDueSessionStep(harness.Session, baseNow);

        var claim = (
            await harness.DispatchRepository.TryClaimAsync(
                scope,
                Guid.NewGuid(),
                TimeSpan.FromMinutes(5)
            )
        ).Claim!;

        var wrongScope = new ReminderReconciliationScope(
            scope.UserId,
            Guid.NewGuid(),
            scope.BrewSessionId
        );
        var forgedClaim = claim with { Scope = wrongScope };

        var prepare = await harness.SendRepository.PrepareAsync(forgedClaim);

        Assert.False(prepare.IsPrepared);
        Assert.Equal(ReminderSendStatus.StaleClaim, prepare.TerminalResult!.Status);

        var delivery = Assert.Single(harness.Session.Deliveries);
        Assert.Equal(ReminderDispatchDeliveryStatuses.InFlight, delivery.Status);
        Assert.Equal(claim.LeaseOwner, delivery.LeaseOwner);
        Assert.Equal(claim.ConcurrencyVersion, delivery.ConcurrencyVersion);
    }

    [Fact]
    public async Task PrepareAsync_MismatchedClaimLeaseUntilOrChatId_RejectsStaleWithoutMutation()
    {
        var clock = new MutableTimeProvider(baseNow);
        await using var harness = CreateHarness(clock);
        var (scope, _) = SeedDueSessionStep(harness.Session, baseNow);

        var claim = (
            await harness.DispatchRepository.TryClaimAsync(
                scope,
                Guid.NewGuid(),
                TimeSpan.FromMinutes(5)
            )
        ).Claim!;

        var wrongExpiry = await harness.SendRepository.PrepareAsync(
            claim with
            {
                LeaseUntilUtc = claim.LeaseUntilUtc.AddSeconds(1),
            }
        );
        Assert.False(wrongExpiry.IsPrepared);
        Assert.Equal(ReminderSendStatus.StaleClaim, wrongExpiry.TerminalResult!.Status);

        var wrongChat = await harness.SendRepository.PrepareAsync(
            claim with
            {
                TelegramChatId = claim.TelegramChatId + 1L,
            }
        );
        Assert.False(wrongChat.IsPrepared);
        Assert.Equal(ReminderSendStatus.StaleClaim, wrongChat.TerminalResult!.Status);

        var delivery = Assert.Single(harness.Session.Deliveries);
        Assert.Equal(ReminderDispatchDeliveryStatuses.InFlight, delivery.Status);
        Assert.Equal(claim.ConcurrencyVersion, delivery.ConcurrencyVersion);
    }

    [Fact]
    public async Task FinalizeAsync_TamperedPermitNotificationIds_RejectsStaleWithoutUpdatingOtherNotification()
    {
        var clock = new MutableTimeProvider(baseNow);
        await using var harness = CreateHarness(clock);
        var (scope, _) = SeedDueSessionStep(harness.Session, baseNow);

        var claim = (
            await harness.DispatchRepository.TryClaimAsync(
                scope,
                Guid.NewGuid(),
                TimeSpan.FromMinutes(5)
            )
        ).Claim!;

        var unrelatedNotification = new NotificationRow
        {
            Id = Guid.NewGuid(),
            UserId = scope.UserId,
            BrewPlanId = Guid.NewGuid(),
            BrewSessionId = null,
            Status = "Pending",
            ConcurrencyVersion = 1L,
            CreatedAt = baseNow,
            UpdatedAt = baseNow,
        };
        harness.Session.Notifications.Add(unrelatedNotification);

        var prepare = await harness.SendRepository.PrepareAsync(claim);
        Assert.True(prepare.IsPrepared);

        var tamperedPermit = prepare.Permit! with { NotificationIds = [unrelatedNotification.Id] };

        var result = await harness.SendRepository.FinalizeAsync(
            tamperedPermit,
            ReminderSendTransportResult.Sent(777L)
        );

        Assert.Equal(ReminderSendStatus.StaleClaim, result.Status);
        Assert.True(result.TransportAttempted);
        Assert.Equal("Pending", unrelatedNotification.Status);
        var delivery = Assert.Single(harness.Session.Deliveries);
        Assert.Equal(ReminderDispatchDeliveryStatuses.InFlight, delivery.Status);
    }

    [Fact]
    public async Task SendAsync_RepeatNotificationPermanentAndExhaustedTransient_MarksSentFailedAndPreventsFreshClaim()
    {
        // Case 1: Permanent failure on repeat (Sent -> Failed)
        {
            var clock = new MutableTimeProvider(baseNow);
            await using var harness = CreateHarness(clock);
            var (scope, _) = SeedDueSessionStep(harness.Session, baseNow);

            var initialClaim = (
                await harness.DispatchRepository.TryClaimAsync(
                    scope,
                    Guid.NewGuid(),
                    TimeSpan.FromMinutes(5)
                )
            ).Claim!;
            var initialSend = await harness.SendService.SendAsync(
                initialClaim,
                new DelegateTransport(
                    (_, _) => Task.FromResult(ReminderSendTransportResult.Sent(101L))
                )
            );
            Assert.Equal(ReminderSendStatus.Sent, initialSend.Status);

            clock.SetUtcNow(baseNow.AddMinutes(10));
            var repeatClaim = (
                await harness.DispatchRepository.TryClaimAsync(
                    scope,
                    Guid.NewGuid(),
                    TimeSpan.FromMinutes(5)
                )
            ).Claim!;

            var repeatFail = await harness.SendService.SendAsync(
                repeatClaim,
                new DelegateTransport(
                    (_, _) =>
                        Task.FromResult(
                            ReminderSendTransportResult.PermanentFailure("chat_blocked")
                        )
                )
            );
            Assert.Equal(ReminderSendStatus.Failed, repeatFail.Status);

            var notification = harness.Session.Notifications.Single(n =>
                n.Id == repeatClaim.NotificationIds[0]
            );
            Assert.Equal("Failed", notification.Status);

            clock.SetUtcNow(baseNow.AddMinutes(20));
            var nextClaim = await harness.DispatchRepository.TryClaimAsync(
                scope,
                Guid.NewGuid(),
                TimeSpan.FromMinutes(5)
            );
            Assert.Null(nextClaim.Claim);
        }

        // Case 2: Exhausted transient failure on repeat (Sent -> Failed)
        {
            var clock = new MutableTimeProvider(baseNow);
            await using var harness = CreateHarness(clock);
            var (scope, _) = SeedDueSessionStep(harness.Session, baseNow);

            var initialClaim = (
                await harness.DispatchRepository.TryClaimAsync(
                    scope,
                    Guid.NewGuid(),
                    TimeSpan.FromMinutes(5)
                )
            ).Claim!;
            var initialSend = await harness.SendService.SendAsync(
                initialClaim,
                new DelegateTransport(
                    (_, _) => Task.FromResult(ReminderSendTransportResult.Sent(102L))
                )
            );
            Assert.Equal(ReminderSendStatus.Sent, initialSend.Status);

            clock.SetUtcNow(baseNow.AddMinutes(10));
            var repeatClaim = (
                await harness.DispatchRepository.TryClaimAsync(
                    scope,
                    Guid.NewGuid(),
                    TimeSpan.FromMinutes(5)
                )
            ).Claim!;

            var delivery = harness.Session.Deliveries.Single(d => d.Id == repeatClaim.DeliveryId);
            delivery.Attempts = ReminderSendPolicy.MaxAttempts;

            var repeatExhausted = await harness.SendService.SendAsync(
                repeatClaim,
                new DelegateTransport(
                    (_, _) =>
                        Task.FromResult(
                            ReminderSendTransportResult.TransientFailure("telegram_429")
                        )
                )
            );
            Assert.Equal(ReminderSendStatus.Failed, repeatExhausted.Status);

            var notification = harness.Session.Notifications.Single(n =>
                n.Id == repeatClaim.NotificationIds[0]
            );
            Assert.Equal("Failed", notification.Status);

            clock.SetUtcNow(baseNow.AddMinutes(20));
            var nextClaim = await harness.DispatchRepository.TryClaimAsync(
                scope,
                Guid.NewGuid(),
                TimeSpan.FromMinutes(5)
            );
            Assert.Null(nextClaim.Claim);
        }
    }

    [Fact]
    public async Task FinalizeAsync_RepeatedAmbiguousSameErrorAndFixedClock_RotatesNonceAndAdvancesVersion()
    {
        var clock = new MutableTimeProvider(baseNow);
        await using var harness = CreateHarness(clock);
        var (scope, _) = SeedDueSessionStep(harness.Session, baseNow);

        var claim = (
            await harness.DispatchRepository.TryClaimAsync(
                scope,
                Guid.NewGuid(),
                TimeSpan.FromMinutes(5)
            )
        ).Claim!;

        var delivery = Assert.Single(harness.Session.Deliveries);
        delivery.ErrorCode = "network_reset";
        delivery.UpdatedAt = baseNow;

        var prepare = await harness.SendRepository.PrepareAsync(claim);
        Assert.True(prepare.IsPrepared);
        var permit = prepare.Permit!;

        var result = await harness.SendRepository.FinalizeAsync(
            permit,
            ReminderSendTransportResult.Ambiguous("network_reset")
        );

        Assert.Equal(ReminderSendStatus.Ambiguous, result.Status);
        Assert.Equal(permit.ConcurrencyVersion + 1L, result.ConcurrencyVersion);
        Assert.NotEqual(permit.PermitNonce, delivery.LeaseOwner);
        Assert.NotNull(delivery.LeaseOwner);
        Assert.Equal(claim.LeaseUntilUtc, delivery.LeaseUntil);
        Assert.Equal(claim.DeliveryKey, delivery.DeliveryKey);

        var replay = await harness.SendRepository.FinalizeAsync(
            permit,
            ReminderSendTransportResult.Ambiguous("network_reset")
        );
        Assert.Equal(ReminderSendStatus.StaleClaim, replay.Status);
    }

    [Fact]
    public async Task PrepareAsync_DeliveryOrMemberNearVersionOverflow_RejectsInvalidDataBeforeIo()
    {
        var clock = new MutableTimeProvider(baseNow);
        await using var harness = CreateHarness(clock);
        var (scope, _) = SeedDueSessionStep(harness.Session, baseNow);

        var claim = (
            await harness.DispatchRepository.TryClaimAsync(
                scope,
                Guid.NewGuid(),
                TimeSpan.FromMinutes(5)
            )
        ).Claim!;

        var delivery = Assert.Single(harness.Session.Deliveries);
        delivery.ConcurrencyVersion = long.MaxValue - 1L;
        var nearOverflowClaim = claim with { ConcurrencyVersion = long.MaxValue - 1L };

        var deliveryOverflow = await harness.SendRepository.PrepareAsync(nearOverflowClaim);
        Assert.False(deliveryOverflow.IsPrepared);
        Assert.Equal(ReminderSendStatus.InvalidData, deliveryOverflow.TerminalResult!.Status);

        delivery.ConcurrencyVersion = claim.ConcurrencyVersion;
        var notification = harness.Session.Notifications.Single(n =>
            n.Id == claim.NotificationIds[0]
        );
        notification.ConcurrencyVersion = long.MaxValue;

        var memberOverflow = await harness.SendRepository.PrepareAsync(claim);
        Assert.False(memberOverflow.IsPrepared);
        Assert.Equal(ReminderSendStatus.InvalidData, memberOverflow.TerminalResult!.Status);
    }

    [Fact]
    public async Task PrepareAsync_InterveningReconciliationInsert_PersistsPermitNonceAndVersion()
    {
        var clock = new MutableTimeProvider(baseNow);
        await using var harness = CreateHarness(clock);
        var (scope, _) = SeedDueSessionStep(harness.Session, baseNow);

        var claim = (
            await harness.DispatchRepository.TryClaimAsync(
                scope,
                Guid.NewGuid(),
                TimeSpan.FromMinutes(5)
            )
        ).Claim!;

        // Add a second due timed step in the same session so ReconcileInActiveTransactionAsync
        // performs an intervening insert while PrepareAsync holds the delivery.
        harness.Session.SessionSteps.Add(
            new BrewSessionStepRow
            {
                Id = Guid.NewGuid(),
                UserId = scope.UserId,
                BrewSessionId = scope.BrewSessionId!.Value,
                BrewPlanId = scope.BrewPlanId,
                Kind = "Timed",
                NameSnapshot = "Second Mash Step",
                Position = 2,
                Status = "Active",
                ActualStartAt = baseNow.AddMinutes(-10),
                EstimatedEndAt = baseNow.AddMinutes(-2),
                ConcurrencyVersion = 1L,
                CreatedAt = baseNow.AddMinutes(-20),
                UpdatedAt = baseNow.AddMinutes(-10),
            }
        );

        var prepare = await harness.SendRepository.PrepareAsync(claim);

        Assert.True(prepare.IsPrepared);
        var delivery = Assert.Single(harness.Session.Deliveries);
        Assert.Equal(prepare.Permit!.PermitNonce, delivery.LeaseOwner);
        Assert.Equal(prepare.Permit.ConcurrencyVersion, delivery.ConcurrencyVersion);
        Assert.Equal(claim.ConcurrencyVersion + 1L, delivery.ConcurrencyVersion);
    }

    [Fact]
    public async Task PrepareAsync_ReconciliationStagesCancellation_ReportsCommittedVersion()
    {
        var clock = new MutableTimeProvider(baseNow);
        await using var harness = CreateHarness(clock);
        var (scope, _) = SeedDueSessionStep(harness.Session, baseNow);

        var claim = (
            await harness.DispatchRepository.TryClaimAsync(
                scope,
                Guid.NewGuid(),
                TimeSpan.FromMinutes(5)
            )
        ).Claim!;

        // Complete the step so reconciliation cancels the in-flight delivery.
        var step = Assert.Single(harness.Session.SessionSteps);
        step.Status = "Completed";
        step.ActualEndAt = baseNow;

        var prepare = await harness.SendRepository.PrepareAsync(claim);

        Assert.False(prepare.IsPrepared);
        Assert.Equal(ReminderSendStatus.Suppressed, prepare.TerminalResult!.Status);
        var delivery = Assert.Single(harness.Session.Deliveries);
        Assert.Equal(ReminderDispatchDeliveryStatuses.Cancelled, delivery.Status);
        Assert.Equal(delivery.ConcurrencyVersion, prepare.TerminalResult.ConcurrencyVersion);
        Assert.True(prepare.TerminalResult.ConcurrencyVersion > claim.ConcurrencyVersion);
    }

    [Fact]
    public void NpgsqlTranslation_DeliveryByIdQueryable_TranslatesToSql()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=brewbot_test;Username=test")
            .Options;
        using var dbContext = new BrewBotDbContext(options);

        var sql = ReminderSendRepository
            .BuildDeliveryByIdQueryable(
                dbContext.Set<NotificationDeliveryRow>(),
                Guid.NewGuid(),
                Guid.NewGuid()
            )
            .ToQueryString();

        Assert.Contains("notification_delivery", sql, StringComparison.OrdinalIgnoreCase);
    }

    private static (
        ReminderReconciliationScope Scope,
        NotificationRow Notification
    ) SeedDueSessionStep(ReminderDispatchRepositoryTestSession session, DateTimeOffset now)
    {
        var userId = Guid.NewGuid();
        var identityId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var stepId = Guid.NewGuid();
        var notificationId = Guid.NewGuid();

        session.Users.Add(
            new AppUserRow
            {
                Id = userId,
                DisplayName = "Brewer",
                CreatedAt = now.AddDays(-1),
                UpdatedAt = now.AddDays(-1),
            }
        );
        session.Identities.Add(
            new UserIdentityRow
            {
                Id = identityId,
                UserId = userId,
                Provider = "Telegram",
                ExternalUserId = "5551234",
                TelegramChatId = 5551234L,
                CreatedAt = now.AddDays(-1),
                UpdatedAt = now.AddDays(-1),
            }
        );
        session.TelegramAccess.Add(
            new TelegramAccessRow
            {
                TelegramUserId = 5551234L,
                Allowed = true,
                CreatedAt = now.AddDays(-1),
                UpdatedAt = now.AddDays(-1),
            }
        );
        session.Settings.Add(
            new UserSettingsRow
            {
                UserId = userId,
                RemindersEnabled = true,
                RepeatSeconds = 300,
                CreatedAt = now.AddDays(-1),
                UpdatedAt = now.AddDays(-1),
                ConcurrencyVersion = 1L,
            }
        );
        session.Plans.Add(
            new BrewPlanRow
            {
                Id = planId,
                UserId = userId,
                Status = "Started",
                SchedulePrecision = "Instant",
                ScheduledAt = now.AddHours(-2),
                CreatedAt = now.AddHours(-2),
                UpdatedAt = now.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
        session.Sessions.Add(
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = userId,
                BrewPlanId = planId,
                Status = "Brewing",
                StartedAt = now.AddHours(-1),
                CreatedAt = now.AddHours(-1),
                UpdatedAt = now.AddHours(-1),
                ConcurrencyVersion = 1L,
            }
        );
        session.SessionSteps.Add(
            new BrewSessionStepRow
            {
                Id = stepId,
                UserId = userId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                Kind = "Timed",
                NameSnapshot = "Cascade Addition",
                Position = 1,
                Status = "Active",
                ActualStartAt = now.AddMinutes(-15),
                EstimatedEndAt = now.AddMinutes(-1),
                CreatedAt = now.AddHours(-1),
                UpdatedAt = now.AddMinutes(-15),
                ConcurrencyVersion = 1L,
            }
        );

        session.RecordInitialDurableState();

        return (new ReminderReconciliationScope(userId, planId, sessionId), null!);
    }

    private static TestHarness CreateHarness(TimeProvider clock)
    {
        var session = new ReminderDispatchRepositoryTestSession();
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=brewbot_test;Username=test")
            .Options;
        var dbContext = new BrewBotDbContext(options, clock);
        var uow = new EfUnitOfWork(session, clock);
        var noOpLocks = new ReminderReconciliationRepository.OwnerLockPrimitives(
            (_, _, _) => Task.CompletedTask,
            (_, _, _) => Task.CompletedTask,
            (_, _, _) => Task.CompletedTask
        );
        var dispatchRepo = new ReminderDispatchRepository(uow, dbContext, clock, noOpLocks);
        var sendRepo = new ReminderSendRepository(uow, dbContext, clock, noOpLocks);
        var sendService = new ReminderSendService(sendRepo, clock);
        return new TestHarness(session, dbContext, dispatchRepo, sendRepo, sendService);
    }

    private sealed class TestHarness(
        ReminderDispatchRepositoryTestSession session,
        BrewBotDbContext dbContext,
        ReminderDispatchRepository dispatchRepository,
        ReminderSendRepository sendRepository,
        ReminderSendService sendService
    ) : IAsyncDisposable
    {
        public ReminderDispatchRepositoryTestSession Session => session;
        public BrewBotDbContext DbContext => dbContext;
        public ReminderDispatchRepository DispatchRepository => dispatchRepository;
        public ReminderSendRepository SendRepository => sendRepository;
        public ReminderSendService SendService => sendService;

        public ValueTask DisposeAsync() => dbContext.DisposeAsync();
    }

    private sealed class MutableTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset currentUtc = initialUtc;

        public override DateTimeOffset GetUtcNow() => this.currentUtc;

        public void SetUtcNow(DateTimeOffset utc) => this.currentUtc = utc;
    }

    private sealed class DelegateTransport(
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
