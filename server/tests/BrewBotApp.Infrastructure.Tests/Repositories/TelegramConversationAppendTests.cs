using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class TelegramConversationAppendTests
{
    private static readonly DateTimeOffset baseTime = new(2026, 12, 30, 17, 0, 0, TimeSpan.Zero);

    private static BrewBotDbContext CreateUnconnectedContext()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=unused;Username=unused;Password=unused")
            .Options;
        return new BrewBotDbContext(options);
    }

    private static TelegramInboxBindReceipt CreateValidReceipt(Guid? inboxId = null) =>
        new(
            new TelegramInboxLeaseFence(
                inboxId ?? Guid.NewGuid(),
                Guid.NewGuid(),
                3L,
                TelegramConversationAppendTests.baseTime.AddMinutes(1)
            ),
            Guid.NewGuid(),
            Guid.NewGuid()
        );

    [Fact]
    public void Constructor_throws_for_null_dependencies()
    {
        using var dbContext = TelegramConversationAppendTests.CreateUnconnectedContext();
        var unitOfWork = new FakeUnitOfWork();
        var timeProvider = new FixedTimeProvider(TelegramConversationAppendTests.baseTime);
        var resolver = new SpyIdentityResolver();

        Assert.Throws<ArgumentNullException>(() =>
            new TelegramConversationAppendRepository(null!, dbContext, timeProvider, resolver)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new TelegramConversationAppendRepository(unitOfWork, null!, timeProvider, resolver)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new TelegramConversationAppendRepository(unitOfWork, dbContext, null!, resolver)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new TelegramConversationAppendRepository(unitOfWork, dbContext, timeProvider, null!)
        );
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" bot")]
    [InlineData("bot ")]
    [InlineData("bot\0key")]
    public async Task TryAppendAsync_throws_for_invalid_bot_key_before_any_io(string? botKey)
    {
        using var dbContext = TelegramConversationAppendTests.CreateUnconnectedContext();
        var unitOfWork = new FakeUnitOfWork();
        var resolver = new SpyIdentityResolver();
        var repository = new TelegramConversationAppendRepository(
            unitOfWork,
            dbContext,
            new FixedTimeProvider(TelegramConversationAppendTests.baseTime),
            resolver
        );

        await Assert.ThrowsAnyAsync<ArgumentException>(() =>
            repository.TryAppendAsync(
                botKey!,
                TelegramConversationAppendTests.CreateValidReceipt(),
                Guid.NewGuid()
            )
        );

        Assert.Equal(0, unitOfWork.BeginCalls);
        Assert.Equal(0, resolver.ResolveCalls);
    }

    [Fact]
    public async Task TryAppendAsync_throws_for_empty_conversation_id_before_any_io()
    {
        using var dbContext = TelegramConversationAppendTests.CreateUnconnectedContext();
        var unitOfWork = new FakeUnitOfWork();
        var resolver = new SpyIdentityResolver();
        var repository = new TelegramConversationAppendRepository(
            unitOfWork,
            dbContext,
            new FixedTimeProvider(TelegramConversationAppendTests.baseTime),
            resolver
        );

        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.TryAppendAsync(
                "brewbot",
                TelegramConversationAppendTests.CreateValidReceipt(),
                Guid.Empty
            )
        );

        Assert.Equal(0, unitOfWork.BeginCalls);
        Assert.Equal(0, resolver.ResolveCalls);
    }

    [Fact]
    public async Task TryAppendAsync_throws_when_already_canceled_before_any_io()
    {
        using var dbContext = TelegramConversationAppendTests.CreateUnconnectedContext();
        var unitOfWork = new FakeUnitOfWork();
        var resolver = new SpyIdentityResolver();
        var repository = new TelegramConversationAppendRepository(
            unitOfWork,
            dbContext,
            new FixedTimeProvider(TelegramConversationAppendTests.baseTime),
            resolver
        );
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.TryAppendAsync(
                "brewbot",
                TelegramConversationAppendTests.CreateValidReceipt(),
                Guid.NewGuid(),
                cts.Token
            )
        );

        Assert.Equal(0, unitOfWork.BeginCalls);
        Assert.Equal(0, resolver.ResolveCalls);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("null-fence")]
    [InlineData("empty-inbox")]
    [InlineData("empty-lease")]
    [InlineData("zero-version")]
    [InlineData("non-utc")]
    [InlineData("empty-owner")]
    [InlineData("empty-identity")]
    public async Task TryAppendAsync_returns_null_for_malformed_receipt_before_any_io(
        string caseName
    )
    {
        var valid = TelegramConversationAppendTests.CreateValidReceipt();
        TelegramInboxBindReceipt? receipt = caseName switch
        {
            "null" => null,
            "null-fence" => valid with { Fence = null! },
            "empty-inbox" => valid with { Fence = valid.Fence with { InboxId = Guid.Empty } },
            "empty-lease" => valid with { Fence = valid.Fence with { LeaseToken = Guid.Empty } },
            "zero-version" => valid with { Fence = valid.Fence with { ConcurrencyVersion = 0L } },
            "non-utc" => valid with
            {
                Fence = valid.Fence with
                {
                    LeaseUntil = new DateTimeOffset(2026, 12, 30, 17, 5, 0, TimeSpan.FromHours(1)),
                },
            },
            "empty-owner" => valid with { VerifiedOwnerUserId = Guid.Empty },
            "empty-identity" => valid with { IdentityId = Guid.Empty },
            _ => throw new InvalidOperationException($"Unknown case '{caseName}'."),
        };

        using var dbContext = TelegramConversationAppendTests.CreateUnconnectedContext();
        var unitOfWork = new FakeUnitOfWork();
        var resolver = new SpyIdentityResolver();
        var repository = new TelegramConversationAppendRepository(
            unitOfWork,
            dbContext,
            new FixedTimeProvider(TelegramConversationAppendTests.baseTime),
            resolver
        );

        var result = await repository.TryAppendAsync("brewbot", receipt!, Guid.NewGuid());

        Assert.Null(result);
        Assert.Equal(0, unitOfWork.BeginCalls);
        Assert.Equal(0, resolver.ResolveCalls);
    }

    [Fact]
    public async Task TryAppendAsync_throws_for_pending_changes_or_pretracked_target_row()
    {
        var receipt = TelegramConversationAppendTests.CreateValidReceipt();
        var unitOfWork = new FakeUnitOfWork();
        var resolver = new SpyIdentityResolver();

        using (var dirtyContext = TelegramConversationAppendTests.CreateUnconnectedContext())
        {
            dirtyContext
                .Set<TelegramInboxRow>()
                .Add(
                    new TelegramInboxRow
                    {
                        Id = Guid.NewGuid(),
                        BotKey = "other",
                        UpdateId = 1L,
                        Status = TelegramInboxLeaseTransitions.ReceivedStatus,
                        CreatedAt = TelegramConversationAppendTests.baseTime,
                        UpdatedAt = TelegramConversationAppendTests.baseTime,
                        ConcurrencyVersion = 1L,
                    }
                );
            var repository = new TelegramConversationAppendRepository(
                unitOfWork,
                dirtyContext,
                new FixedTimeProvider(TelegramConversationAppendTests.baseTime),
                resolver
            );

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repository.TryAppendAsync("brewbot", receipt, Guid.NewGuid())
            );
        }

        using (var trackedContext = TelegramConversationAppendTests.CreateUnconnectedContext())
        {
            trackedContext.Attach(
                new TelegramInboxRow
                {
                    Id = receipt.Fence.InboxId,
                    BotKey = "brewbot",
                    UpdateId = 2L,
                    Status = TelegramInboxLeaseTransitions.ClaimedStatus,
                    CreatedAt = TelegramConversationAppendTests.baseTime,
                    UpdatedAt = TelegramConversationAppendTests.baseTime,
                    ConcurrencyVersion = 3L,
                }
            );
            var repository = new TelegramConversationAppendRepository(
                unitOfWork,
                trackedContext,
                new FixedTimeProvider(TelegramConversationAppendTests.baseTime),
                resolver
            );

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repository.TryAppendAsync("brewbot", receipt, Guid.NewGuid())
            );
        }

        Assert.Equal(0, unitOfWork.BeginCalls);
        Assert.Equal(0, resolver.ResolveCalls);
    }

    [Fact]
    public async Task TryAppendAsync_throws_when_unit_of_work_begins_without_active_db_transaction()
    {
        using var dbContext = TelegramConversationAppendTests.CreateUnconnectedContext();
        var unitOfWork = new FakeUnitOfWork();
        var resolver = new SpyIdentityResolver();
        var repository = new TelegramConversationAppendRepository(
            unitOfWork,
            dbContext,
            new FixedTimeProvider(TelegramConversationAppendTests.baseTime),
            resolver
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.TryAppendAsync(
                "brewbot",
                TelegramConversationAppendTests.CreateValidReceipt(),
                Guid.NewGuid()
            )
        );

        Assert.Equal(1, unitOfWork.BeginCalls);
        Assert.Equal(0, resolver.ResolveCalls);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class SpyIdentityResolver : ITelegramIdentityResolver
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

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int BeginCalls { get; private set; }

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

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        )
        {
            this.BeginCalls++;
            return Task.FromResult<IUnitOfWorkTransaction>(new FakeTransaction());
        }

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeTransaction : IUnitOfWorkTransaction
    {
        public Task CommitAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> TryCommitBeforeAsync(
            DateTimeOffset expiresAtUtc,
            TimeProvider timeProvider,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task RollbackAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task RollbackCleanAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
