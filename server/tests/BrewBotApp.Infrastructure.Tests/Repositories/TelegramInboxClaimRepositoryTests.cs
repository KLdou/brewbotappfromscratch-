using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class TelegramInboxClaimRepositoryTests
{
    private static readonly DateTimeOffset baseTime = new(2026, 12, 30, 15, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan defaultLeaseDuration = TimeSpan.FromMinutes(1);

    private static BrewBotDbContext CreateUnconnectedContext()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=unused;Username=unused;Password=unused")
            .Options;
        return new BrewBotDbContext(options);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" primary-bot")]
    [InlineData("primary-bot ")]
    [InlineData("\tprimary-bot")]
    [InlineData("primary-bot\n")]
    [InlineData("primary\0bot")]
    public async Task TryClaimAsync_rejects_null_blank_padded_or_nul_bot_key_before_db(
        string? botKey
    )
    {
        await using var db = TelegramInboxClaimRepositoryTests.CreateUnconnectedContext();
        var uow = new RecordingUnitOfWork();
        var repository = new TelegramInboxClaimRepository(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxClaimRepositoryTests.baseTime)
        );

        await Assert.ThrowsAnyAsync<ArgumentException>(() =>
            repository.TryClaimAsync(
                botKey!,
                Guid.NewGuid(),
                TelegramInboxClaimRepositoryTests.defaultLeaseDuration
            )
        );
        Assert.Equal(0, uow.BeginTransactionCalls);
    }

    [Fact]
    public async Task TryClaimAsync_rejects_empty_inbox_id_before_db()
    {
        await using var db = TelegramInboxClaimRepositoryTests.CreateUnconnectedContext();
        var uow = new RecordingUnitOfWork();
        var repository = new TelegramInboxClaimRepository(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxClaimRepositoryTests.baseTime)
        );

        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.TryClaimAsync(
                "primary-bot",
                Guid.Empty,
                TelegramInboxClaimRepositoryTests.defaultLeaseDuration
            )
        );
        Assert.Equal(0, uow.BeginTransactionCalls);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    [InlineData(-50_000_000L)]
    [InlineData(1L)]
    [InlineData(9L)]
    public async Task TryClaimAsync_rejects_nonpositive_or_submicrosecond_lease_duration_before_db(
        long ticks
    )
    {
        await using var db = TelegramInboxClaimRepositoryTests.CreateUnconnectedContext();
        var uow = new RecordingUnitOfWork();
        var repository = new TelegramInboxClaimRepository(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxClaimRepositoryTests.baseTime)
        );

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repository.TryClaimAsync("primary-bot", Guid.NewGuid(), TimeSpan.FromTicks(ticks))
        );
        Assert.Equal(0, uow.BeginTransactionCalls);
    }

    [Fact]
    public async Task TryClaimAsync_propagates_precanceled_token_before_db()
    {
        await using var db = TelegramInboxClaimRepositoryTests.CreateUnconnectedContext();
        var uow = new RecordingUnitOfWork();
        var repository = new TelegramInboxClaimRepository(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxClaimRepositoryTests.baseTime)
        );

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.TryClaimAsync(
                "primary-bot",
                Guid.NewGuid(),
                TelegramInboxClaimRepositoryTests.defaultLeaseDuration,
                cts.Token
            )
        );
        Assert.Equal(0, uow.BeginTransactionCalls);
    }

    [Fact]
    public async Task TryClaimAsync_refuses_dirty_change_tracker_even_when_auto_detect_disabled()
    {
        await using var db = TelegramInboxClaimRepositoryTests.CreateUnconnectedContext();
        var unrelated = new TelegramInboxRow
        {
            Id = Guid.NewGuid(),
            BotKey = "primary-bot",
            UpdateId = 1L,
            Status = TelegramInboxLeaseTransitions.ReceivedStatus,
            CreatedAt = TelegramInboxClaimRepositoryTests.baseTime,
            UpdatedAt = TelegramInboxClaimRepositoryTests.baseTime,
            ConcurrencyVersion = 1L,
        };
        db.Attach(unrelated);
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        unrelated.Attempts = 1;

        var uow = new RecordingUnitOfWork();
        var repository = new TelegramInboxClaimRepository(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxClaimRepositoryTests.baseTime)
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.TryClaimAsync(
                "primary-bot",
                Guid.NewGuid(),
                TelegramInboxClaimRepositoryTests.defaultLeaseDuration
            )
        );
        Assert.Equal(0, uow.BeginTransactionCalls);
    }

    [Fact]
    public async Task TryClaimAsync_refuses_pretracked_target_even_when_unchanged()
    {
        await using var db = TelegramInboxClaimRepositoryTests.CreateUnconnectedContext();
        var targetId = Guid.NewGuid();
        var target = new TelegramInboxRow
        {
            Id = targetId,
            BotKey = "primary-bot",
            UpdateId = 2L,
            Status = TelegramInboxLeaseTransitions.ReceivedStatus,
            CreatedAt = TelegramInboxClaimRepositoryTests.baseTime,
            UpdatedAt = TelegramInboxClaimRepositoryTests.baseTime,
            ConcurrencyVersion = 1L,
        };
        db.Attach(target);

        var uow = new RecordingUnitOfWork();
        var repository = new TelegramInboxClaimRepository(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxClaimRepositoryTests.baseTime)
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.TryClaimAsync(
                "primary-bot",
                targetId,
                TelegramInboxClaimRepositoryTests.defaultLeaseDuration
            )
        );
        Assert.Equal(0, uow.BeginTransactionCalls);
    }

    [Fact]
    public async Task TryClaimAsync_requires_active_transaction_on_issuing_context()
    {
        await using var db = TelegramInboxClaimRepositoryTests.CreateUnconnectedContext();
        var uow = new RecordingUnitOfWork();
        var repository = new TelegramInboxClaimRepository(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxClaimRepositoryTests.baseTime)
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.TryClaimAsync(
                "primary-bot",
                Guid.NewGuid(),
                TelegramInboxClaimRepositoryTests.defaultLeaseDuration
            )
        );
        Assert.Equal(1, uow.BeginTransactionCalls);
    }

    [Fact]
    public async Task TryClaimAsync_propagates_database_errors_from_unit_of_work()
    {
        await using var db = TelegramInboxClaimRepositoryTests.CreateUnconnectedContext();
        var expected = new InvalidOperationException("simulated db failure");
        var uow = new RecordingUnitOfWork(beginException: expected);
        var repository = new TelegramInboxClaimRepository(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxClaimRepositoryTests.baseTime)
        );

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.TryClaimAsync(
                "primary-bot",
                Guid.NewGuid(),
                TelegramInboxClaimRepositoryTests.defaultLeaseDuration
            )
        );
        Assert.Same(expected, actual);
        Assert.Equal(1, uow.BeginTransactionCalls);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class RecordingUnitOfWork(Exception? beginException = null) : IUnitOfWork
    {
        public int BeginTransactionCalls { get; private set; }

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        )
        {
            this.BeginTransactionCalls++;
            if (beginException is not null)
            {
                return Task.FromException<IUnitOfWorkTransaction>(beginException);
            }

            return Task.FromResult<IUnitOfWorkTransaction>(new DummyTransaction());
        }

        public IRepository<T> GetRepository<T>()
            where T : class => throw new NotSupportedException();

        public IQueryable<T> GetTable<T>()
            where T : class => throw new NotSupportedException();

        public void Add<T>(T entity)
            where T : class => throw new NotSupportedException();

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class => throw new NotSupportedException();

        public void Remove<T>(T entity)
            where T : class => throw new NotSupportedException();

        public void RemoveRange<T>(IEnumerable<T> entities)
            where T : class => throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class DummyTransaction : IUnitOfWorkTransaction
    {
        public Task CommitAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task RollbackCleanAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
