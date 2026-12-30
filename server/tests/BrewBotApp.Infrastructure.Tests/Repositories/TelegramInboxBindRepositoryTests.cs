using System.Text.Json;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class TelegramInboxBindRepositoryTests
{
    private static readonly DateTimeOffset baseTime = new(2026, 12, 30, 16, 0, 0, TimeSpan.Zero);

    private static BrewBotDbContext CreateUnconnectedContext()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=unused;Username=unused;Password=unused")
            .Options;
        return new BrewBotDbContext(options);
    }

    private static TelegramInboxLeaseFence CreateValidFence(Guid? inboxId = null) =>
        new(
            inboxId ?? Guid.NewGuid(),
            Guid.NewGuid(),
            2L,
            TelegramInboxBindRepositoryTests.baseTime.AddMinutes(1)
        );

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" primary-bot")]
    [InlineData("primary-bot ")]
    [InlineData("\tprimary-bot")]
    [InlineData("primary-bot\n")]
    [InlineData("primary\0bot")]
    public async Task TryBindAsync_rejects_null_blank_padded_or_nul_bot_key_before_db(
        string? botKey
    )
    {
        await using var db = TelegramInboxBindRepositoryTests.CreateUnconnectedContext();
        var uow = new RecordingUnitOfWork();
        var resolver = new RecordingIdentityResolver();
        var repository = new TelegramInboxBindRepository(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxBindRepositoryTests.baseTime),
            resolver
        );

        await Assert.ThrowsAnyAsync<ArgumentException>(() =>
            repository.TryBindAsync(botKey!, TelegramInboxBindRepositoryTests.CreateValidFence())
        );
        Assert.Equal(0, uow.BeginTransactionCalls);
        Assert.Equal(0, resolver.ResolveCalls);
    }

    [Fact]
    public async Task TryBindAsync_rejects_null_fence_before_db()
    {
        await using var db = TelegramInboxBindRepositoryTests.CreateUnconnectedContext();
        var uow = new RecordingUnitOfWork();
        var resolver = new RecordingIdentityResolver();
        var repository = new TelegramInboxBindRepository(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxBindRepositoryTests.baseTime),
            resolver
        );

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repository.TryBindAsync("primary-bot", null!)
        );
        Assert.Equal(0, uow.BeginTransactionCalls);
        Assert.Equal(0, resolver.ResolveCalls);
    }

    [Fact]
    public async Task TryBindAsync_rejects_invalid_fence_fields_before_db()
    {
        await using var db = TelegramInboxBindRepositoryTests.CreateUnconnectedContext();
        var uow = new RecordingUnitOfWork();
        var resolver = new RecordingIdentityResolver();
        var repository = new TelegramInboxBindRepository(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxBindRepositoryTests.baseTime),
            resolver
        );

        var invalidFences = new[]
        {
            new TelegramInboxLeaseFence(
                Guid.Empty,
                Guid.NewGuid(),
                2L,
                TelegramInboxBindRepositoryTests.baseTime.AddMinutes(1)
            ),
            new TelegramInboxLeaseFence(
                Guid.NewGuid(),
                Guid.Empty,
                2L,
                TelegramInboxBindRepositoryTests.baseTime.AddMinutes(1)
            ),
            new TelegramInboxLeaseFence(
                Guid.NewGuid(),
                Guid.NewGuid(),
                0L,
                TelegramInboxBindRepositoryTests.baseTime.AddMinutes(1)
            ),
            new TelegramInboxLeaseFence(
                Guid.NewGuid(),
                Guid.NewGuid(),
                -5L,
                TelegramInboxBindRepositoryTests.baseTime.AddMinutes(1)
            ),
            new TelegramInboxLeaseFence(
                Guid.NewGuid(),
                Guid.NewGuid(),
                2L,
                new DateTimeOffset(2026, 12, 30, 19, 1, 0, TimeSpan.FromHours(3))
            ),
        };

        foreach (var invalidFence in invalidFences)
        {
            await Assert.ThrowsAnyAsync<ArgumentException>(() =>
                repository.TryBindAsync("primary-bot", invalidFence)
            );
        }

        Assert.Equal(0, uow.BeginTransactionCalls);
        Assert.Equal(0, resolver.ResolveCalls);
    }

    [Fact]
    public async Task TryBindAsync_propagates_precanceled_token_before_db()
    {
        await using var db = TelegramInboxBindRepositoryTests.CreateUnconnectedContext();
        var uow = new RecordingUnitOfWork();
        var resolver = new RecordingIdentityResolver();
        var repository = new TelegramInboxBindRepository(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxBindRepositoryTests.baseTime),
            resolver
        );

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.TryBindAsync(
                "primary-bot",
                TelegramInboxBindRepositoryTests.CreateValidFence(),
                cts.Token
            )
        );
        Assert.Equal(0, uow.BeginTransactionCalls);
        Assert.Equal(0, resolver.ResolveCalls);
    }

    [Fact]
    public async Task TryBindAsync_refuses_dirty_change_tracker_even_when_auto_detect_disabled_without_disposing_caller_json()
    {
        await using var db = TelegramInboxBindRepositoryTests.CreateUnconnectedContext();
        using var callerPayload = JsonDocument.Parse("""{"message_id": 1}""");
        var unrelated = new TelegramInboxRow
        {
            Id = Guid.NewGuid(),
            BotKey = "primary-bot",
            UpdateId = 1L,
            Status = TelegramInboxLeaseTransitions.ReceivedStatus,
            RawUpdate = callerPayload,
            CreatedAt = TelegramInboxBindRepositoryTests.baseTime,
            UpdatedAt = TelegramInboxBindRepositoryTests.baseTime,
            ConcurrencyVersion = 1L,
        };
        db.Attach(unrelated);
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        unrelated.Attempts = 1;

        var uow = new RecordingUnitOfWork();
        var resolver = new RecordingIdentityResolver();
        var repository = new TelegramInboxBindRepository(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxBindRepositoryTests.baseTime),
            resolver
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.TryBindAsync(
                "primary-bot",
                TelegramInboxBindRepositoryTests.CreateValidFence()
            )
        );
        Assert.Equal(0, uow.BeginTransactionCalls);
        Assert.Equal(0, resolver.ResolveCalls);
        Assert.Equal(JsonValueKind.Object, callerPayload.RootElement.ValueKind);
    }

    [Fact]
    public async Task TryBindAsync_refuses_pretracked_target_even_when_unchanged_without_disposing_caller_json()
    {
        await using var db = TelegramInboxBindRepositoryTests.CreateUnconnectedContext();
        using var callerPayload = JsonDocument.Parse("""{"message_id": 2}""");
        var targetId = Guid.NewGuid();
        var target = new TelegramInboxRow
        {
            Id = targetId,
            BotKey = "primary-bot",
            UpdateId = 2L,
            Status = TelegramInboxLeaseTransitions.ClaimedStatus,
            RawUpdate = callerPayload,
            CreatedAt = TelegramInboxBindRepositoryTests.baseTime,
            UpdatedAt = TelegramInboxBindRepositoryTests.baseTime,
            ConcurrencyVersion = 2L,
        };
        db.Attach(target);

        var uow = new RecordingUnitOfWork();
        var resolver = new RecordingIdentityResolver();
        var repository = new TelegramInboxBindRepository(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxBindRepositoryTests.baseTime),
            resolver
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.TryBindAsync(
                "primary-bot",
                TelegramInboxBindRepositoryTests.CreateValidFence(targetId)
            )
        );
        Assert.Equal(0, uow.BeginTransactionCalls);
        Assert.Equal(0, resolver.ResolveCalls);
        Assert.Equal(JsonValueKind.Object, callerPayload.RootElement.ValueKind);
    }

    [Fact]
    public async Task TryBindAsync_requires_active_transaction_on_issuing_context()
    {
        await using var db = TelegramInboxBindRepositoryTests.CreateUnconnectedContext();
        var uow = new RecordingUnitOfWork();
        var resolver = new RecordingIdentityResolver();
        var repository = new TelegramInboxBindRepository(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxBindRepositoryTests.baseTime),
            resolver
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.TryBindAsync(
                "primary-bot",
                TelegramInboxBindRepositoryTests.CreateValidFence()
            )
        );
        Assert.Equal(1, uow.BeginTransactionCalls);
        Assert.Equal(0, resolver.ResolveCalls);
    }

    [Fact]
    public async Task TryBindAsync_propagates_database_errors_from_unit_of_work()
    {
        await using var db = TelegramInboxBindRepositoryTests.CreateUnconnectedContext();
        var expected = new InvalidOperationException("simulated db failure");
        var uow = new RecordingUnitOfWork(beginException: expected);
        var resolver = new RecordingIdentityResolver();
        var repository = new TelegramInboxBindRepository(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxBindRepositoryTests.baseTime),
            resolver
        );

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.TryBindAsync(
                "primary-bot",
                TelegramInboxBindRepositoryTests.CreateValidFence()
            )
        );
        Assert.Same(expected, actual);
        Assert.Equal(1, uow.BeginTransactionCalls);
        Assert.Equal(0, resolver.ResolveCalls);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class RecordingIdentityResolver : ITelegramIdentityResolver
    {
        public int ResolveCalls { get; private set; }

        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        )
        {
            this.ResolveCalls++;
            return Task.FromResult<TelegramIdentityLink?>(null);
        }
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
