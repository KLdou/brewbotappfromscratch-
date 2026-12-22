using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class RepositoryTestUnitOfWork : IUnitOfWork
{
    private readonly Dictionary<Type, object> tables = new();
    private readonly Dictionary<Type, object> repositories = new();
    private readonly List<object> added = new();
    private readonly List<object> removed = new();

    public IReadOnlyList<object> AddedEntities => this.added;
    public IReadOnlyList<object> RemovedEntities => this.removed;
    public int SaveChangesCallCount { get; private set; }
    public int BeginTransactionCallCount { get; private set; }
    public int CommitCallCount { get; private set; }
    public int RollbackCallCount { get; private set; }
    public int RollbackCleanCallCount { get; private set; }
    public int DisposeCallCount { get; private set; }

    public IRepository<T> GetRepository<T>()
        where T : class
    {
        if (
            this.repositories.TryGetValue(typeof(T), out object? repo)
            && repo is IRepository<T> typed
        )
        {
            return typed;
        }

        var created = new Repository<T>(this);
        this.repositories[typeof(T)] = created;
        return created;
    }

    public void RegisterRepository<T>(IRepository<T> repository)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(repository);
        this.repositories[typeof(T)] = repository;
    }

    public void RegisterTable<T>(IEnumerable<T> data)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(data);
        this.tables[typeof(T)] = data.ToList();
    }

    public IQueryable<T> GetTable<T>()
        where T : class
    {
        if (
            this.tables.TryGetValue(typeof(T), out object? list) && list is IEnumerable<T> typedList
        )
        {
            return typedList.AsTestAsyncQueryable();
        }

        return Enumerable.Empty<T>().AsTestAsyncQueryable();
    }

    public void Add<T>(T entity)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(entity);
        this.added.Add(entity);
    }

    public void AddRange<T>(IEnumerable<T> entities)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(entities);
        this.added.AddRange(entities);
    }

    public void Remove<T>(T entity)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(entity);
        this.removed.Add(entity);
    }

    public void RemoveRange<T>(IEnumerable<T> entities)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(entities);
        this.removed.AddRange(entities);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        SaveChangesCallCount++;
        return Task.CompletedTask;
    }

    public Task<T> ExecuteAsync<T>(
        Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default
    )
    {
        throw new NotSupportedException();
    }

    public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
        CancellationToken cancellationToken = default
    )
    {
        BeginTransactionCallCount++;
        return Task.FromResult<IUnitOfWorkTransaction>(new DummyTransaction(this));
    }

    public ValueTask DisposeAsync()
    {
        DisposeCallCount++;
        return ValueTask.CompletedTask;
    }

    private sealed class DummyTransaction(RepositoryTestUnitOfWork owner) : IUnitOfWorkTransaction
    {
        public Task CommitAsync(CancellationToken cancellationToken = default)
        {
            owner.CommitCallCount++;
            return owner.SaveChangesAsync(cancellationToken);
        }

        public Task RollbackAsync(CancellationToken cancellationToken = default)
        {
            owner.RollbackCallCount++;
            return Task.CompletedTask;
        }

        public Task RollbackCleanAsync(CancellationToken cancellationToken = default)
        {
            owner.RollbackCleanCallCount++;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
