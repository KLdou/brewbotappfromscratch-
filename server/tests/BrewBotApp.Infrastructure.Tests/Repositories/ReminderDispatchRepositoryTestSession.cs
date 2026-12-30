using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

internal sealed class ReminderDispatchRepositoryTestSession : IUnitOfWorkSession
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
        DateTimeOffset NotBefore,
        DateTimeOffset? SentAt,
        long? TelegramMessageId,
        Guid? LeaseOwner,
        DateTimeOffset? LeaseUntil,
        int Attempts,
        string? ErrorCode,
        DateTimeOffset UpdatedAt,
        long ConcurrencyVersion
    );

    internal sealed record DurableStoreSnapshot(
        IReadOnlyList<NotificationRow> Notifications,
        IReadOnlyList<NotificationSnapshot> NotificationStates,
        IReadOnlyList<NotificationDeliveryRow> Deliveries,
        IReadOnlyList<DeliverySnapshot> DeliveryStates,
        IReadOnlyList<NotificationDeliveryItemRow> DeliveryItems
    );

    private int flushCalls;
    private DurableStoreSnapshot? txBeginSnapshot;
    private DurableStoreSnapshot? committedSnapshot;

    public List<AppUserRow> Users { get; } = [];
    public List<UserIdentityRow> Identities { get; } = [];
    public List<TelegramAccessRow> TelegramAccess { get; } = [];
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
        if (typeof(T) == typeof(AppUserRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<AppUserRow>(this.Users);
        }

        if (typeof(T) == typeof(UserIdentityRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<UserIdentityRow>(this.Identities);
        }

        if (typeof(T) == typeof(TelegramAccessRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<TelegramAccessRow>(this.TelegramAccess);
        }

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

        if (entity is NotificationDeliveryRow delivery)
        {
            this.Deliveries.Add(delivery);
            return;
        }

        if (entity is NotificationDeliveryItemRow item)
        {
            this.DeliveryItems.Add(item);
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
        if (
            this.FlushFailure is not null
            && (this.FlushFailureAt <= 0 || this.flushCalls == this.FlushFailureAt)
        )
        {
            return Task.FromException(this.FlushFailure);
        }

        if (this.txBeginSnapshot is not null)
        {
            var priorNotifications = this.txBeginSnapshot.NotificationStates.ToDictionary(n =>
                n.Id
            );
            foreach (var row in this.Notifications)
            {
                if (
                    priorNotifications.TryGetValue(row.Id, out var prev)
                    && (
                        row.Status != prev.Status
                        || row.RepeatSeconds != prev.RepeatSeconds
                        || row.UpdatedAt != prev.UpdatedAt
                    )
                )
                {
                    row.ConcurrencyVersion = prev.ConcurrencyVersion + 1L;
                }
            }

            var priorDeliveries = this.txBeginSnapshot.DeliveryStates.ToDictionary(d => d.Id);
            foreach (var row in this.Deliveries)
            {
                if (
                    priorDeliveries.TryGetValue(row.Id, out var prev)
                    && (
                        row.Status != prev.Status
                        || row.NotBefore != prev.NotBefore
                        || row.SentAt != prev.SentAt
                        || row.TelegramMessageId != prev.TelegramMessageId
                        || row.LeaseOwner != prev.LeaseOwner
                        || row.LeaseUntil != prev.LeaseUntil
                        || row.Attempts != prev.Attempts
                        || row.ErrorCode != prev.ErrorCode
                        || row.UpdatedAt != prev.UpdatedAt
                    )
                )
                {
                    row.ConcurrencyVersion = prev.ConcurrencyVersion + 1L;
                }
            }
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
            return Task.FromException(this.CommitFailure);
        }

        this.CommitCount++;
        this.committedSnapshot = this.CaptureCurrentState();
        return Task.CompletedTask;
    }

    public Task RollbackAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        this.RollbackCount++;
        if (this.RollbackFailure is not null)
        {
            return Task.FromException(this.RollbackFailure);
        }

        if (this.txBeginSnapshot is not null)
        {
            this.RestoreSnapshot(this.txBeginSnapshot);
        }

        this.HasPendingChanges = false;
        return Task.CompletedTask;
    }

    public Task DisposeTransactionAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (this.DisposeTransactionFailure is not null)
        {
            return Task.FromException(this.DisposeTransactionFailure);
        }

        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DurableStoreSnapshot CaptureCurrentState() =>
        new(
            [.. this.Notifications],
            [
                .. this.Notifications.Select(n => new NotificationSnapshot(
                    n.Id,
                    n.Status,
                    n.RepeatSeconds,
                    n.UpdatedAt,
                    n.ConcurrencyVersion
                )),
            ],
            [.. this.Deliveries],
            [
                .. this.Deliveries.Select(d => new DeliverySnapshot(
                    d.Id,
                    d.Status,
                    d.NotBefore,
                    d.SentAt,
                    d.TelegramMessageId,
                    d.LeaseOwner,
                    d.LeaseUntil,
                    d.Attempts,
                    d.ErrorCode,
                    d.UpdatedAt,
                    d.ConcurrencyVersion
                )),
            ],
            [.. this.DeliveryItems]
        );

    private void RestoreSnapshot(DurableStoreSnapshot snapshot)
    {
        this.Notifications.Clear();
        this.Notifications.AddRange(snapshot.Notifications);
        var notifById = snapshot.NotificationStates.ToDictionary(n => n.Id);
        foreach (var row in this.Notifications)
        {
            if (notifById.TryGetValue(row.Id, out var state))
            {
                row.Status = state.Status;
                row.RepeatSeconds = state.RepeatSeconds;
                row.UpdatedAt = state.UpdatedAt;
                row.ConcurrencyVersion = state.ConcurrencyVersion;
            }
        }

        this.Deliveries.Clear();
        this.Deliveries.AddRange(snapshot.Deliveries);
        var deliveryById = snapshot.DeliveryStates.ToDictionary(d => d.Id);
        foreach (var row in this.Deliveries)
        {
            if (deliveryById.TryGetValue(row.Id, out var state))
            {
                row.Status = state.Status;
                row.NotBefore = state.NotBefore;
                row.SentAt = state.SentAt;
                row.TelegramMessageId = state.TelegramMessageId;
                row.LeaseOwner = state.LeaseOwner;
                row.LeaseUntil = state.LeaseUntil;
                row.Attempts = state.Attempts;
                row.ErrorCode = state.ErrorCode;
                row.UpdatedAt = state.UpdatedAt;
                row.ConcurrencyVersion = state.ConcurrencyVersion;
            }
        }

        this.DeliveryItems.Clear();
        this.DeliveryItems.AddRange(snapshot.DeliveryItems);
    }
}
