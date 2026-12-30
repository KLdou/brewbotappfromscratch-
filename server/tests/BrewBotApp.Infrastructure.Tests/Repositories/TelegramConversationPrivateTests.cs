using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class TelegramConversationPrivateTests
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
                TelegramConversationPrivateTests.baseTime.AddMinutes(1)
            ),
            Guid.NewGuid(),
            Guid.NewGuid()
        );

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" bot")]
    [InlineData("bot ")]
    [InlineData("bot\0key")]
    public async Task TryAppendPrivateAsync_throws_for_invalid_bot_key_before_any_io(string? botKey)
    {
        using var dbContext = TelegramConversationPrivateTests.CreateUnconnectedContext();
        var unitOfWork = new FakeUnitOfWork();
        var resolver = new SpyIdentityResolver();
        var repository = new TelegramConversationAppendRepository(
            unitOfWork,
            dbContext,
            new FixedTimeProvider(TelegramConversationPrivateTests.baseTime),
            resolver
        );

        await Assert.ThrowsAnyAsync<ArgumentException>(() =>
            repository.TryAppendPrivateAsync(
                botKey!,
                TelegramConversationPrivateTests.CreateValidReceipt()
            )
        );

        Assert.Equal(0, unitOfWork.BeginCalls);
        Assert.Equal(0, resolver.ResolveCalls);
    }

    [Fact]
    public async Task TryAppendPrivateAsync_throws_when_already_canceled_before_any_io()
    {
        using var dbContext = TelegramConversationPrivateTests.CreateUnconnectedContext();
        var unitOfWork = new FakeUnitOfWork();
        var resolver = new SpyIdentityResolver();
        var repository = new TelegramConversationAppendRepository(
            unitOfWork,
            dbContext,
            new FixedTimeProvider(TelegramConversationPrivateTests.baseTime),
            resolver
        );
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.TryAppendPrivateAsync(
                "brewbot",
                TelegramConversationPrivateTests.CreateValidReceipt(),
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
    public async Task TryAppendPrivateAsync_returns_null_for_malformed_receipt_before_any_io(
        string caseName
    )
    {
        var valid = TelegramConversationPrivateTests.CreateValidReceipt();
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

        using var dbContext = TelegramConversationPrivateTests.CreateUnconnectedContext();
        var unitOfWork = new FakeUnitOfWork();
        var resolver = new SpyIdentityResolver();
        var repository = new TelegramConversationAppendRepository(
            unitOfWork,
            dbContext,
            new FixedTimeProvider(TelegramConversationPrivateTests.baseTime),
            resolver
        );

        var result = await repository.TryAppendPrivateAsync("brewbot", receipt!);

        Assert.Null(result);
        Assert.Equal(0, unitOfWork.BeginCalls);
        Assert.Equal(0, resolver.ResolveCalls);
    }

    [Fact]
    public async Task TryAppendPrivateAsync_throws_for_pending_changes_or_pretracked_target_row()
    {
        var receipt = TelegramConversationPrivateTests.CreateValidReceipt();
        var unitOfWork = new FakeUnitOfWork();
        var resolver = new SpyIdentityResolver();

        using (var dirtyContext = TelegramConversationPrivateTests.CreateUnconnectedContext())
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
                        CreatedAt = TelegramConversationPrivateTests.baseTime,
                        UpdatedAt = TelegramConversationPrivateTests.baseTime,
                        ConcurrencyVersion = 1L,
                    }
                );
            var repository = new TelegramConversationAppendRepository(
                unitOfWork,
                dirtyContext,
                new FixedTimeProvider(TelegramConversationPrivateTests.baseTime),
                resolver
            );

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repository.TryAppendPrivateAsync("brewbot", receipt)
            );
        }

        using (var trackedContext = TelegramConversationPrivateTests.CreateUnconnectedContext())
        {
            trackedContext.Attach(
                new TelegramInboxRow
                {
                    Id = receipt.Fence.InboxId,
                    BotKey = "brewbot",
                    UpdateId = 2L,
                    Status = TelegramInboxLeaseTransitions.ClaimedStatus,
                    CreatedAt = TelegramConversationPrivateTests.baseTime,
                    UpdatedAt = TelegramConversationPrivateTests.baseTime,
                    ConcurrencyVersion = 3L,
                }
            );
            var repository = new TelegramConversationAppendRepository(
                unitOfWork,
                trackedContext,
                new FixedTimeProvider(TelegramConversationPrivateTests.baseTime),
                resolver
            );

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repository.TryAppendPrivateAsync("brewbot", receipt)
            );
        }

        Assert.Equal(0, unitOfWork.BeginCalls);
        Assert.Equal(0, resolver.ResolveCalls);
    }

    [Fact]
    public async Task TryAppendPrivateAsync_throws_when_unit_of_work_begins_without_active_db_transaction()
    {
        using var dbContext = TelegramConversationPrivateTests.CreateUnconnectedContext();
        var unitOfWork = new FakeUnitOfWork();
        var resolver = new SpyIdentityResolver();
        var repository = new TelegramConversationAppendRepository(
            unitOfWork,
            dbContext,
            new FixedTimeProvider(TelegramConversationPrivateTests.baseTime),
            resolver
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.TryAppendPrivateAsync(
                "brewbot",
                TelegramConversationPrivateTests.CreateValidReceipt()
            )
        );

        Assert.Equal(1, unitOfWork.BeginCalls);
        Assert.Equal(0, resolver.ResolveCalls);
    }

    [Fact]
    public void Selection_classify_handles_create_reuse_ambiguity_mixed_and_invalid_candidates()
    {
        Assert.Equal(
            TelegramConversationPrivateSelectionOutcome.CreateNew,
            TelegramConversationPrivateSelection.Classify([], out var createId)
        );
        Assert.Null(createId);

        var expectedId = Guid.NewGuid();
        Assert.Equal(
            TelegramConversationPrivateSelectionOutcome.ReuseExisting,
            TelegramConversationPrivateSelection.Classify(
                [new TelegramConversationPrivateCandidate(expectedId, HasOtherUserHistory: false)],
                out var reuseId
            )
        );
        Assert.Equal(expectedId, reuseId);

        Assert.Equal(
            TelegramConversationPrivateSelectionOutcome.Reject,
            TelegramConversationPrivateSelection.Classify(null, out _)
        );
        Assert.Equal(
            TelegramConversationPrivateSelectionOutcome.Reject,
            TelegramConversationPrivateSelection.Classify([null], out _)
        );
        Assert.Equal(
            TelegramConversationPrivateSelectionOutcome.Reject,
            TelegramConversationPrivateSelection.Classify(
                [new TelegramConversationPrivateCandidate(Guid.Empty, HasOtherUserHistory: false)],
                out _
            )
        );
        Assert.Equal(
            TelegramConversationPrivateSelectionOutcome.Reject,
            TelegramConversationPrivateSelection.Classify(
                [new TelegramConversationPrivateCandidate(expectedId, HasOtherUserHistory: true)],
                out _
            )
        );
        Assert.Equal(
            TelegramConversationPrivateSelectionOutcome.Reject,
            TelegramConversationPrivateSelection.Classify(
                [
                    new TelegramConversationPrivateCandidate(
                        Guid.NewGuid(),
                        HasOtherUserHistory: false
                    ),
                    new TelegramConversationPrivateCandidate(
                        Guid.NewGuid(),
                        HasOtherUserHistory: false
                    ),
                ],
                out _
            )
        );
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
