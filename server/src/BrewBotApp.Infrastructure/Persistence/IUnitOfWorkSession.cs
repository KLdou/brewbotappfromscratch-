namespace BrewBotApp.Infrastructure.Persistence;

internal interface IUnitOfWorkSession : IAsyncDisposable
{
    Task BeginAsync(CancellationToken cancellationToken);
    Task FlushAsync(CancellationToken cancellationToken);
    Task CommitAsync(CancellationToken cancellationToken);
    Task RollbackAsync(CancellationToken cancellationToken);
    Task DisposeTransactionAsync(CancellationToken cancellationToken);
}
