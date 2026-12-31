using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Infrastructure.Telegram;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.Telegram;

public sealed class TelegramInventoryTokenMeterTests
{
    private static readonly DateOnly reservationDay = new(2026, 12, 31);

    [Fact]
    public void Constructor_ValidatesScopeFactoryAndPositiveDailyLimit()
    {
        var factory = new TrackingScopeFactory(new FakeQuotaReservationStore());

        Assert.Throws<ArgumentNullException>(() => new TelegramInventoryTokenMeter(null!, 100));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TelegramInventoryTokenMeter(factory, 0)
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TelegramInventoryTokenMeter(factory, -10)
        );
    }

    [Fact]
    public async Task ReserveAsync_ValidatesArguments_BeforeCreatingScope()
    {
        var store = new FakeQuotaReservationStore();
        var factory = new TrackingScopeFactory(store);
        var meter = new TelegramInventoryTokenMeter(factory, 100);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            meter.ReserveAsync(Guid.Empty, Guid.NewGuid(), 10)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            meter.ReserveAsync(Guid.NewGuid(), Guid.Empty, 10)
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            meter.ReserveAsync(Guid.NewGuid(), Guid.NewGuid(), 0)
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            meter.ReserveAsync(Guid.NewGuid(), Guid.NewGuid(), -5)
        );

        Assert.Equal(0, factory.CreatedScopeCount);
        Assert.Empty(store.ReserveCalls);
    }

    [Fact]
    public async Task ReserveAsync_UsesFreshScopeAndAttemptId_PassesTrustedArgsAndTokensResource()
    {
        var store = new FakeQuotaReservationStore
        {
            ReserveHandler = (_, _, _, _, requested, _, _) =>
                Task.FromResult(
                    AiQuotaReservationResult.Granted(Math.Min(requested, 25), reservationDay)
                ),
        };
        var factory = new TrackingScopeFactory(store);
        var meter = new TelegramInventoryTokenMeter(factory, dailyTokenLimit: 100);
        var ownerId = Guid.NewGuid();
        var correlationId = Guid.NewGuid();

        var first = await meter.ReserveAsync(ownerId, correlationId, 40);
        var second = await meter.ReserveAsync(ownerId, correlationId, 20);

        Assert.True(first.IsGranted);
        Assert.Equal(25, first.GrantedTokens);
        Assert.Equal(reservationDay, first.UsageDay);
        Assert.NotEqual(Guid.Empty, first.AttemptId);

        Assert.True(second.IsGranted);
        Assert.Equal(20, second.GrantedTokens);
        Assert.Equal(reservationDay, second.UsageDay);
        Assert.NotEqual(Guid.Empty, second.AttemptId);
        Assert.NotEqual(first.AttemptId, second.AttemptId);

        Assert.Equal(2, factory.CreatedScopeCount);
        Assert.Equal(2, factory.DisposedScopeCount);

        Assert.Equal(2, store.ReserveCalls.Count);
        Assert.Equal(ownerId, store.ReserveCalls[0].OwnerId);
        Assert.Equal(first.AttemptId, store.ReserveCalls[0].AttemptId);
        Assert.Equal(correlationId, store.ReserveCalls[0].CorrelationId);
        Assert.Equal(AiQuotaResource.Tokens, store.ReserveCalls[0].Resource);
        Assert.Equal(40, store.ReserveCalls[0].RequestedUnits);
        Assert.Equal(100, store.ReserveCalls[0].DailyLimit);

        Assert.Equal(ownerId, store.ReserveCalls[1].OwnerId);
        Assert.Equal(second.AttemptId, store.ReserveCalls[1].AttemptId);
        Assert.Equal(correlationId, store.ReserveCalls[1].CorrelationId);
        Assert.Equal(AiQuotaResource.Tokens, store.ReserveCalls[1].Resource);
        Assert.Equal(20, store.ReserveCalls[1].RequestedUnits);
        Assert.Equal(100, store.ReserveCalls[1].DailyLimit);
    }

    [Fact]
    public async Task ReserveAsync_MapsValidDeniedExhausted_Only()
    {
        var store = new FakeQuotaReservationStore
        {
            ReserveHandler = (_, _, _, _, _, _, _) =>
                Task.FromResult(AiQuotaReservationResult.DeniedExhausted(reservationDay)),
        };
        var factory = new TrackingScopeFactory(store);
        var meter = new TelegramInventoryTokenMeter(factory, 100);

        var result = await meter.ReserveAsync(Guid.NewGuid(), Guid.NewGuid(), 10);

        Assert.Equal(InventoryTokenAdmissionStatus.DeniedExhausted, result.Status);
        Assert.False(result.IsGranted);
        Assert.Equal(Guid.Empty, result.AttemptId);
        Assert.Equal(0, result.GrantedTokens);
        Assert.Null(result.UsageDay);
        Assert.Equal(1, factory.DisposedScopeCount);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("attempt-conflict")]
    [InlineData("owner-not-found")]
    [InlineData("zero-grant")]
    [InlineData("negative-grant")]
    [InlineData("grant-above-requested")]
    [InlineData("grant-above-daily-limit")]
    [InlineData("missing-day")]
    [InlineData("default-day")]
    [InlineData("corrupted-exhausted-units")]
    [InlineData("corrupted-exhausted-no-day")]
    [InlineData("corrupted-exhausted-default-day")]
    [InlineData("unknown-status")]
    public async Task ReserveAsync_MapsInvalidOrNonExhaustedResults_ToFailed(string caseName)
    {
        AiQuotaReservationResult? storeResult = caseName switch
        {
            "null" => null,
            "attempt-conflict" => AiQuotaReservationResult.AttemptConflict(),
            "owner-not-found" => AiQuotaReservationResult.OwnerNotFound(),
            "zero-grant" => new AiQuotaReservationResult(
                AiQuotaReservationStatus.Granted,
                0,
                reservationDay
            ),
            "negative-grant" => new AiQuotaReservationResult(
                AiQuotaReservationStatus.Granted,
                -1,
                reservationDay
            ),
            "grant-above-requested" => AiQuotaReservationResult.Granted(21, reservationDay),
            "grant-above-daily-limit" => AiQuotaReservationResult.Granted(101, reservationDay),
            "missing-day" => new AiQuotaReservationResult(
                AiQuotaReservationStatus.Granted,
                10,
                null
            ),
            "default-day" => new AiQuotaReservationResult(
                AiQuotaReservationStatus.Granted,
                10,
                default(DateOnly)
            ),
            "corrupted-exhausted-units" => new AiQuotaReservationResult(
                AiQuotaReservationStatus.DeniedExhausted,
                1,
                reservationDay
            ),
            "corrupted-exhausted-no-day" => new AiQuotaReservationResult(
                AiQuotaReservationStatus.DeniedExhausted,
                0,
                null
            ),
            "corrupted-exhausted-default-day" => new AiQuotaReservationResult(
                AiQuotaReservationStatus.DeniedExhausted,
                0,
                default(DateOnly)
            ),
            "unknown-status" => new AiQuotaReservationResult(
                (AiQuotaReservationStatus)99,
                10,
                reservationDay
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, null),
        };
        var store = new FakeQuotaReservationStore
        {
            ReserveHandler = (_, _, _, _, _, _, _) => Task.FromResult(storeResult!),
        };
        var factory = new TrackingScopeFactory(store);
        var meter = new TelegramInventoryTokenMeter(factory, dailyTokenLimit: 100);

        var result = await meter.ReserveAsync(Guid.NewGuid(), Guid.NewGuid(), 20);

        Assert.Equal(InventoryTokenAdmissionStatus.Failed, result.Status);
        Assert.False(result.IsGranted);
        Assert.Equal(1, factory.DisposedScopeCount);
    }

    [Fact]
    public async Task ReserveAsync_MapsStoreAboveDailyLimit_EvenWhenRequestedAboveLimit()
    {
        var store = new FakeQuotaReservationStore
        {
            ReserveHandler = (_, _, _, _, _, _, _) =>
                Task.FromResult(AiQuotaReservationResult.Granted(51, reservationDay)),
        };
        var factory = new TrackingScopeFactory(store);
        var meter = new TelegramInventoryTokenMeter(factory, dailyTokenLimit: 50);

        var result = await meter.ReserveAsync(Guid.NewGuid(), Guid.NewGuid(), 200);

        Assert.Equal(InventoryTokenAdmissionStatus.Failed, result.Status);
        Assert.Equal(1, factory.DisposedScopeCount);
    }

    [Fact]
    public async Task ReserveAsync_MapsStoreException_ToFailed_AndPropagatesCancellation()
    {
        var failingStore = new FakeQuotaReservationStore
        {
            ReserveHandler = (_, _, _, _, _, _, _) =>
                throw new InvalidOperationException("db down"),
        };
        var failingFactory = new TrackingScopeFactory(failingStore);
        var failingMeter = new TelegramInventoryTokenMeter(failingFactory, 100);

        var failed = await failingMeter.ReserveAsync(Guid.NewGuid(), Guid.NewGuid(), 10);
        Assert.Equal(InventoryTokenAdmissionStatus.Failed, failed.Status);
        Assert.Equal(1, failingFactory.DisposedScopeCount);

        using var preCts = new CancellationTokenSource();
        preCts.Cancel();
        var preFactory = new TrackingScopeFactory(new FakeQuotaReservationStore());
        var preMeter = new TelegramInventoryTokenMeter(preFactory, 100);
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            preMeter.ReserveAsync(Guid.NewGuid(), Guid.NewGuid(), 10, preCts.Token)
        );
        Assert.Equal(0, preFactory.CreatedScopeCount);

        using var lateCts = new CancellationTokenSource();
        var lateStore = new FakeQuotaReservationStore
        {
            ReserveHandler = (_, _, _, _, _, _, _) =>
            {
                lateCts.Cancel();
                return Task.FromResult(AiQuotaReservationResult.Granted(5, reservationDay));
            },
        };
        var lateFactory = new TrackingScopeFactory(lateStore);
        var lateMeter = new TelegramInventoryTokenMeter(lateFactory, 100);
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            lateMeter.ReserveAsync(Guid.NewGuid(), Guid.NewGuid(), 10, lateCts.Token)
        );
        Assert.Equal(1, lateFactory.DisposedScopeCount);
    }

    [Fact]
    public async Task SettleAsync_ValidatesArguments_AndRejectsUngrantedAdmissionWithoutScope()
    {
        var store = new FakeQuotaReservationStore();
        var factory = new TrackingScopeFactory(store);
        var meter = new TelegramInventoryTokenMeter(factory, 100);
        var validAdmission = InventoryTokenAdmission.Granted(Guid.NewGuid(), 10, reservationDay);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            meter.SettleAsync(Guid.Empty, validAdmission, 5)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            meter.SettleAsync(Guid.NewGuid(), null!, 5)
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            meter.SettleAsync(Guid.NewGuid(), validAdmission, -1)
        );

        var exhaustedStatus = await meter.SettleAsync(
            Guid.NewGuid(),
            InventoryTokenAdmission.DeniedExhausted(),
            0
        );
        var failedStatus = await meter.SettleAsync(
            Guid.NewGuid(),
            InventoryTokenAdmission.Failed(),
            0
        );
        var badAdmissionStatus = await meter.SettleAsync(
            Guid.NewGuid(),
            new InventoryTokenAdmission(
                InventoryTokenAdmissionStatus.Granted,
                Guid.Empty,
                5,
                reservationDay
            ),
            5
        );
        var missingDayStatus = await meter.SettleAsync(
            Guid.NewGuid(),
            new InventoryTokenAdmission(
                InventoryTokenAdmissionStatus.Granted,
                Guid.NewGuid(),
                5,
                null
            ),
            5
        );

        Assert.Equal(InventoryTokenSettlementStatus.Failed, exhaustedStatus);
        Assert.Equal(InventoryTokenSettlementStatus.Failed, failedStatus);
        Assert.Equal(InventoryTokenSettlementStatus.Failed, badAdmissionStatus);
        Assert.Equal(InventoryTokenSettlementStatus.Failed, missingDayStatus);
        Assert.Equal(0, factory.CreatedScopeCount);
        Assert.Empty(store.SettleCalls);
    }

    [Theory]
    [InlineData(1, 0L)]
    [InlineData(1, 15L)]
    [InlineData(2, 4294967294L)]
    public async Task SettleAsync_AcceptsSettledAndAlreadySettled_WithMatchingAmountAndAdmissionDay(
        int statusValue,
        long chargedTokens
    )
    {
        var status = (AiQuotaSettlementStatus)statusValue;
        var store = new FakeQuotaReservationStore
        {
            SettleHandler = (_, _, charged, _) =>
                Task.FromResult(new AiQuotaSettlementResult(status, charged, reservationDay)),
        };
        var factory = new TrackingScopeFactory(store);
        var meter = new TelegramInventoryTokenMeter(factory, 100);
        var ownerId = Guid.NewGuid();
        var attemptId = Guid.NewGuid();
        var admission = InventoryTokenAdmission.Granted(attemptId, 10, reservationDay);

        var result = await meter.SettleAsync(ownerId, admission, chargedTokens);

        Assert.Equal(InventoryTokenSettlementStatus.Settled, result);
        Assert.Equal(1, factory.CreatedScopeCount);
        Assert.Equal(1, factory.DisposedScopeCount);
        var call = Assert.Single(store.SettleCalls);
        Assert.Equal((ownerId, attemptId, chargedTokens), call);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("conflict")]
    [InlineData("not-found")]
    [InlineData("amount-mismatch")]
    [InlineData("already-settled-amount-mismatch")]
    [InlineData("day-mismatch")]
    [InlineData("missing-day")]
    [InlineData("missing-amount")]
    [InlineData("unknown-status")]
    public async Task SettleAsync_RejectsMismatchedOrFailedSettlement(string caseName)
    {
        AiQuotaSettlementResult? storeResult = caseName switch
        {
            "null" => null,
            "conflict" => AiQuotaSettlementResult.Conflict(),
            "not-found" => AiQuotaSettlementResult.NotFound(),
            "amount-mismatch" => AiQuotaSettlementResult.Settled(6, reservationDay),
            "already-settled-amount-mismatch" => AiQuotaSettlementResult.AlreadySettled(
                4,
                reservationDay
            ),
            "day-mismatch" => AiQuotaSettlementResult.Settled(5, reservationDay.AddDays(1)),
            "missing-day" => new AiQuotaSettlementResult(AiQuotaSettlementStatus.Settled, 5, null),
            "missing-amount" => new AiQuotaSettlementResult(
                AiQuotaSettlementStatus.Settled,
                null,
                reservationDay
            ),
            "unknown-status" => new AiQuotaSettlementResult(
                (AiQuotaSettlementStatus)99,
                5,
                reservationDay
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, null),
        };
        var store = new FakeQuotaReservationStore
        {
            SettleHandler = (_, _, _, _) => Task.FromResult(storeResult!),
        };
        var factory = new TrackingScopeFactory(store);
        var meter = new TelegramInventoryTokenMeter(factory, 100);
        var admission = InventoryTokenAdmission.Granted(Guid.NewGuid(), 10, reservationDay);

        var result = await meter.SettleAsync(Guid.NewGuid(), admission, 5);

        Assert.Equal(InventoryTokenSettlementStatus.Failed, result);
        Assert.Equal(1, factory.DisposedScopeCount);
    }

    [Fact]
    public async Task SettleAsync_MapsStoreException_ToFailed_AndPropagatesCancellation()
    {
        var admission = InventoryTokenAdmission.Granted(Guid.NewGuid(), 10, reservationDay);
        var failingStore = new FakeQuotaReservationStore
        {
            SettleHandler = (_, _, _, _) => throw new InvalidOperationException("db down"),
        };
        var failingFactory = new TrackingScopeFactory(failingStore);
        var failingMeter = new TelegramInventoryTokenMeter(failingFactory, 100);

        Assert.Equal(
            InventoryTokenSettlementStatus.Failed,
            await failingMeter.SettleAsync(Guid.NewGuid(), admission, 5)
        );
        Assert.Equal(1, failingFactory.DisposedScopeCount);

        using var preCts = new CancellationTokenSource();
        preCts.Cancel();
        var preFactory = new TrackingScopeFactory(new FakeQuotaReservationStore());
        var preMeter = new TelegramInventoryTokenMeter(preFactory, 100);
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            preMeter.SettleAsync(Guid.NewGuid(), admission, 5, preCts.Token)
        );
        Assert.Equal(0, preFactory.CreatedScopeCount);

        using var lateCts = new CancellationTokenSource();
        var lateStore = new FakeQuotaReservationStore
        {
            SettleHandler = (_, _, _, _) =>
            {
                lateCts.Cancel();
                return Task.FromResult(AiQuotaSettlementResult.Settled(5, reservationDay));
            },
        };
        var lateFactory = new TrackingScopeFactory(lateStore);
        var lateMeter = new TelegramInventoryTokenMeter(lateFactory, 100);
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            lateMeter.SettleAsync(Guid.NewGuid(), admission, 5, lateCts.Token)
        );
        Assert.Equal(1, lateFactory.DisposedScopeCount);
    }

    [Fact]
    public async Task ReserveThenSettle_UsesDistinctIndependentScopes()
    {
        var store = new FakeQuotaReservationStore
        {
            ReserveHandler = (_, _, _, _, _, _, _) =>
                Task.FromResult(AiQuotaReservationResult.Granted(10, reservationDay)),
            SettleHandler = (_, _, charged, _) =>
                Task.FromResult(AiQuotaSettlementResult.Settled(charged, reservationDay)),
        };
        var factory = new TrackingScopeFactory(store);
        var meter = new TelegramInventoryTokenMeter(factory, 100);
        var ownerId = Guid.NewGuid();
        var correlationId = Guid.NewGuid();

        var admission = await meter.ReserveAsync(ownerId, correlationId, 10);
        Assert.Equal(1, factory.CreatedScopeCount);
        Assert.Equal(1, factory.DisposedScopeCount);

        var settled = await meter.SettleAsync(ownerId, admission, 7);
        Assert.Equal(InventoryTokenSettlementStatus.Settled, settled);
        Assert.Equal(2, factory.CreatedScopeCount);
        Assert.Equal(2, factory.DisposedScopeCount);
    }

    private sealed class TrackingScopeFactory(IAiQuotaReservationStore store) : IServiceScopeFactory
    {
        public int CreatedScopeCount { get; private set; }

        public int DisposedScopeCount { get; private set; }

        public IServiceScope CreateScope()
        {
            this.CreatedScopeCount++;
            return new TrackingServiceScope(store, () => this.DisposedScopeCount++);
        }
    }

    private sealed class TrackingServiceScope(IAiQuotaReservationStore store, Action onDispose)
        : IServiceScope,
            IAsyncDisposable
    {
        private bool disposed;

        public IServiceProvider ServiceProvider { get; } = new SingleStoreProvider(store);

        public void Dispose()
        {
            if (this.disposed)
            {
                return;
            }

            this.disposed = true;
            onDispose();
        }

        public ValueTask DisposeAsync()
        {
            this.Dispose();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class SingleStoreProvider(IAiQuotaReservationStore store) : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            serviceType == typeof(IAiQuotaReservationStore) ? store : null;
    }

    private sealed class FakeQuotaReservationStore : IAiQuotaReservationStore
    {
        public List<(
            Guid OwnerId,
            Guid AttemptId,
            Guid CorrelationId,
            AiQuotaResource Resource,
            int RequestedUnits,
            int DailyLimit
        )> ReserveCalls { get; } = [];

        public List<(Guid OwnerId, Guid AttemptId, long ChargedUnits)> SettleCalls { get; } = [];

        public Func<
            Guid,
            Guid,
            Guid,
            AiQuotaResource,
            int,
            int,
            CancellationToken,
            Task<AiQuotaReservationResult>
        >? ReserveHandler { get; set; }

        public Func<
            Guid,
            Guid,
            long,
            CancellationToken,
            Task<AiQuotaSettlementResult>
        >? SettleHandler { get; set; }

        public Task<AiQuotaReservationResult> ReserveAsync(
            Guid ownerId,
            Guid attemptId,
            Guid correlationId,
            AiQuotaResource resource,
            int requestedUnits,
            int dailyLimit,
            CancellationToken cancellationToken = default
        )
        {
            this.ReserveCalls.Add(
                (ownerId, attemptId, correlationId, resource, requestedUnits, dailyLimit)
            );
            if (this.ReserveHandler is null)
            {
                throw new InvalidOperationException("ReserveHandler was not configured.");
            }

            return this.ReserveHandler(
                ownerId,
                attemptId,
                correlationId,
                resource,
                requestedUnits,
                dailyLimit,
                cancellationToken
            );
        }

        public Task<AiQuotaSettlementResult> SettleAsync(
            Guid ownerId,
            Guid attemptId,
            long chargedUnits,
            CancellationToken cancellationToken = default
        )
        {
            this.SettleCalls.Add((ownerId, attemptId, chargedUnits));
            if (this.SettleHandler is null)
            {
                throw new InvalidOperationException("SettleHandler was not configured.");
            }

            return this.SettleHandler(ownerId, attemptId, chargedUnits, cancellationToken);
        }
    }
}
