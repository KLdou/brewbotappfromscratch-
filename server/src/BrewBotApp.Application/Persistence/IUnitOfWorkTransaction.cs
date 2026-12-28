namespace BrewBotApp.Application.Persistence;

public interface IUnitOfWorkTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Flushes any pending changes and commits only if the truncated UTC microsecond
    /// timestamp from <paramref name="timeProvider"/> is strictly before
    /// <paramref name="expiresAtUtc"/> immediately before dispatching the provider commit.
    /// Returns <see langword="false"/> after rolling back the transaction when expired.
    /// The default implementation is for lightweight test doubles without an implicit flush.
    /// </summary>
    async Task<bool> TryCommitBeforeAsync(
        DateTimeOffset expiresAtUtc,
        TimeProvider timeProvider,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        var utc = timeProvider.GetUtcNow().ToUniversalTime();
        var nowMicros = new DateTimeOffset(utc.UtcTicks - (utc.UtcTicks % 10L), TimeSpan.Zero);
        if (nowMicros >= expiresAtUtc.ToUniversalTime())
        {
            await this.DisposeAsync();
            return false;
        }

        await this.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>
    /// Ends a transaction that performed only reads without poisoning the unit of work.
    /// Implementations must fail and poison the unit of work when the transaction has
    /// pending or already flushed changes. The default implementation is a no-op for
    /// lightweight test doubles.
    /// </summary>
    Task RollbackCleanAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}
