using System.Linq.Expressions;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Notifications;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class ReminderReadRepositoryTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid otherOwnerId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid planId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid revisionId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid sessionId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid foreignSessionId = Guid.Parse(
        "55555555-5555-5555-5555-555555555556"
    );
    private static readonly Guid archivedSessionId = Guid.Parse(
        "55555555-5555-5555-5555-555555555557"
    );
    private static readonly Guid completedSessionId = Guid.Parse(
        "55555555-5555-5555-5555-555555555558"
    );
    private static readonly Guid disabledSessionId = Guid.Parse(
        "55555555-5555-5555-5555-555555555559"
    );
    private static readonly DateTimeOffset baseNow = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task DependencyInjection_resolves_session_reminder_read_queries_and_repository_as_scoped()
    {
        var services = new ServiceCollection();
        services.AddBrewBotApplication();
        services.AddBrewBotPersistence(
            "Host=localhost;Database=brewbot_test;Username=u;Password=p"
        );
        services.AddScoped<IApplicationActorContext>(_ => new StubActor(ownerId));

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );

        await using var scope1 = provider.CreateAsyncScope();
        await using var scope2 = provider.CreateAsyncScope();

        var q1 = scope1.ServiceProvider.GetRequiredService<ISessionReminderReadQueries>();
        var q1Again = scope1.ServiceProvider.GetRequiredService<ISessionReminderReadQueries>();
        var q2 = scope2.ServiceProvider.GetRequiredService<ISessionReminderReadQueries>();
        var r1 = scope1.ServiceProvider.GetRequiredService<ISessionReminderReadRepository>();

        Assert.Same(q1, q1Again);
        Assert.NotSame(q1, q2);
        Assert.IsType<SessionReminderReadQueries>(q1);
        Assert.IsType<ReminderReadRepository>(r1);
    }

    [Fact]
    public void Npgsql_queryables_translate_cleanly_to_sql()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=brewbot_test;Username=u;Password=p")
            .Options;
        using var context = new BrewBotDbContext(options);

        var rootSql = ReminderReadRepository
            .BuildOwnedSessionRootQueryable(context.BrewSessions, ownerId, sessionId)
            .ToQueryString();
        var revSql = ReminderReadRepository
            .BuildFrozenRevisionExistsQueryable(
                context.BrewPlanRevisions,
                ownerId,
                planId,
                revisionId
            )
            .ToQueryString();

        Assert.Contains("brew_session", rootSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("archived_at IS NULL", rootSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_plan_revision", revSql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetSessionRemindersAsync_rejects_pending_changes_on_scoped_context()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=brewbot_test;Username=u;Password=p")
            .Options;
        await using var context = new BrewBotDbContext(options);
        var uow = new EfUnitOfWork(context, new FixedTimeProvider(baseNow));
        var sut = new ReminderReadRepository(uow, context, new FixedTimeProvider(baseNow));

        context
            .Set<UserSettingsRow>()
            .Add(
                new UserSettingsRow
                {
                    UserId = ownerId,
                    RemindersEnabled = true,
                    RepeatSeconds = 300,
                    CreatedAt = baseNow,
                    UpdatedAt = baseNow,
                }
            );

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sut.GetSessionRemindersAsync(ownerId, new SessionRemindersQuery(sessionId))
        );
    }

    [Fact]
    public async Task GetSessionRemindersAsync_rejects_scalar_edit_when_auto_detect_changes_is_disabled()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=brewbot_test;Username=u;Password=p")
            .Options;
        await using var context = new BrewBotDbContext(options);
        var uow = new InMemoryReadUnitOfWork();
        var snapshotTracker = new SnapshotTracker();
        var sut = new ReminderReadRepository(
            uow,
            context,
            new FixedTimeProvider(baseNow),
            snapshotTracker.BeginAsync
        );

        var settings = new UserSettingsRow
        {
            Id = Guid.Parse("66666666-6666-4666-8666-666666666666"),
            UserId = ownerId,
            TimeZone = "UTC",
            Language = "en",
            UnitSystem = "Metric",
            DensityUnit = "SG",
            RemindersEnabled = true,
            RepeatSeconds = 300,
            CreatedAt = baseNow,
            UpdatedAt = baseNow,
            ConcurrencyVersion = 1,
        };
        context.Set<UserSettingsRow>().Attach(settings);
        Assert.Equal(EntityState.Unchanged, context.Entry(settings).State);

        context.ChangeTracker.AutoDetectChangesEnabled = false;
        settings.RepeatSeconds = 600;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sut.GetSessionRemindersAsync(ownerId, new SessionRemindersQuery(sessionId))
        );

        Assert.Contains("pending unsaved changes", ex.Message, StringComparison.Ordinal);
        Assert.Equal(0, snapshotTracker.BeginCount);
        Assert.Equal(0, snapshotTracker.DisposeCount);
        Assert.False(context.ChangeTracker.AutoDetectChangesEnabled);
        Assert.Equal(0, uow.SaveChangesCalls);
    }

    [Fact]
    public async Task GetSessionRemindersAsync_hides_unknown_foreign_and_archived_and_returns_empty_for_terminal_or_disabled()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=brewbot_test;Username=u;Password=p")
            .Options;
        await using var context = new BrewBotDbContext(options);
        var uow = new InMemoryReadUnitOfWork();
        var snapshotTracker = new SnapshotTracker();
        var sut = new ReminderReadRepository(
            uow,
            context,
            new FixedTimeProvider(baseNow),
            snapshotTracker.BeginAsync
        );

        uow.Settings.Add(
            new UserSettingsRow
            {
                UserId = ownerId,
                RemindersEnabled = true,
                RepeatSeconds = 300,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
            }
        );
        uow.Revisions.Add(
            new BrewPlanRevisionRow
            {
                Id = revisionId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                NameSnapshot = "IPA v1",
                CreatedAt = baseNow,
            }
        );
        uow.Sessions.Add(
            CreateSession(otherOwnerId, planId, revisionId, foreignSessionId, "Brewing", true, null)
        );
        uow.Sessions.Add(
            CreateSession(ownerId, planId, revisionId, archivedSessionId, "Brewing", true, baseNow)
        );
        uow.Sessions.Add(
            CreateSession(ownerId, planId, revisionId, completedSessionId, "Completed", true, null)
        );
        uow.Sessions.Add(
            CreateSession(ownerId, planId, revisionId, disabledSessionId, "Brewing", false, null)
        );

        var unknown = await sut.GetSessionRemindersAsync(
            ownerId,
            new SessionRemindersQuery(Guid.NewGuid())
        );
        var foreign = await sut.GetSessionRemindersAsync(
            ownerId,
            new SessionRemindersQuery(foreignSessionId)
        );
        var archived = await sut.GetSessionRemindersAsync(
            ownerId,
            new SessionRemindersQuery(archivedSessionId)
        );

        Assert.Equal(QueryFailureKind.NotFound, unknown.Error!.Kind);
        Assert.Equal("BrewSessionId", unknown.Error.Field);
        Assert.Equal(unknown.Error, foreign.Error);
        Assert.Equal(unknown.Error, archived.Error);

        var completed = await sut.GetSessionRemindersAsync(
            ownerId,
            new SessionRemindersQuery(completedSessionId)
        );
        Assert.True(completed.IsSuccess);
        Assert.Equal(0, completed.Value!.TotalCount);
        Assert.Empty(completed.Value.Items);

        var disabled = await sut.GetSessionRemindersAsync(
            ownerId,
            new SessionRemindersQuery(disabledSessionId)
        );
        Assert.True(disabled.IsSuccess);
        Assert.Equal(0, disabled.Value!.TotalCount);
        Assert.Empty(disabled.Value.Items);

        Assert.Equal(0, uow.SaveChangesCalls);
        Assert.Equal(5, snapshotTracker.BeginCount);
        Assert.Equal(5, snapshotTracker.DisposeCount);
    }

    [Fact]
    public async Task GetSessionRemindersAsync_validates_frozen_revision_and_settings_and_projects_without_writes()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=brewbot_test;Username=u;Password=p")
            .Options;
        await using var context = new BrewBotDbContext(options);
        var uow = new InMemoryReadUnitOfWork();
        var snapshotTracker = new SnapshotTracker();
        var sut = new ReminderReadRepository(
            uow,
            context,
            new FixedTimeProvider(baseNow),
            snapshotTracker.BeginAsync
        );

        uow.Sessions.Add(
            CreateSession(ownerId, planId, revisionId, sessionId, "Brewing", true, null)
        );

        // Missing frozen revision -> InvalidData PlanRevisionId
        var missingRev = await sut.GetSessionRemindersAsync(
            ownerId,
            new SessionRemindersQuery(sessionId)
        );
        Assert.False(missingRev.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidData, missingRev.Error!.Kind);
        Assert.Equal("PlanRevisionId", missingRev.Error.Field);

        // Add frozen revision, missing settings -> InvalidData UserSettings
        uow.Revisions.Add(
            new BrewPlanRevisionRow
            {
                Id = revisionId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                NameSnapshot = "IPA v1",
                CreatedAt = baseNow,
            }
        );
        var missingSettings = await sut.GetSessionRemindersAsync(
            ownerId,
            new SessionRemindersQuery(sessionId)
        );
        Assert.False(missingSettings.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidData, missingSettings.Error!.Kind);
        Assert.Equal("UserSettings", missingSettings.Error.Field);

        // Add valid settings -> returns WaterSalts unsaved forecast without writes
        uow.Settings.Add(
            new UserSettingsRow
            {
                UserId = ownerId,
                RemindersEnabled = true,
                RepeatSeconds = 300,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
            }
        );
        var ok = await sut.GetSessionRemindersAsync(ownerId, new SessionRemindersQuery(sessionId));
        Assert.True(ok.IsSuccess);
        Assert.Equal(1, ok.Value!.TotalCount);
        var item = Assert.Single(ok.Value.Items);
        Assert.Equal(ReminderSchedule.KindWaterSalts, item.Kind);
        Assert.Null(item.NotificationId);
        Assert.Null(item.ConcurrencyVersion);
        Assert.Equal(0, uow.SaveChangesCalls);
        Assert.Equal(3, snapshotTracker.DisposeCount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task GetSessionRemindersAsync_ReconciliationOverflow_MapsToInvalidDataDisposesSnapshotWithoutWrites(
        int headroom
    )
    {
        var uow = new InMemoryReadUnitOfWork();
        uow.Settings.Add(
            new UserSettingsRow
            {
                UserId = ownerId,
                RemindersEnabled = true,
                RepeatSeconds = 300,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
            }
        );
        uow.Revisions.Add(
            new BrewPlanRevisionRow
            {
                Id = revisionId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                NameSnapshot = "IPA v1",
                CreatedAt = baseNow,
            }
        );
        var cancelledSession = CreateSession(
            ownerId,
            planId,
            revisionId,
            sessionId,
            "Cancelled",
            remindersEnabled: true,
            archivedAt: null
        );
        cancelledSession.CancelledAt = baseNow;
        uow.Sessions.Add(cancelledSession);
        uow.Notifications.Add(
            new NotificationRow
            {
                Id = Guid.Parse("dddddddd-dddd-4ddd-8ddd-ddddddddddd1"),
                UserId = ownerId,
                BrewPlanId = planId,
                BrewSessionId = sessionId,
                Kind = ReminderSchedule.KindWaterSalts,
                DeduplicationKey = $"{ReminderSchedule.KindWaterSalts}:{sessionId:D}",
                PlannedAt = baseNow.AddMinutes(-5),
                RepeatSeconds = 300,
                ScheduleGeneration = 1,
                Status = ReminderNotificationStatuses.Pending,
                ConcurrencyVersion = long.MaxValue - headroom,
                CreatedAt = baseNow.AddMinutes(-5),
                UpdatedAt = baseNow.AddMinutes(-5),
            }
        );

        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=brewbot_test;Username=u;Password=p")
            .Options;
        await using var dbContext = new BrewBotDbContext(options);
        var snapshotTracker = new SnapshotTracker();
        var sut = new ReminderReadRepository(
            uow,
            dbContext,
            new FixedTimeProvider(baseNow),
            snapshotTracker.BeginAsync
        );

        var result = await sut.GetSessionRemindersAsync(
            ownerId,
            new SessionRemindersQuery(sessionId)
        );

        if (headroom == 0)
        {
            Assert.False(result.IsSuccess);
            Assert.Equal(QueryFailureKind.InvalidData, result.Error!.Kind);
            Assert.Equal("Notifications", result.Error.Field);
        }
        else
        {
            Assert.True(result.IsSuccess);
            Assert.Equal(0, result.Value!.TotalCount);
            Assert.Empty(result.Value.Items);
        }

        Assert.Equal(1, snapshotTracker.BeginCount);
        Assert.Equal(1, snapshotTracker.DisposeCount);
        Assert.Equal(0, uow.SaveChangesCalls);
        Assert.False(dbContext.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task GetSessionRemindersAsync_WhenLoaderThrowsOverflowException_DoesNotSwallowAndDisposesSnapshot()
    {
        var sentinel = new OverflowException("sentinel-loader-overflow");
        await AssertLoaderFaultEscapesAsync(sentinel);
    }

    [Fact]
    public async Task GetSessionRemindersAsync_WhenLoaderThrowsArgumentException_DoesNotSwallowAndDisposesSnapshot()
    {
        var sentinel = new ArgumentException("sentinel-loader-argument");
        await AssertLoaderFaultEscapesAsync(sentinel);
    }

    private static async Task AssertLoaderFaultEscapesAsync<TException>(TException sentinel)
        where TException : Exception
    {
        var ownerId = Guid.Parse("11111111-1111-4111-8111-111111111111");
        var planId = Guid.Parse("22222222-2222-4222-8222-222222222222");
        var revisionId = Guid.Parse("33333333-3333-4333-8333-333333333333");
        var sessionId = Guid.Parse("44444444-4444-4444-8444-444444444444");

        var uow = new InMemoryReadUnitOfWork { UserSettingsTableFault = sentinel };
        uow.Revisions.Add(
            new BrewPlanRevisionRow
            {
                Id = revisionId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                NameSnapshot = "IPA v1",
                CreatedAt = baseNow,
            }
        );
        uow.Sessions.Add(
            CreateSession(
                ownerId,
                planId,
                revisionId,
                sessionId,
                "InProgress",
                remindersEnabled: true,
                archivedAt: null
            )
        );

        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=brewbot_test;Username=u;Password=p")
            .Options;
        await using var dbContext = new BrewBotDbContext(options);
        var snapshotTracker = new SnapshotTracker();
        var sut = new ReminderReadRepository(
            uow,
            dbContext,
            new FixedTimeProvider(baseNow),
            snapshotTracker.BeginAsync
        );

        var thrown = await Assert.ThrowsAsync<TException>(() =>
            sut.GetSessionRemindersAsync(ownerId, new SessionRemindersQuery(sessionId))
        );

        Assert.Same(sentinel, thrown);
        Assert.Equal(1, snapshotTracker.BeginCount);
        Assert.Equal(1, snapshotTracker.DisposeCount);
        Assert.Equal(0, uow.SaveChangesCalls);
        Assert.False(dbContext.ChangeTracker.HasChanges());
    }

    private static BrewSessionRow CreateSession(
        Guid userId,
        Guid brewPlanId,
        Guid planRevisionId,
        Guid id,
        string status,
        bool remindersEnabled,
        DateTimeOffset? archivedAt
    ) =>
        new()
        {
            Id = id,
            UserId = userId,
            BrewPlanId = brewPlanId,
            PlanRevisionId = planRevisionId,
            Name = "Test Session",
            Status = status,
            RemindersEnabled = remindersEnabled,
            StartedAt = baseNow.AddMinutes(-10),
            ArchivedAt = archivedAt,
            CreatedAt = baseNow.AddMinutes(-10),
            UpdatedAt = baseNow.AddMinutes(-10),
            ConcurrencyVersion = 1,
        };

    private sealed class StubActor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;
        public bool CanMutateDomain => false;
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class SnapshotTracker
    {
        public int BeginCount { get; private set; }
        public int DisposeCount { get; private set; }

        public Task<IAsyncDisposable> BeginAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.BeginCount++;
            return Task.FromResult<IAsyncDisposable>(new Handle(this));
        }

        private sealed class Handle(SnapshotTracker owner) : IAsyncDisposable
        {
            public ValueTask DisposeAsync()
            {
                owner.DisposeCount++;
                return ValueTask.CompletedTask;
            }
        }
    }

    private sealed class InMemoryReadUnitOfWork : IUnitOfWork
    {
        public List<UserSettingsRow> Settings { get; } = [];
        public List<BrewPlanRevisionRow> Revisions { get; } = [];
        public List<BrewSessionRow> Sessions { get; } = [];
        public List<BrewSessionStepRow> SessionSteps { get; } = [];
        public List<BrewPlanStepRow> PlanSteps { get; } = [];
        public List<NotificationRow> Notifications { get; } = [];
        public List<NotificationDeliveryItemRow> DeliveryItems { get; } = [];
        public List<NotificationDeliveryRow> Deliveries { get; } = [];
        public Exception? UserSettingsTableFault { get; set; }
        public int SaveChangesCalls { get; private set; }

        public IQueryable<TEntity> GetTable<TEntity>()
            where TEntity : class
        {
            if (typeof(TEntity) == typeof(UserSettingsRow))
            {
                if (this.UserSettingsTableFault is not null)
                {
                    throw this.UserSettingsTableFault;
                }

                return new AsyncEnumerableQuery<TEntity>(this.Settings.Cast<TEntity>());
            }

            if (typeof(TEntity) == typeof(BrewPlanRevisionRow))
            {
                return new AsyncEnumerableQuery<TEntity>(this.Revisions.Cast<TEntity>());
            }

            if (typeof(TEntity) == typeof(BrewSessionRow))
            {
                return new AsyncEnumerableQuery<TEntity>(this.Sessions.Cast<TEntity>());
            }

            if (typeof(TEntity) == typeof(BrewSessionStepRow))
            {
                return new AsyncEnumerableQuery<TEntity>(this.SessionSteps.Cast<TEntity>());
            }

            if (typeof(TEntity) == typeof(BrewPlanStepRow))
            {
                return new AsyncEnumerableQuery<TEntity>(this.PlanSteps.Cast<TEntity>());
            }

            if (typeof(TEntity) == typeof(NotificationRow))
            {
                return new AsyncEnumerableQuery<TEntity>(this.Notifications.Cast<TEntity>());
            }

            if (typeof(TEntity) == typeof(NotificationDeliveryItemRow))
            {
                return new AsyncEnumerableQuery<TEntity>(this.DeliveryItems.Cast<TEntity>());
            }

            if (typeof(TEntity) == typeof(NotificationDeliveryRow))
            {
                return new AsyncEnumerableQuery<TEntity>(this.Deliveries.Cast<TEntity>());
            }

            throw new NotSupportedException($"Unexpected table {typeof(TEntity).Name}.");
        }

        public IRepository<T> GetRepository<T>()
            where T : class => throw new NotSupportedException();

        public void Add<T>(T entity)
            where T : class =>
            throw new InvalidOperationException("Read query must never call Add.");

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class =>
            throw new InvalidOperationException("Read query must never call AddRange.");

        public void Remove<T>(T entity)
            where T : class =>
            throw new InvalidOperationException("Read query must never call Remove.");

        public void RemoveRange<T>(IEnumerable<T> entities)
            where T : class =>
            throw new InvalidOperationException("Read query must never call RemoveRange.");

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            this.SaveChangesCalls++;
            throw new InvalidOperationException("Read query must never call SaveChangesAsync.");
        }

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Read query must not use ExecuteAsync.");

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        ) =>
            throw new InvalidOperationException("Read query must not use default UoW transaction.");

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class AsyncEnumerableQuery<T>
        : EnumerableQuery<T>,
            IAsyncEnumerable<T>,
            IQueryable<T>
    {
        public AsyncEnumerableQuery(IEnumerable<T> enumerable)
            : base(enumerable) { }

        public AsyncEnumerableQuery(Expression expression)
            : base(expression) { }

        IQueryProvider IQueryable.Provider => new AsyncQueryProvider<T>(this);

        public IAsyncEnumerator<T> GetAsyncEnumerator(
            CancellationToken cancellationToken = default
        ) => new AsyncEnumerator<T>(this.AsEnumerable().GetEnumerator());
    }

    private sealed class AsyncQueryProvider<TEntity>(IQueryProvider inner) : IAsyncQueryProvider
    {
        public IQueryable CreateQuery(Expression expression) =>
            new AsyncEnumerableQuery<TEntity>(expression);

        public IQueryable<TElement> CreateQuery<TElement>(Expression expression) =>
            new AsyncEnumerableQuery<TElement>(expression);

        public object? Execute(Expression expression) => inner.Execute(expression);

        public TResult Execute<TResult>(Expression expression) =>
            inner.Execute<TResult>(expression);

        public TResult ExecuteAsync<TResult>(
            Expression expression,
            CancellationToken cancellationToken = default
        )
        {
            var expectedResultType = typeof(TResult).GetGenericArguments()[0];
            var executionResult = typeof(IQueryProvider)
                .GetMethod(
                    name: nameof(IQueryProvider.Execute),
                    genericParameterCount: 1,
                    types: [typeof(Expression)]
                )!
                .MakeGenericMethod(expectedResultType)
                .Invoke(inner, [expression]);

            return (TResult)
                typeof(Task)
                    .GetMethod(nameof(Task.FromResult))!
                    .MakeGenericMethod(expectedResultType)
                    .Invoke(null, [executionResult])!;
        }
    }

    private sealed class AsyncEnumerator<T>(IEnumerator<T> inner) : IAsyncEnumerator<T>
    {
        public T Current => inner.Current;

        public ValueTask DisposeAsync()
        {
            inner.Dispose();
            return ValueTask.CompletedTask;
        }

        public ValueTask<bool> MoveNextAsync() => ValueTask.FromResult(inner.MoveNext());
    }
}
