using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

internal sealed class BrewSessionBoilStepTestSession : IUnitOfWorkSession
{
    private int flushCalls;

    public List<DomainOperationRow> Operations { get; } = [];
    public List<DomainAuditRow> Audits { get; } = [];
    public List<BrewSessionRow> Sessions { get; } = [];
    public List<BrewSessionStepRow> Steps { get; } = [];
    public List<BrewEventRow> Events { get; } = [];
    public List<ConversationMessageRow> Messages { get; } = [];

    public bool HasQueryFault { get; set; }
    public bool HasPendingChanges { get; private set; }
    public int FlushFailureAt { get; set; }
    public Exception? FlushFailure { get; set; }
    public int FlushCount => this.flushCalls;
    public int CommitCount { get; private set; }
    public int RollbackCount { get; private set; }
    public Action? OnMessageTableAccess { get; set; }

    public IQueryable<T> GetTable<T>()
        where T : class
    {
        if (typeof(T) == typeof(DomainOperationRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<DomainOperationRow>(this.Operations);
        }

        if (typeof(T) == typeof(DomainAuditRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<DomainAuditRow>(this.Audits);
        }

        if (typeof(T) == typeof(BrewSessionRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<BrewSessionRow>(this.Sessions);
        }

        if (typeof(T) == typeof(BrewSessionStepRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<BrewSessionStepRow>(this.Steps);
        }

        if (typeof(T) == typeof(BrewEventRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<BrewEventRow>(this.Events);
        }

        if (typeof(T) == typeof(ConversationMessageRow))
        {
            this.OnMessageTableAccess?.Invoke();
            return (IQueryable<T>)new TestAsyncEnumerable<ConversationMessageRow>(this.Messages);
        }

        throw new NotSupportedException($"Unexpected table {typeof(T).Name}");
    }

    public void Add<T>(T entity)
        where T : class
    {
        this.HasPendingChanges = true;
        switch (entity)
        {
            case DomainOperationRow op:
                this.Operations.Add(op);
                break;
            case DomainAuditRow audit:
                this.Audits.Add(audit);
                break;
            case BrewEventRow ev:
                this.Events.Add(ev);
                break;
            default:
                throw new NotSupportedException($"Unexpected Add {typeof(T).Name}");
        }
    }

    public void AddRange<T>(IReadOnlyCollection<T> entities)
        where T : class
    {
        foreach (var entity in entities)
        {
            this.Add(entity);
        }
    }

    public void Remove<T>(T entity)
        where T : class => throw new NotSupportedException($"Unexpected Remove {typeof(T).Name}");

    public void RemoveRange<T>(IReadOnlyCollection<T> entities)
        where T : class =>
        throw new NotSupportedException($"Unexpected RemoveRange {typeof(T).Name}");

    public Task BeginAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }

    public Task FlushAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        this.flushCalls++;
        if (this.FlushFailure is not null && this.flushCalls == this.FlushFailureAt)
        {
            throw this.FlushFailure;
        }

        this.HasPendingChanges = false;
        return Task.CompletedTask;
    }

    public Task CommitAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        this.CommitCount++;
        return Task.CompletedTask;
    }

    public Task RollbackAsync(CancellationToken cancellationToken)
    {
        this.RollbackCount++;
        this.HasPendingChanges = false;
        return Task.CompletedTask;
    }

    public Task DisposeTransactionAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
