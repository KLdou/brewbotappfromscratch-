using BrewBotApp.Infrastructure.Persistence;

namespace BrewBotApp.Infrastructure.Tests.Persistence;

public sealed class UnitOfWorkRegistrationTests
{
    private sealed class TestEntity
    {
        public Guid Id { get; init; } = Guid.NewGuid();
    }

    private sealed class RegistrationRecordingSession : IUnitOfWorkSession
    {
        public bool HasQueryFault { get; set; }
        public List<object> Added { get; } = [];
        public List<object> Removed { get; } = [];
        public int FlushCount { get; private set; }
        public int CommitCount { get; private set; }
        public TaskCompletionSource FlushStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource FlushGate { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool HoldFlush { get; init; }
        public Exception? FlushException { get; init; }

        public IQueryable<T> GetTable<T>()
            where T : class => Array.Empty<T>().AsQueryable();

        public void Add<T>(T entity)
            where T : class => Added.Add(entity);

        public void AddRange<T>(IReadOnlyCollection<T> entities)
            where T : class => Added.AddRange(entities);

        public void Remove<T>(T entity)
            where T : class => Removed.Add(entity);

        public void RemoveRange<T>(IReadOnlyCollection<T> entities)
            where T : class => Removed.AddRange(entities);

        public Task BeginAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public async Task FlushAsync(CancellationToken cancellationToken)
        {
            FlushCount++;
            if (HoldFlush)
            {
                FlushStarted.TrySetResult();
                await FlushGate.Task.WaitAsync(cancellationToken);
            }

            if (FlushException is not null)
            {
                throw FlushException;
            }
        }

        public Task CommitAsync(CancellationToken cancellationToken)
        {
            CommitCount++;
            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task DisposeTransactionAsync(CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Staged_adds_and_removes_do_not_call_flush_or_commit_until_saved()
    {
        var session = new RegistrationRecordingSession();
        await using var uow = new EfUnitOfWork(session, TimeProvider.System);

        var first = new TestEntity();
        var second = new TestEntity();
        var third = new TestEntity();
        var fourth = new TestEntity();
        var fifth = new TestEntity();

        uow.Add(first);
        uow.AddRange([second, third]);
        uow.Remove(fourth);
        uow.RemoveRange([fifth]);

        Assert.Equal(3, session.Added.Count);
        Assert.Contains(first, session.Added);
        Assert.Contains(second, session.Added);
        Assert.Contains(third, session.Added);

        Assert.Equal(2, session.Removed.Count);
        Assert.Contains(fourth, session.Removed);
        Assert.Contains(fifth, session.Removed);

        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);

        await uow.SaveChangesAsync();

        Assert.Equal(1, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
    }

    [Fact]
    public async Task Empty_ranges_are_allowed_and_do_not_throw()
    {
        var session = new RegistrationRecordingSession();
        await using var uow = new EfUnitOfWork(session, TimeProvider.System);

        uow.AddRange(Array.Empty<TestEntity>());
        uow.RemoveRange(Array.Empty<TestEntity>());

        Assert.Empty(session.Added);
        Assert.Empty(session.Removed);
    }

    [Fact]
    public async Task Null_entity_throws_ArgumentNullException_and_leaves_uow_usable()
    {
        var session = new RegistrationRecordingSession();
        await using var uow = new EfUnitOfWork(session, TimeProvider.System);

        Assert.Throws<ArgumentNullException>(() => uow.Add<TestEntity>(null!));
        Assert.Throws<ArgumentNullException>(() => uow.Remove<TestEntity>(null!));

        var valid = new TestEntity();
        uow.Add(valid);

        Assert.Single(session.Added, valid);
    }

    [Fact]
    public async Task Null_range_throws_ArgumentNullException_and_leaves_uow_usable()
    {
        var session = new RegistrationRecordingSession();
        await using var uow = new EfUnitOfWork(session, TimeProvider.System);

        Assert.Throws<ArgumentNullException>(() => uow.AddRange<TestEntity>(null!));
        Assert.Throws<ArgumentNullException>(() => uow.RemoveRange<TestEntity>(null!));

        var valid = new TestEntity();
        uow.Add(valid);

        Assert.Single(session.Added, valid);
    }

    [Fact]
    public async Task Range_with_null_element_registers_zero_items_and_leaves_uow_usable()
    {
        var session = new RegistrationRecordingSession();
        await using var uow = new EfUnitOfWork(session, TimeProvider.System);

        var first = new TestEntity();
        Assert.Throws<ArgumentNullException>(() => uow.AddRange([first, null!, new TestEntity()]));
        Assert.Empty(session.Added);

        var removeEntity = new TestEntity();
        Assert.Throws<ArgumentNullException>(() => uow.RemoveRange([removeEntity, null!]));
        Assert.Empty(session.Removed);

        var valid = new TestEntity();
        uow.Add(valid);
        Assert.Single(session.Added, valid);
    }

    [Fact]
    public async Task Throwing_enumerable_registers_zero_items_and_leaves_uow_usable()
    {
        var session = new RegistrationRecordingSession();
        await using var uow = new EfUnitOfWork(session, TimeProvider.System);

        static IEnumerable<TestEntity> ThrowingSequence()
        {
            yield return new TestEntity();
            throw new InvalidOperationException("Sequence enumeration failure");
        }

        Assert.Throws<InvalidOperationException>(() => uow.AddRange(ThrowingSequence()));
        Assert.Empty(session.Added);

        Assert.Throws<InvalidOperationException>(() => uow.RemoveRange(ThrowingSequence()));
        Assert.Empty(session.Removed);

        var valid = new TestEntity();
        uow.Add(valid);
        Assert.Single(session.Added, valid);
    }

    [Fact]
    public async Task Range_enumerates_exactly_once()
    {
        var session = new RegistrationRecordingSession();
        await using var uow = new EfUnitOfWork(session, TimeProvider.System);

        var enumerationCount = 0;
        IEnumerable<TestEntity> CountedSequence()
        {
            enumerationCount++;
            yield return new TestEntity();
            yield return new TestEntity();
        }

        uow.AddRange(CountedSequence());
        Assert.Equal(1, enumerationCount);
        Assert.Equal(2, session.Added.Count);
    }

    [Fact]
    public async Task Registration_rejected_when_disposed()
    {
        var session = new RegistrationRecordingSession();
        var uow = new EfUnitOfWork(session, TimeProvider.System);
        await uow.DisposeAsync();

        var entity = new TestEntity();
        Assert.Throws<ObjectDisposedException>(() => uow.Add(entity));
        Assert.Throws<ObjectDisposedException>(() => uow.AddRange([entity]));
        Assert.Throws<ObjectDisposedException>(() => uow.Remove(entity));
        Assert.Throws<ObjectDisposedException>(() => uow.RemoveRange([entity]));
    }

    [Fact]
    public async Task Registration_rejected_when_poisoned()
    {
        var session = new RegistrationRecordingSession
        {
            FlushException = new IOException("Injected flush failure"),
        };
        await using var uow = new EfUnitOfWork(session, TimeProvider.System);

        await Assert.ThrowsAsync<IOException>(() => uow.SaveChangesAsync());

        var entity = new TestEntity();
        Assert.Throws<InvalidOperationException>(() => uow.Add(entity));
        Assert.Throws<InvalidOperationException>(() => uow.AddRange([entity]));
        Assert.Throws<InvalidOperationException>(() => uow.Remove(entity));
        Assert.Throws<InvalidOperationException>(() => uow.RemoveRange([entity]));
    }

    [Fact]
    public async Task Registration_rejected_when_query_faulted()
    {
        var session = new RegistrationRecordingSession { HasQueryFault = true };
        await using var uow = new EfUnitOfWork(session, TimeProvider.System);

        var entity = new TestEntity();
        Assert.Throws<InvalidOperationException>(() => uow.Add(entity));
        Assert.Throws<InvalidOperationException>(() => uow.AddRange([entity]));
        Assert.Throws<InvalidOperationException>(() => uow.Remove(entity));
        Assert.Throws<InvalidOperationException>(() => uow.RemoveRange([entity]));
    }

    [Fact]
    public async Task Registration_rejected_when_busy()
    {
        var session = new RegistrationRecordingSession { HoldFlush = true };
        await using var uow = new EfUnitOfWork(session, TimeProvider.System);

        var saveTask = uow.SaveChangesAsync();

        try
        {
            await session.FlushStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var entity = new TestEntity();
            Assert.Throws<InvalidOperationException>(() => uow.Add(entity));
            Assert.Throws<InvalidOperationException>(() => uow.AddRange([entity]));
            Assert.Throws<InvalidOperationException>(() => uow.Remove(entity));
            Assert.Throws<InvalidOperationException>(() => uow.RemoveRange([entity]));
        }
        finally
        {
            session.FlushGate.TrySetResult();
            await saveTask;
        }
    }

    [Fact]
    public async Task Registration_rejected_when_callback_used()
    {
        var session = new RegistrationRecordingSession();
        await using var uow = new EfUnitOfWork(session, TimeProvider.System);

        await uow.ExecuteAsync((_, _) => Task.FromResult(42));

        var entity = new TestEntity();
        Assert.Throws<InvalidOperationException>(() => uow.Add(entity));
        Assert.Throws<InvalidOperationException>(() => uow.AddRange([entity]));
        Assert.Throws<InvalidOperationException>(() => uow.Remove(entity));
        Assert.Throws<InvalidOperationException>(() => uow.RemoveRange([entity]));
    }
}
