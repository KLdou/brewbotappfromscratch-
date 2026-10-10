using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class RepositoryTestUnitOfWork : IUnitOfWork
{
    private readonly Dictionary<Type, object> _tables = new();
    private readonly Dictionary<Type, object> _repositories = new();
    private readonly List<object> _added = new();
    private readonly List<object> _removed = new();

    public IReadOnlyList<object> AddedEntities => _added;
    public IReadOnlyList<object> RemovedEntities => _removed;
    public int SaveChangesCallCount { get; private set; }
    public int BeginTransactionCallCount { get; private set; }
    public int DisposeCallCount { get; private set; }

    public IRepository<T> GetRepository<T>() where T : class
    {
        if (_repositories.TryGetValue(typeof(T), out object? repo) && repo is IRepository<T> typed)
        {
            return typed;
        }

        var created = new Repository<T>(this);
        _repositories[typeof(T)] = created;
        return created;
    }

    public void RegisterRepository<T>(IRepository<T> repository) where T : class
    {
        ArgumentNullException.ThrowIfNull(repository);
        _repositories[typeof(T)] = repository;
    }

    public void RegisterTable<T>(IEnumerable<T> data) where T : class
    {
        ArgumentNullException.ThrowIfNull(data);
        _tables[typeof(T)] = data.ToList();
    }

    public IQueryable<T> GetTable<T>() where T : class
    {
        if (_tables.TryGetValue(typeof(T), out object? list) && list is IEnumerable<T> typedList)
        {
            return typedList.AsTestAsyncQueryable();
        }

        return Enumerable.Empty<T>().AsTestAsyncQueryable();
    }

    public void Add<T>(T entity) where T : class
    {
        ArgumentNullException.ThrowIfNull(entity);
        _added.Add(entity);
    }

    public void AddRange<T>(IEnumerable<T> entities) where T : class
    {
        ArgumentNullException.ThrowIfNull(entities);
        _added.AddRange(entities);
    }

    public void Remove<T>(T entity) where T : class
    {
        ArgumentNullException.ThrowIfNull(entity);
        _removed.Add(entity);
    }

    public void RemoveRange<T>(IEnumerable<T> entities) where T : class
    {
        ArgumentNullException.ThrowIfNull(entities);
        _removed.AddRange(entities);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        SaveChangesCallCount++;
        return Task.CompletedTask;
    }

    public Task<T> ExecuteAsync<T>(
        Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException();
    }

    public Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        BeginTransactionCallCount++;
        return Task.FromResult<IUnitOfWorkTransaction>(new DummyTransaction());
    }

    public ValueTask DisposeAsync()
    {
        DisposeCallCount++;
        return ValueTask.CompletedTask;
    }

    private sealed class DummyTransaction : IUnitOfWorkTransaction
    {
        public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RollbackAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
