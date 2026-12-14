namespace BrewBotApp.Application.Persistence;

public interface IUnitOfWorkTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Ends a transaction that performed only reads without poisoning the unit of work.
    /// Implementations must fail and poison the unit of work when the transaction has
    /// pending or already flushed changes. The default implementation is a no-op for
    /// lightweight test doubles.
    /// </summary>
    Task RollbackCleanAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}
