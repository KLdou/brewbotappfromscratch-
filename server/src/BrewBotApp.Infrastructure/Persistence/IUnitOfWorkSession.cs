namespace BrewBotApp.Infrastructure.Persistence;

internal interface IUnitOfWorkSession : IAsyncDisposable
{
    bool HasQueryFault { get; }
    bool HasPendingChanges => false;
    IQueryable<T> GetTable<T>()
        where T : class;
    void Add<T>(T entity)
        where T : class;
    void AddRange<T>(IReadOnlyCollection<T> entities)
        where T : class;
    void Remove<T>(T entity)
        where T : class;
    void RemoveRange<T>(IReadOnlyCollection<T> entities)
        where T : class;
    Task BeginAsync(CancellationToken cancellationToken);
    Task FlushAsync(CancellationToken cancellationToken);
    Task CommitAsync(CancellationToken cancellationToken);
    Task RollbackAsync(CancellationToken cancellationToken);
    Task DisposeTransactionAsync(CancellationToken cancellationToken);
    void AttachDeferredCommitCleanup(CommitCleanup cleanup) { }
}
