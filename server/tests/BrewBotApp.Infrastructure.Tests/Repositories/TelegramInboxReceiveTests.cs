using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class TelegramInboxReceiveTests
{
    private static readonly DateTimeOffset baseTime = new(2026, 12, 30, 13, 0, 0, TimeSpan.Zero);

    private static BrewBotDbContext CreateUnconnectedContext()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=unused;Username=unused;Password=unused")
            .Options;
        return new BrewBotDbContext(options);
    }

    private static TelegramInboxReceiveRequest ValidRequest() =>
        new(
            BotKey: "primary-bot",
            UpdateId: 42L,
            TelegramUserId: 123456L,
            ChatId: 123456L,
            TelegramMessageId: 99L,
            Text: "Mash temp is 66C"
        );

    [Fact]
    public async Task ReceiveAsync_rejects_null_request_before_db()
    {
        await using var db = TelegramInboxReceiveTests.CreateUnconnectedContext();
        var uow = new RecordingUnitOfWork();
        var receiver = new TelegramInboxReceiver(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxReceiveTests.baseTime)
        );

        await Assert.ThrowsAsync<ArgumentNullException>(() => receiver.ReceiveAsync(null!));
        Assert.Equal(0, uow.BeginTransactionCalls);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" primary-bot")]
    [InlineData("primary-bot ")]
    [InlineData("\tprimary-bot")]
    [InlineData("primary-bot\n")]
    [InlineData("primary\0bot")]
    public async Task ReceiveAsync_rejects_blank_padded_or_nul_bot_key_before_db(string botKey)
    {
        await using var db = TelegramInboxReceiveTests.CreateUnconnectedContext();
        var uow = new RecordingUnitOfWork();
        var receiver = new TelegramInboxReceiver(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxReceiveTests.baseTime)
        );

        var request = TelegramInboxReceiveTests.ValidRequest() with { BotKey = botKey };
        await Assert.ThrowsAsync<ArgumentException>(() => receiver.ReceiveAsync(request));
        Assert.Equal(0, uow.BeginTransactionCalls);
    }

    [Theory]
    [InlineData(-1L)]
    [InlineData(long.MinValue)]
    public async Task ReceiveAsync_rejects_negative_update_id_before_db(long updateId)
    {
        await using var db = TelegramInboxReceiveTests.CreateUnconnectedContext();
        var uow = new RecordingUnitOfWork();
        var receiver = new TelegramInboxReceiver(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxReceiveTests.baseTime)
        );

        var request = TelegramInboxReceiveTests.ValidRequest() with { UpdateId = updateId };
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => receiver.ReceiveAsync(request));
        Assert.Equal(0, uow.BeginTransactionCalls);
    }

    [Theory]
    [InlineData(0L, 0L)]
    [InlineData(-10L, -10L)]
    [InlineData(100L, 0L)]
    [InlineData(100L, -100L)]
    [InlineData(100L, 200L)]
    public async Task ReceiveAsync_rejects_nonpositive_sender_or_mismatched_chat_id_before_db(
        long senderId,
        long chatId
    )
    {
        await using var db = TelegramInboxReceiveTests.CreateUnconnectedContext();
        var uow = new RecordingUnitOfWork();
        var receiver = new TelegramInboxReceiver(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxReceiveTests.baseTime)
        );

        var request = TelegramInboxReceiveTests.ValidRequest() with
        {
            TelegramUserId = senderId,
            ChatId = chatId,
        };
        await Assert.ThrowsAnyAsync<ArgumentException>(() => receiver.ReceiveAsync(request));
        Assert.Equal(0, uow.BeginTransactionCalls);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    public async Task ReceiveAsync_rejects_nonpositive_message_id_before_db(long messageId)
    {
        await using var db = TelegramInboxReceiveTests.CreateUnconnectedContext();
        var uow = new RecordingUnitOfWork();
        var receiver = new TelegramInboxReceiver(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxReceiveTests.baseTime)
        );

        var request = TelegramInboxReceiveTests.ValidRequest() with
        {
            TelegramMessageId = messageId,
        };
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => receiver.ReceiveAsync(request));
        Assert.Equal(0, uow.BeginTransactionCalls);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\r\n\t")]
    [InlineData("hello\0world")]
    public async Task ReceiveAsync_rejects_blank_or_nul_text_before_db(string text)
    {
        await using var db = TelegramInboxReceiveTests.CreateUnconnectedContext();
        var uow = new RecordingUnitOfWork();
        var receiver = new TelegramInboxReceiver(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxReceiveTests.baseTime)
        );

        var request = TelegramInboxReceiveTests.ValidRequest() with { Text = text };
        await Assert.ThrowsAsync<ArgumentException>(() => receiver.ReceiveAsync(request));
        Assert.Equal(0, uow.BeginTransactionCalls);
    }

    [Fact]
    public async Task ReceiveAsync_propagates_precanceled_token_before_db()
    {
        await using var db = TelegramInboxReceiveTests.CreateUnconnectedContext();
        var uow = new RecordingUnitOfWork();
        var receiver = new TelegramInboxReceiver(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxReceiveTests.baseTime)
        );

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            receiver.ReceiveAsync(TelegramInboxReceiveTests.ValidRequest(), cts.Token)
        );
        Assert.Equal(0, uow.BeginTransactionCalls);
    }

    [Fact]
    public async Task ReceiveAsync_refuses_dirty_change_tracker_even_when_auto_detect_disabled()
    {
        await using var db = TelegramInboxReceiveTests.CreateUnconnectedContext();
        var existing = new TelegramInboxRow
        {
            Id = Guid.NewGuid(),
            BotKey = "primary-bot",
            UpdateId = 1L,
            Status = TelegramInboxLeaseTransitions.ReceivedStatus,
            CreatedAt = TelegramInboxReceiveTests.baseTime,
            UpdatedAt = TelegramInboxReceiveTests.baseTime,
            ConcurrencyVersion = 1L,
        };
        db.Attach(existing);
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        existing.Attempts = 1;

        var uow = new RecordingUnitOfWork();
        var receiver = new TelegramInboxReceiver(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxReceiveTests.baseTime)
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            receiver.ReceiveAsync(TelegramInboxReceiveTests.ValidRequest())
        );
        Assert.Equal(0, uow.BeginTransactionCalls);
    }

    [Fact]
    public async Task ReceiveAsync_requires_active_transaction_on_issuing_context()
    {
        await using var db = TelegramInboxReceiveTests.CreateUnconnectedContext();
        var uow = new RecordingUnitOfWork();
        var receiver = new TelegramInboxReceiver(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxReceiveTests.baseTime)
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            receiver.ReceiveAsync(TelegramInboxReceiveTests.ValidRequest())
        );
        Assert.Equal(1, uow.BeginTransactionCalls);
    }

    [Fact]
    public async Task ReceiveAsync_propagates_database_errors_from_unit_of_work()
    {
        await using var db = TelegramInboxReceiveTests.CreateUnconnectedContext();
        var expected = new InvalidOperationException("simulated db failure");
        var uow = new RecordingUnitOfWork(beginException: expected);
        var receiver = new TelegramInboxReceiver(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxReceiveTests.baseTime)
        );

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            receiver.ReceiveAsync(TelegramInboxReceiveTests.ValidRequest())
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
