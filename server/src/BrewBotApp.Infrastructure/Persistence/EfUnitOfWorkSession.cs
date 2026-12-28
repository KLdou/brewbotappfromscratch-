using Microsoft.EntityFrameworkCore.Storage;

namespace BrewBotApp.Infrastructure.Persistence;

internal sealed class EfUnitOfWorkSession(BrewBotDbContext context) : IUnitOfWorkSession
{
    private IDbContextTransaction? transaction;

    public bool HasQueryFault => context.QueryFaultState.IsFaulted;

    public bool HasPendingChanges
    {
        get
        {
            if (!context.ChangeTracker.AutoDetectChangesEnabled)
            {
                context.ChangeTracker.DetectChanges();
            }

            return context.ChangeTracker.HasChanges();
        }
    }

    public void AttachDeferredCommitCleanup(CommitCleanup cleanup) =>
        context.AttachDeferredCommitCleanup(cleanup);

    public IQueryable<T> GetTable<T>()
        where T : class => context.Set<T>();

    public void Add<T>(T entity)
        where T : class => context.Set<T>().Add(entity);

    public void AddRange<T>(IReadOnlyCollection<T> entities)
        where T : class => context.Set<T>().AddRange(entities);

    public void Remove<T>(T entity)
        where T : class => context.Set<T>().Remove(entity);

    public void RemoveRange<T>(IReadOnlyCollection<T> entities)
        where T : class => context.Set<T>().RemoveRange(entities);

    public async Task BeginAsync(CancellationToken cancellationToken)
    {
        this.transaction = await context.Database.BeginTransactionAsync(cancellationToken);
    }

    public Task FlushAsync(CancellationToken cancellationToken) =>
        context.SaveChangesAsync(cancellationToken);

    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        if (this.transaction is null)
        {
            throw new InvalidOperationException("A transaction has not started.");
        }

        await this.transaction.CommitAsync(cancellationToken);
    }

    public async Task RollbackAsync(CancellationToken cancellationToken)
    {
        if (this.transaction is not null)
        {
            await this.transaction.RollbackAsync(cancellationToken);
        }
    }

    public async Task DisposeTransactionAsync(CancellationToken cancellationToken)
    {
        var transaction = this.transaction;
        this.transaction = null;
        if (transaction is not null)
        {
            await transaction
                .DisposeAsync()
                .AsTask()
                .WaitAsync(cancellationToken)
                .ConfigureAwait(false);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (this.transaction is not null)
        {
            await DisposeTransactionAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }
}
