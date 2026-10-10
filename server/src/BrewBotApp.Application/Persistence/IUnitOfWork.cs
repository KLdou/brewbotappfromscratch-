namespace BrewBotApp.Application.Persistence;

public interface IUnitOfWork : IAsyncDisposable
{
    IRepository<T> GetRepository<T>()
        where T : class;

    IQueryable<T> GetTable<T>()
        where T : class;

    void Add<T>(T entity)
        where T : class;

    void AddRange<T>(IEnumerable<T> entities)
        where T : class;

    void Remove<T>(T entity)
        where T : class;

    void RemoveRange<T>(IEnumerable<T> entities)
        where T : class;

    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    Task<IUnitOfWorkTransaction> BeginTransactionAsync(
        CancellationToken cancellationToken = default
    );

    // Optional one-shot adapter retained for existing persistence fixtures.
    Task<T> ExecuteAsync<T>(
        Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default
    );
}
