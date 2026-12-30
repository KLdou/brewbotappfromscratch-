using System.Linq.Expressions;
using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

internal sealed class ReminderAcknowledgementTestSession : IUnitOfWorkSession
{
    private List<NotificationRow>? txNotifications;
    private List<NotificationDeliveryRow>? txDeliveries;
    private readonly List<object> pendingAdds = [];
    private readonly List<object> flushedAdds = [];
    private bool inTransaction;

    public List<NotificationRow> Notifications { get; } = [];
    public List<NotificationDeliveryRow> Deliveries { get; } = [];
    public List<NotificationDeliveryItemRow> DeliveryItems { get; } = [];
    public List<DomainOperationRow> Operations { get; } = [];
    public List<DomainAuditRow> Audits { get; } = [];

    public bool HasQueryFault { get; set; }
    public bool HasPendingChanges => this.pendingAdds.Count > 0;
    public Exception? FlushFailure { get; set; }
    public Exception? RollbackFailure { get; set; }
    public Exception? DisposeTransactionFailure { get; set; }
    public int FlushCount { get; private set; }
    public int CommitCount { get; private set; }
    public int RollbackCount { get; private set; }

    public IQueryable<T> GetTable<T>()
        where T : class
    {
        if (typeof(T) == typeof(NotificationRow))
        {
            var source = this.inTransaction ? this.txNotifications! : this.Notifications;
            return new OwnershipAwareAsyncQueryable<T>(source.Cast<T>(), cloneNoTracking: null);
        }

        if (typeof(T) == typeof(NotificationDeliveryRow))
        {
            var source = this.inTransaction ? this.txDeliveries! : this.Deliveries;
            return new OwnershipAwareAsyncQueryable<T>(source.Cast<T>(), cloneNoTracking: null);
        }

        if (typeof(T) == typeof(NotificationDeliveryItemRow))
        {
            return new OwnershipAwareAsyncQueryable<T>(
                this.DeliveryItems.Cast<T>(),
                cloneNoTracking: null
            );
        }

        if (typeof(T) == typeof(DomainOperationRow))
        {
            return new OwnershipAwareAsyncQueryable<T>(
                this.Operations.Cast<T>(),
                cloneNoTracking: null
            );
        }

        if (typeof(T) == typeof(DomainAuditRow))
        {
            return new OwnershipAwareAsyncQueryable<T>(
                this.Audits.Select(CloneAudit).Cast<T>(),
                cloneNoTracking: null
            );
        }

        return new OwnershipAwareAsyncQueryable<T>(Array.Empty<T>(), cloneNoTracking: null);
    }

    public void Add<T>(T entity)
        where T : class => this.pendingAdds.Add(entity);

    public void AddRange<T>(IReadOnlyCollection<T> entities)
        where T : class => this.pendingAdds.AddRange(entities.Cast<object>());

    public void Remove<T>(T entity)
        where T : class { }

    public void RemoveRange<T>(IReadOnlyCollection<T> entities)
        where T : class { }

    public Task BeginAsync(CancellationToken cancellationToken)
    {
        this.inTransaction = true;
        this.txNotifications = this.Notifications.Select(CloneNotification).ToList();
        this.txDeliveries = this.Deliveries.Select(CloneDelivery).ToList();
        this.pendingAdds.Clear();
        this.flushedAdds.Clear();
        return Task.CompletedTask;
    }

    public Task FlushAsync(CancellationToken cancellationToken)
    {
        this.FlushCount++;
        if (this.FlushFailure is not null)
        {
            throw this.FlushFailure;
        }

        this.flushedAdds.AddRange(this.pendingAdds);
        this.pendingAdds.Clear();
        return Task.CompletedTask;
    }

    public Task CommitAsync(CancellationToken cancellationToken)
    {
        this.CommitCount++;
        if (this.txNotifications is not null)
        {
            this.Notifications.Clear();
            this.Notifications.AddRange(this.txNotifications);
        }

        if (this.txDeliveries is not null)
        {
            this.Deliveries.Clear();
            this.Deliveries.AddRange(this.txDeliveries);
        }

        foreach (var item in this.flushedAdds.Concat(this.pendingAdds))
        {
            switch (item)
            {
                case DomainOperationRow op:
                    this.Operations.Add(op);
                    break;
                case DomainAuditRow audit:
                    this.Audits.Add(audit);
                    break;
            }
        }

        this.ClearTransactionState();
        return Task.CompletedTask;
    }

    public Task RollbackAsync(CancellationToken cancellationToken)
    {
        this.RollbackCount++;
        if (this.RollbackFailure is not null)
        {
            return Task.FromException(this.RollbackFailure);
        }

        this.ClearTransactionState();
        return Task.CompletedTask;
    }

    public Task DisposeTransactionAsync(CancellationToken cancellationToken)
    {
        if (this.DisposeTransactionFailure is not null)
        {
            return Task.FromException(this.DisposeTransactionFailure);
        }

        this.ClearTransactionState();
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        this.ClearTransactionState();
        return ValueTask.CompletedTask;
    }

    private void ClearTransactionState()
    {
        this.inTransaction = false;
        this.txNotifications = null;
        this.txDeliveries = null;
        this.pendingAdds.Clear();
        this.flushedAdds.Clear();
    }

    private static NotificationRow CloneNotification(NotificationRow src) =>
        new()
        {
            Id = src.Id,
            UserId = src.UserId,
            BrewPlanId = src.BrewPlanId,
            BrewSessionId = src.BrewSessionId,
            StepId = src.StepId,
            Kind = src.Kind,
            Status = src.Status,
            DeduplicationKey = src.DeduplicationKey,
            ScheduleGeneration = src.ScheduleGeneration,
            PlannedAt = src.PlannedAt,
            RepeatSeconds = src.RepeatSeconds,
            AcknowledgedAt = src.AcknowledgedAt,
            CreatedAt = src.CreatedAt,
            UpdatedAt = src.UpdatedAt,
            ConcurrencyVersion = src.ConcurrencyVersion,
        };

    private static NotificationDeliveryRow CloneDelivery(NotificationDeliveryRow src) =>
        new()
        {
            Id = src.Id,
            UserId = src.UserId,
            IdentityId = src.IdentityId,
            DeliveryKey = src.DeliveryKey,
            Kind = src.Kind,
            Body = src.Body,
            Status = src.Status,
            NotBefore = src.NotBefore,
            Attempts = src.Attempts,
            LeaseOwner = src.LeaseOwner,
            LeaseUntil = src.LeaseUntil,
            SentAt = src.SentAt,
            CreatedAt = src.CreatedAt,
            UpdatedAt = src.UpdatedAt,
            ConcurrencyVersion = src.ConcurrencyVersion,
        };

    private static DomainAuditRow CloneAudit(DomainAuditRow src) =>
        new()
        {
            Id = src.Id,
            UserId = src.UserId,
            OperationId = src.OperationId,
            EntityKind = src.EntityKind,
            EntityId = src.EntityId,
            Action = src.Action,
            Details = src.Details is null
                ? null
                : JsonDocument.Parse(src.Details.RootElement.GetRawText()),
            CreatedAt = src.CreatedAt,
        };

    private sealed class OwnershipAwareAsyncQueryable<T>(
        IEnumerable<T> items,
        Func<T, T>? cloneNoTracking
    ) : IOrderedQueryable<T>, IAsyncEnumerable<T>
    {
        private readonly IQueryable<T> inner = items.AsQueryable();

        public Type ElementType => typeof(T);
        public Expression Expression => this.inner.Expression;
        public IQueryProvider Provider =>
            new OwnershipAwareQueryProvider(this.inner.Provider, cloneNoTracking);

        public IEnumerator<T> GetEnumerator() => this.inner.GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
            this.inner.GetEnumerator();

        public IAsyncEnumerator<T> GetAsyncEnumerator(
            CancellationToken cancellationToken = default
        ) => new AsyncEnumerator(this.inner.GetEnumerator());

        private sealed class AsyncEnumerator(IEnumerator<T> inner) : IAsyncEnumerator<T>
        {
            public T Current => inner.Current;

            public ValueTask DisposeAsync()
            {
                inner.Dispose();
                return ValueTask.CompletedTask;
            }

            public ValueTask<bool> MoveNextAsync() => ValueTask.FromResult(inner.MoveNext());
        }

        private sealed class OwnershipAwareQueryProvider(
            IQueryProvider inner,
            Func<T, T>? cloneNoTracking
        ) : IAsyncQueryProvider
        {
            public IQueryable CreateQuery(Expression expression) =>
                new OwnershipAwareAsyncQueryable<T>(
                    inner.CreateQuery<T>(StripNoTracking(expression, out var isNoTracking)),
                    isNoTracking ? cloneNoTracking : null
                );

            public IQueryable<TElement> CreateQuery<TElement>(Expression expression)
            {
                var stripped = StripNoTracking(expression, out var isNoTracking);
                var query = inner.CreateQuery<TElement>(stripped);
                if (isNoTracking && cloneNoTracking is not null && typeof(TElement) == typeof(T))
                {
                    return new OwnershipAwareAsyncQueryable<TElement>(
                        query
                            .AsEnumerable()
                            .Select(x => (TElement)(object)cloneNoTracking((T)(object)x!)!),
                        cloneNoTracking: null
                    );
                }

                return new OwnershipAwareAsyncQueryable<TElement>(query, cloneNoTracking: null);
            }

            public object? Execute(Expression expression) =>
                inner.Execute(StripNoTracking(expression, out _));

            public TResult Execute<TResult>(Expression expression) =>
                inner.Execute<TResult>(StripNoTracking(expression, out _));

            public TResult ExecuteAsync<TResult>(
                Expression expression,
                CancellationToken cancellationToken = default
            )
            {
                var resultType = typeof(TResult).GetGenericArguments()[0];
                var stripped = StripNoTracking(expression, out var isNoTracking);
                var value = inner.Execute(stripped);
                if (isNoTracking && cloneNoTracking is not null && value is T typed)
                {
                    value = cloneNoTracking(typed);
                }

                return (TResult)
                    typeof(Task)
                        .GetMethod(nameof(Task.FromResult))!
                        .MakeGenericMethod(resultType)
                        .Invoke(null, [value])!;
            }

            private static Expression StripNoTracking(Expression expression, out bool found)
            {
                var visitor = new StripNoTrackingVisitor();
                var result = visitor.Visit(expression);
                found = visitor.Found;
                return result;
            }

            private sealed class StripNoTrackingVisitor : ExpressionVisitor
            {
                public bool Found { get; private set; }

                protected override Expression VisitMethodCall(MethodCallExpression node)
                {
                    if (
                        node.Method.DeclaringType == typeof(EntityFrameworkQueryableExtensions)
                        && node.Method.Name
                            == nameof(EntityFrameworkQueryableExtensions.AsNoTracking)
                    )
                    {
                        this.Found = true;
                        return this.Visit(node.Arguments[0]);
                    }

                    return base.VisitMethodCall(node);
                }
            }
        }
    }
}
