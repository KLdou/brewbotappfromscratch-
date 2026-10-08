namespace BrewBotApp.Application.Persistence;

public interface IUnitOfWork : IAsyncDisposable
{
    IQueryable<T> GetTable<T>() where T : class;

    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default);

    // Optional one-shot adapter retained for existing persistence fixtures.
    Task<T> ExecuteAsync<T>(
        Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default);
}
