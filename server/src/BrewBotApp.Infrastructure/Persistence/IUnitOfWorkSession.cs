namespace BrewBotApp.Infrastructure.Persistence;

internal interface IUnitOfWorkSession : IAsyncDisposable
{
    IQueryable<T> GetTable<T>() where T : class;
    Task BeginAsync(CancellationToken cancellationToken);
    Task FlushAsync(CancellationToken cancellationToken);
    Task CommitAsync(CancellationToken cancellationToken);
    Task RollbackAsync(CancellationToken cancellationToken);
    Task DisposeTransactionAsync(CancellationToken cancellationToken);
}
