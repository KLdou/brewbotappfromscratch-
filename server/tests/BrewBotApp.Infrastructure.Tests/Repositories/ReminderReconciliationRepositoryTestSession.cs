using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

internal sealed class ReminderReconciliationRepositoryTestSession : IUnitOfWorkSession
{
    internal sealed record NotificationSnapshot(
        Guid Id,
        string Status,
        int? RepeatSeconds,
        DateTimeOffset UpdatedAt,
        long ConcurrencyVersion
    );

    internal sealed record DeliverySnapshot(
        Guid Id,
        string Status,
        Guid? LeaseOwner,
        DateTimeOffset? LeaseUntil,
        DateTimeOffset UpdatedAt,
        long ConcurrencyVersion
    );

    internal sealed record DurableStoreSnapshot(
        IReadOnlyList<NotificationRow> Notifications,
        IReadOnlyList<NotificationSnapshot> NotificationStates,
        IReadOnlyList<DeliverySnapshot> DeliveryStates
    );

    private int flushCalls;
    private DurableStoreSnapshot? txBeginSnapshot;
    private DurableStoreSnapshot? committedSnapshot;

    public List<UserSettingsRow> Settings { get; } = [];
    public List<BrewPlanRow> Plans { get; } = [];
    public List<BrewSessionRow> Sessions { get; } = [];
    public List<BrewSessionStepRow> SessionSteps { get; } = [];
    public List<BrewPlanStepRow> PlanSteps { get; } = [];
    public List<NotificationRow> Notifications { get; } = [];
    public List<NotificationDeliveryRow> Deliveries { get; } = [];
    public List<NotificationDeliveryItemRow> DeliveryItems { get; } = [];

    public bool HasQueryFault { get; set; }
    public bool HasPendingChanges { get; private set; }
    public int FlushFailureAt { get; set; }
    public Exception? FlushFailure { get; set; }
    public Exception? CommitFailure { get; set; }
    public Exception? RollbackFailure { get; set; }
    public Exception? DisposeTransactionFailure { get; set; }
    public int FlushCount => this.flushCalls;
    public int BeginCount { get; private set; }
    public int CommitAttemptCount { get; private set; }
    public int CommitCount { get; private set; }
    public int RollbackCount { get; private set; }
    public Action<Type>? OnTableAccess { get; set; }
    public Action<int>? OnFlush { get; set; }
    public DurableStoreSnapshot DurableState =>
        this.committedSnapshot ?? this.CaptureCurrentState();

    public void RecordInitialDurableState() => this.committedSnapshot = this.CaptureCurrentState();

    public IQueryable<T> GetTable<T>()
        where T : class
    {
        this.OnTableAccess?.Invoke(typeof(T));
        if (typeof(T) == typeof(UserSettingsRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<UserSettingsRow>(this.Settings);
        }

        if (typeof(T) == typeof(BrewPlanRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<BrewPlanRow>(this.Plans);
        }

        if (typeof(T) == typeof(BrewSessionRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<BrewSessionRow>(this.Sessions);
        }

        if (typeof(T) == typeof(BrewSessionStepRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<BrewSessionStepRow>(this.SessionSteps);
        }

        if (typeof(T) == typeof(BrewPlanStepRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<BrewPlanStepRow>(this.PlanSteps);
        }

        if (typeof(T) == typeof(NotificationRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<NotificationRow>(this.Notifications);
        }

        if (typeof(T) == typeof(NotificationDeliveryRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<NotificationDeliveryRow>(this.Deliveries);
        }

        if (typeof(T) == typeof(NotificationDeliveryItemRow))
        {
            return (IQueryable<T>)
                new TestAsyncEnumerable<NotificationDeliveryItemRow>(this.DeliveryItems);
        }

        throw new NotSupportedException($"Unexpected table {typeof(T).Name}");
    }

    public void Add<T>(T entity)
        where T : class
    {
        this.HasPendingChanges = true;
        if (entity is NotificationRow notification)
        {
            this.Notifications.Add(notification);
            return;
        }

        throw new NotSupportedException($"Unexpected Add {typeof(T).Name}");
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
        this.BeginCount++;
        this.txBeginSnapshot = this.CaptureCurrentState();
        this.committedSnapshot ??= this.txBeginSnapshot;
        return Task.CompletedTask;
    }

    public Task FlushAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        this.flushCalls++;
        this.OnFlush?.Invoke(this.flushCalls);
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
        this.CommitAttemptCount++;
        if (this.CommitFailure is not null)
        {
            throw this.CommitFailure;
        }

        this.CommitCount++;
        this.committedSnapshot = this.CaptureCurrentState();
        this.txBeginSnapshot = null;
        return Task.CompletedTask;
    }

    public Task RollbackAsync(CancellationToken cancellationToken)
    {
        this.RollbackCount++;
        this.HasPendingChanges = false;
        if (this.RollbackFailure is not null)
        {
            return Task.FromException(this.RollbackFailure);
        }

        if (this.txBeginSnapshot is not null)
        {
            this.RestoreSnapshot(this.txBeginSnapshot);
            this.txBeginSnapshot = null;
        }

        return Task.CompletedTask;
    }

    public Task DisposeTransactionAsync(CancellationToken cancellationToken)
    {
        if (this.DisposeTransactionFailure is not null)
        {
            return Task.FromException(this.DisposeTransactionFailure);
        }

        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DurableStoreSnapshot CaptureCurrentState() =>
        new(
            Notifications: this.Notifications.ToArray(),
            NotificationStates: this.Notifications.Select(n => new NotificationSnapshot(
                    n.Id,
                    n.Status,
                    n.RepeatSeconds,
                    n.UpdatedAt,
                    n.ConcurrencyVersion
                ))
                .ToArray(),
            DeliveryStates: this.Deliveries.Select(d => new DeliverySnapshot(
                    d.Id,
                    d.Status,
                    d.LeaseOwner,
                    d.LeaseUntil,
                    d.UpdatedAt,
                    d.ConcurrencyVersion
                ))
                .ToArray()
        );

    private void RestoreSnapshot(DurableStoreSnapshot snapshot)
    {
        this.Notifications.Clear();
        this.Notifications.AddRange(snapshot.Notifications);

        var notifById = snapshot.NotificationStates.ToDictionary(n => n.Id);
        foreach (var n in this.Notifications)
        {
            if (notifById.TryGetValue(n.Id, out var saved))
            {
                n.Status = saved.Status;
                n.RepeatSeconds = saved.RepeatSeconds;
                n.UpdatedAt = saved.UpdatedAt;
                n.ConcurrencyVersion = saved.ConcurrencyVersion;
            }
        }

        var delById = snapshot.DeliveryStates.ToDictionary(d => d.Id);
        foreach (var d in this.Deliveries)
        {
            if (delById.TryGetValue(d.Id, out var saved))
            {
                d.Status = saved.Status;
                d.LeaseOwner = saved.LeaseOwner;
                d.LeaseUntil = saved.LeaseUntil;
                d.UpdatedAt = saved.UpdatedAt;
                d.ConcurrencyVersion = saved.ConcurrencyVersion;
            }
        }
    }
}
