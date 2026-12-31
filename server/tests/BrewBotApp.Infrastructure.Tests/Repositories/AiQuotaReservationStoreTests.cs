using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class AiQuotaReservationStoreTests
{
    [Fact]
    public void Result_factories_enforce_grant_and_redaction_invariants()
    {
        var day = new DateOnly(2026, 12, 31);
        var granted = AiQuotaReservationResult.Granted(7, day);
        Assert.True(granted.IsGranted);
        Assert.Equal(AiQuotaReservationStatus.Granted, granted.Status);
        Assert.Equal(7, granted.GrantedUnits);
        Assert.Equal(day, granted.UsageDay);

        Assert.Throws<ArgumentOutOfRangeException>(() => AiQuotaReservationResult.Granted(0, day));
        Assert.Throws<ArgumentOutOfRangeException>(() => AiQuotaReservationResult.Granted(-1, day));

        var exhausted = AiQuotaReservationResult.DeniedExhausted(day);
        Assert.False(exhausted.IsGranted);
        Assert.Equal(0, exhausted.GrantedUnits);
        Assert.Equal(day, exhausted.UsageDay);

        var conflict = AiQuotaReservationResult.AttemptConflict();
        Assert.False(conflict.IsGranted);
        Assert.Equal(0, conflict.GrantedUnits);
        Assert.Null(conflict.UsageDay);

        var missingOwner = AiQuotaReservationResult.OwnerNotFound();
        Assert.False(missingOwner.IsGranted);
        Assert.Equal(0, missingOwner.GrantedUnits);
        Assert.Null(missingOwner.UsageDay);

        var settled = AiQuotaSettlementResult.Settled(0, day);
        Assert.Equal(AiQuotaSettlementStatus.Settled, settled.Status);
        Assert.Equal(0L, settled.ChargedUnits);
        Assert.Equal(day, settled.UsageDay);

        Assert.Throws<ArgumentOutOfRangeException>(() => AiQuotaSettlementResult.Settled(-1, day));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AiQuotaSettlementResult.AlreadySettled(-1, day)
        );

        var settlementConflict = AiQuotaSettlementResult.Conflict();
        Assert.Equal(AiQuotaSettlementStatus.Conflict, settlementConflict.Status);
        Assert.Null(settlementConflict.ChargedUnits);
        Assert.Null(settlementConflict.UsageDay);

        var settlementNotFound = AiQuotaSettlementResult.NotFound();
        Assert.Equal(AiQuotaSettlementStatus.NotFound, settlementNotFound.Status);
        Assert.Null(settlementNotFound.ChargedUnits);
        Assert.Null(settlementNotFound.UsageDay);
    }

    [Theory]
    [InlineData(true, false, false, (int)AiQuotaResource.Tokens, 10, 100)]
    [InlineData(false, true, false, (int)AiQuotaResource.Tokens, 10, 100)]
    [InlineData(false, false, true, (int)AiQuotaResource.Tokens, 10, 100)]
    public async Task Reserve_rejects_empty_identifiers(
        bool emptyOwner,
        bool emptyAttempt,
        bool emptyCorrelation,
        int resourceValue,
        int requested,
        int dailyLimit
    )
    {
        var (store, context) = CreateOfflineStore();
        await using var _ = context;

        await Assert.ThrowsAsync<ArgumentException>(() =>
            store.ReserveAsync(
                emptyOwner ? Guid.Empty : Guid.NewGuid(),
                emptyAttempt ? Guid.Empty : Guid.NewGuid(),
                emptyCorrelation ? Guid.Empty : Guid.NewGuid(),
                (AiQuotaResource)resourceValue,
                requested,
                dailyLimit
            )
        );
    }

    [Theory]
    [InlineData(0, 10, 100)]
    [InlineData(99, 10, 100)]
    [InlineData((int)AiQuotaResource.Tokens, 0, 100)]
    [InlineData((int)AiQuotaResource.Tokens, -5, 100)]
    [InlineData((int)AiQuotaResource.AudioSeconds, 10, 0)]
    [InlineData((int)AiQuotaResource.AudioSeconds, 10, -10)]
    public async Task Reserve_rejects_undefined_resource_and_nonpositive_limits(
        int resourceValue,
        int requested,
        int dailyLimit
    )
    {
        var (store, context) = CreateOfflineStore();
        await using var _ = context;

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            store.ReserveAsync(
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                (AiQuotaResource)resourceValue,
                requested,
                dailyLimit
            )
        );
    }

    [Fact]
    public async Task Settle_rejects_empty_identifiers_and_negative_charged_units()
    {
        var (store, context) = CreateOfflineStore();
        await using var _ = context;

        await Assert.ThrowsAsync<ArgumentException>(() =>
            store.SettleAsync(Guid.Empty, Guid.NewGuid(), 0)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            store.SettleAsync(Guid.NewGuid(), Guid.Empty, 0)
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            store.SettleAsync(Guid.NewGuid(), Guid.NewGuid(), -1)
        );
    }

    [Fact]
    public async Task Reserve_and_settle_honor_precancelled_token_and_reject_dirty_context()
    {
        var (store, context) = CreateOfflineStore();
        await using var _ = context;
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            store.ReserveAsync(
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                AiQuotaResource.Tokens,
                5,
                10,
                cts.Token
            )
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            store.SettleAsync(Guid.NewGuid(), Guid.NewGuid(), 5, cts.Token)
        );

        var attemptId = Guid.NewGuid();
        var pendingRow = new AiQuotaReservationRow
        {
            Id = attemptId,
            UserId = Guid.NewGuid(),
            CorrelationId = Guid.NewGuid(),
            UsageDay = new DateOnly(2026, 12, 31),
            Resource = "Tokens",
            ReservedUnits = 5,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            ConcurrencyVersion = 1,
        };
        context.Set<AiQuotaReservationRow>().Add(pendingRow);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.ReserveAsync(
                pendingRow.UserId,
                attemptId,
                pendingRow.CorrelationId,
                AiQuotaResource.Tokens,
                5,
                10
            )
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.SettleAsync(pendingRow.UserId, attemptId, 5)
        );
    }

    [Fact]
    public async Task Settle_rejects_already_tracked_unchanged_reservation_row()
    {
        var (store, context) = CreateOfflineStore();
        await using var _ = context;
        var attemptId = Guid.NewGuid();
        var row = new AiQuotaReservationRow
        {
            Id = attemptId,
            UserId = Guid.NewGuid(),
            CorrelationId = Guid.NewGuid(),
            UsageDay = new DateOnly(2026, 12, 31),
            Resource = "Tokens",
            ReservedUnits = 5,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            ConcurrencyVersion = 1,
        };
        context.Attach(row);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.SettleAsync(row.UserId, attemptId, 5)
        );
    }

    private static (AiQuotaReservationStore Store, BrewBotDbContext Context) CreateOfflineStore()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(
                "Host=localhost;Database=ai_quota_offline_only;Username=unused;Password=unused"
            )
            .Options;
        var clock = new FixedTimeProvider(
            new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero)
        );
        var context = new BrewBotDbContext(options, clock);
        var uow = new EfUnitOfWork(context, clock);
        return (new AiQuotaReservationStore(uow, context, clock), context);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
