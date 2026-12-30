using System.Collections;
using System.Data;
using System.Data.Common;
using System.Text.RegularExpressions;
using BrewBotApp.Application.Notifications;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class ReminderTrackingTests
{
    private const string dummyConnectionString =
        "Host=localhost;Database=brewbot_tracking_test;Username=test;Password=test";

    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid planId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid planRevisionId = Guid.Parse(
        "33333333-3333-3333-3333-333333333333"
    );
    private static readonly Guid sessionId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid stepId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid notificationId = Guid.Parse(
        "66666666-6666-6666-6666-666666666666"
    );
    private static readonly Guid deliveryId = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private static readonly Guid identityId = Guid.Parse("88888888-8888-8888-8888-888888888888");
    private static readonly Guid operationId = Guid.Parse("99999999-9999-9999-9999-999999999999");
    private static readonly DateTimeOffset baseNow = new(2026, 12, 30, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(QueryTrackingBehavior.NoTracking)]
    [InlineData(QueryTrackingBehavior.TrackAll)]
    public async Task ReminderAcknowledgement_mutable_queries_track_under_NoTracking_and_TrackAll_while_readonly_queries_do_not(
        QueryTrackingBehavior trackingBehavior
    )
    {
        var readerInterceptor = CreateInterceptorWithRows();
        await using var db = CreateDbContext(trackingBehavior, readerInterceptor);

        var notification = await ReminderAcknowledgementWriteRepository
            .BuildTrackedNotificationQueryable(db.Set<NotificationRow>(), ownerId, notificationId)
            .SingleAsync();
        Assert.Equal(EntityState.Unchanged, db.Entry(notification).State);
        notification.Status = ReminderNotificationStatuses.Acknowledged;
        db.ChangeTracker.DetectChanges();
        Assert.Equal(EntityState.Modified, db.Entry(notification).State);

        var deliveries = await ReminderAcknowledgementWriteRepository
            .BuildAffectedUnsentDeliveriesQueryable(
                db.Set<NotificationDeliveryRow>(),
                db.Set<NotificationDeliveryItemRow>(),
                ownerId,
                notificationId
            )
            .ToListAsync();
        var delivery = Assert.Single(deliveries);
        Assert.Equal(EntityState.Unchanged, db.Entry(delivery).State);
        delivery.Status = ReminderDispatchDeliveryStatuses.Cancelled;
        db.ChangeTracker.DetectChanges();
        Assert.Equal(EntityState.Modified, db.Entry(delivery).State);

        db.ChangeTracker.Clear();

        var existingOp = await ReminderAcknowledgementWriteRepository
            .BuildExistingOperationQueryable(db.Set<DomainOperationRow>(), ownerId, "ack-key-1")
            .SingleAsync();
        Assert.Equal(operationId, existingOp.Id);

        var scope = await ReminderAcknowledgementWriteRepository
            .BuildScopeProjectionQueryable(db.Set<NotificationRow>(), ownerId, notificationId)
            .SingleAsync();
        Assert.Equal(notificationId, scope.Id);

        var audits = await ReminderAcknowledgementWriteRepository
            .BuildOperationAuditsQueryable(db.Set<DomainAuditRow>(), ownerId, operationId)
            .ToListAsync();
        Assert.Single(audits);

        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Theory]
    [InlineData(QueryTrackingBehavior.NoTracking)]
    [InlineData(QueryTrackingBehavior.TrackAll)]
    public async Task ReminderDispatch_reclaim_query_tracks_under_NoTracking_and_TrackAll_while_projection_does_not(
        QueryTrackingBehavior trackingBehavior
    )
    {
        var readerInterceptor = CreateInterceptorWithRows();
        await using var db = CreateDbContext(trackingBehavior, readerInterceptor);

        var candidates = await ReminderDispatchRepository
            .BuildCandidateUnsentDeliveriesQueryable(
                db.Set<NotificationDeliveryRow>(),
                db.Set<NotificationDeliveryItemRow>(),
                ownerId,
                [notificationId]
            )
            .ToListAsync();
        var delivery = Assert.Single(candidates);
        Assert.Equal(EntityState.Unchanged, db.Entry(delivery).State);
        delivery.Status = ReminderDispatchDeliveryStatuses.InFlight;
        delivery.Attempts += 1;
        db.ChangeTracker.DetectChanges();
        Assert.Equal(EntityState.Modified, db.Entry(delivery).State);

        db.ChangeTracker.Clear();

        var items = await ReminderDispatchRepository
            .BuildDeliveryItemsWithScopeQueryable(
                db.Set<NotificationDeliveryItemRow>(),
                db.Set<NotificationRow>(),
                ownerId,
                [deliveryId]
            )
            .ToListAsync();
        Assert.Single(items);
        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Theory]
    [InlineData(QueryTrackingBehavior.NoTracking)]
    [InlineData(QueryTrackingBehavior.TrackAll)]
    public async Task ReminderReconciliation_mutable_queries_track_under_NoTracking_and_TrackAll(
        QueryTrackingBehavior trackingBehavior
    )
    {
        var readerInterceptor = CreateInterceptorWithRows();
        await using var db = CreateDbContext(trackingBehavior, readerInterceptor);

        var notifications = await ReminderReconciliationRepository
            .BuildTrackedNotificationsQueryable(
                db.Set<NotificationRow>(),
                ownerId,
                [notificationId]
            )
            .ToListAsync();
        var notification = Assert.Single(notifications);
        Assert.Equal(EntityState.Unchanged, db.Entry(notification).State);
        notification.RepeatSeconds = 900;
        db.ChangeTracker.DetectChanges();
        Assert.Equal(EntityState.Modified, db.Entry(notification).State);

        var deliveries = await ReminderReconciliationRepository
            .BuildAffectedUnsentDeliveriesQueryable(
                db.Set<NotificationDeliveryRow>(),
                db.Set<NotificationDeliveryItemRow>(),
                ownerId,
                [notificationId]
            )
            .ToListAsync();
        var delivery = Assert.Single(deliveries);
        Assert.Equal(EntityState.Unchanged, db.Entry(delivery).State);
        delivery.Status = ReminderDispatchDeliveryStatuses.Cancelled;
        db.ChangeTracker.DetectChanges();
        Assert.Equal(EntityState.Modified, db.Entry(delivery).State);
    }

    [Theory]
    [InlineData(QueryTrackingBehavior.NoTracking)]
    [InlineData(QueryTrackingBehavior.TrackAll)]
    public async Task ReminderSend_prepare_and_finalize_queries_track_under_NoTracking_and_TrackAll(
        QueryTrackingBehavior trackingBehavior
    )
    {
        var readerInterceptor = CreateInterceptorWithRows();
        await using var db = CreateDbContext(trackingBehavior, readerInterceptor);

        var delivery = await ReminderSendRepository
            .BuildDeliveryByIdQueryable(db.Set<NotificationDeliveryRow>(), ownerId, deliveryId)
            .SingleAsync();
        Assert.Equal(EntityState.Unchanged, db.Entry(delivery).State);
        delivery.LeaseOwner = Guid.NewGuid();
        db.ChangeTracker.DetectChanges();
        Assert.Equal(EntityState.Modified, db.Entry(delivery).State);

        var notifications = await ReminderSendRepository
            .BuildNotificationsByIdsQueryable(db.Set<NotificationRow>(), ownerId, [notificationId])
            .ToListAsync();
        var notification = Assert.Single(notifications);
        Assert.Equal(EntityState.Unchanged, db.Entry(notification).State);
        notification.UpdatedAt = baseNow;
        db.ChangeTracker.DetectChanges();
        Assert.Equal(EntityState.Modified, db.Entry(notification).State);
    }

    [Theory]
    [InlineData(QueryTrackingBehavior.NoTracking)]
    [InlineData(QueryTrackingBehavior.TrackAll)]
    public async Task SessionReminderWriteRepository_shared_session_load_tracks_for_toggle_and_checkpoint_under_NoTracking_and_TrackAll(
        QueryTrackingBehavior trackingBehavior
    )
    {
        // 1. Toggle session reminders (SetSessionRemindersAsync -> LoadOwnedWritableSessionAsync)
        {
            var interceptor = CreateInterceptorWithRows(returnExistingOperation: false);
            await using var db = CreateDbContext(trackingBehavior, interceptor);
            var uow = new TrackingCaptureUnitOfWork(db);
            var repo = new SessionReminderWriteRepository(uow, db, new FixedTimeProvider(baseNow));

            var toggleCmd = new SetSessionRemindersCommand(
                "toggle-tracking-1",
                sessionId,
                ExpectedSessionConcurrencyVersion: 3L,
                RemindersEnabled: false
            );
            var prepared = new PreparedSetSessionReminders(
                toggleCmd,
                RemindersEnabled: false,
                RequestHash: new string('a', 64)
            );

            var result = await repo.SetSessionRemindersAsync(ownerId, prepared);
            Assert.True(result.IsSuccess, $"Unexpected toggle failure: {result.Error}");
            var trackedSession = Assert.Single(uow.CapturedModifiedSessions);
            Assert.Equal(sessionId, trackedSession.Id);
            Assert.False(trackedSession.RemindersEnabled);
            Assert.Equal(baseNow, trackedSession.UpdatedAt);
            Assert.Empty(uow.CapturedTrackedOperations);
        }

        // 2. Change reminder step checkpoint (ChangeReminderStepAsync -> LoadOwnedWritableSessionAsync)
        {
            var interceptor = CreateInterceptorWithRows(returnExistingOperation: false);
            await using var db = CreateDbContext(trackingBehavior, interceptor);
            var uow = new TrackingCaptureUnitOfWork(db);
            var repo = new SessionReminderWriteRepository(uow, db, new FixedTimeProvider(baseNow));

            var stepCmd = new ChangeSessionReminderStepCommand(
                "step-tracking-1",
                sessionId,
                ExpectedSessionConcurrencyVersion: 3L,
                SessionReminderStepRole.MashIn,
                SessionReminderStepAction.Set,
                stepId,
                ExpectedStepConcurrencyVersion: 2L
            );
            var prepared = new PreparedChangeSessionReminderStep(
                stepCmd,
                RequestHash: new string('b', 64)
            );

            var result = await repo.ChangeReminderStepAsync(ownerId, prepared);
            Assert.True(result.IsSuccess, $"Unexpected step change failure: {result.Error}");
            var trackedSession = Assert.Single(uow.CapturedModifiedSessions);
            Assert.Equal(sessionId, trackedSession.Id);
            Assert.Equal(stepId, trackedSession.MashInStepId);
            Assert.Equal(baseNow, trackedSession.UpdatedAt);
            Assert.Empty(uow.CapturedTrackedSteps);
            Assert.Empty(uow.CapturedTrackedOperations);
        }
    }

    private static BrewBotDbContext CreateDbContext(
        QueryTrackingBehavior trackingBehavior,
        TableRowReaderInterceptor commandInterceptor
    )
    {
        var optionsBuilder = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new OfflineDbConnection())
            .AddInterceptors(commandInterceptor);

        if (trackingBehavior != QueryTrackingBehavior.TrackAll)
        {
            optionsBuilder.UseQueryTrackingBehavior(trackingBehavior);
        }

        return new BrewBotDbContext(optionsBuilder.Options);
    }

    private static TableRowReaderInterceptor CreateInterceptorWithRows(
        bool returnExistingOperation = true
    )
    {
        var notificationRow = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["id"] = notificationId,
            ["user_id"] = ownerId,
            ["kind"] = ReminderSchedule.KindWaterSalts,
            ["brew_plan_id"] = planId,
            ["brew_session_id"] = sessionId,
            ["step_id"] = null,
            ["deduplication_key"] = $"water-salts:{sessionId:N}",
            ["planned_at"] = baseNow.AddMinutes(-10),
            ["basis_actual_start_at"] = null,
            ["delay_seconds"] = null,
            ["schedule_generation"] = 1,
            ["repeat_seconds"] = 600,
            ["status"] = ReminderNotificationStatuses.Sent,
            ["acknowledged_at"] = null,
            ["created_at"] = baseNow.AddHours(-1),
            ["updated_at"] = baseNow.AddMinutes(-10),
            ["concurrency_version"] = 2L,
        };

        var deliveryRow = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["id"] = deliveryId,
            ["user_id"] = ownerId,
            ["identity_id"] = identityId,
            ["delivery_key"] = $"reminder:{deliveryId:N}",
            ["kind"] = ReminderDispatchDeliveryKinds.Single,
            ["body"] = "Reminder body",
            ["status"] = ReminderDispatchDeliveryStatuses.InFlight,
            ["not_before"] = baseNow.AddMinutes(-5),
            ["sent_at"] = null,
            ["telegram_message_id"] = null,
            ["lease_until"] = baseNow.AddMinutes(-1),
            ["lease_owner"] = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            ["attempts"] = 1,
            ["error_code"] = null,
            ["created_at"] = baseNow.AddMinutes(-5),
            ["updated_at"] = baseNow.AddMinutes(-5),
            ["concurrency_version"] = 1L,
        };

        var deliveryItemRow = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["id"] = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
            ["user_id"] = ownerId,
            ["delivery_id"] = deliveryId,
            ["notification_id"] = notificationId,
            ["position"] = 0,
            ["created_at"] = baseNow.AddMinutes(-5),
            ["brew_plan_id"] = planId,
            ["brew_session_id"] = sessionId,
            ["status"] = ReminderNotificationStatuses.Sent,
        };

        var operationRow = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["id"] = operationId,
            ["user_id"] = ownerId,
            ["kind"] = "ReminderAcknowledgement",
            ["idempotency_key"] = "ack-key-1",
            ["request_hash"] = new string('c', 64),
            ["status"] = "Committed",
            ["target_plan_id"] = planId,
            ["target_session_id"] = sessionId,
            ["committed_at"] = baseNow.AddMinutes(-2),
            ["created_at"] = baseNow.AddMinutes(-2),
            ["updated_at"] = baseNow.AddMinutes(-2),
            ["concurrency_version"] = 1L,
        };

        var auditRow = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["id"] = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"),
            ["user_id"] = ownerId,
            ["operation_id"] = operationId,
            ["entity_kind"] = "Notification",
            ["entity_id"] = notificationId,
            ["action"] = "ReminderAcknowledgement",
            ["details"] = null,
            ["created_at"] = baseNow.AddMinutes(-2),
        };

        var sessionRow = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["id"] = sessionId,
            ["user_id"] = ownerId,
            ["brew_plan_id"] = planId,
            ["plan_revision_id"] = planRevisionId,
            ["active_calculation_id"] = null,
            ["name"] = "Tracking Proof Session",
            ["status"] = "Brewing",
            ["started_at"] = baseNow.AddHours(-1),
            ["completed_at"] = null,
            ["reminders_enabled"] = true,
            ["internal_notes"] = null,
            ["public_notes"] = null,
            ["created_at"] = baseNow.AddHours(-1),
            ["updated_at"] = baseNow.AddMinutes(-30),
            ["concurrency_version"] = 3L,
            ["archived_at"] = null,
            ["boil_step_id"] = null,
            ["mash_in_step_id"] = null,
            ["mash_out_step_id"] = null,
            ["gravity_check_step_id"] = null,
        };

        var stepRow = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["id"] = stepId,
            ["user_id"] = ownerId,
            ["brew_session_id"] = sessionId,
            ["brew_plan_id"] = planId,
            ["plan_revision_id"] = planRevisionId,
            ["kind"] = "Timed",
            ["name_snapshot"] = "Mash In",
            ["status"] = "Pending",
            ["concurrency_version"] = 2L,
        };

        return new TableRowReaderInterceptor(
            new Dictionary<string, Dictionary<string, object?>?>(StringComparer.OrdinalIgnoreCase)
            {
                ["notification"] = notificationRow,
                ["notification_delivery"] = deliveryRow,
                ["notification_delivery_item"] = deliveryItemRow,
                ["domain_operation"] = returnExistingOperation ? operationRow : null,
                ["domain_audit"] = auditRow,
                ["brew_session"] = sessionRow,
                ["brew_session_step"] = stepRow,
            }
        );
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class TrackingCaptureUnitOfWork(BrewBotDbContext dbContext) : IUnitOfWork
    {
        public List<BrewSessionRow> CapturedModifiedSessions { get; } = [];
        public List<BrewSessionStepRow> CapturedTrackedSteps { get; } = [];
        public List<DomainOperationRow> CapturedTrackedOperations { get; } = [];

        public IRepository<T> GetRepository<T>()
            where T : class => throw new NotSupportedException();

        public IQueryable<T> GetTable<T>()
            where T : class => dbContext.Set<T>();

        public void Add<T>(T entity)
            where T : class { }

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class { }

        public void Remove<T>(T entity)
            where T : class { }

        public void RemoveRange<T>(IEnumerable<T> entities)
            where T : class { }

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            dbContext.ChangeTracker.DetectChanges();
            this.CapturedModifiedSessions.AddRange(
                dbContext
                    .ChangeTracker.Entries<BrewSessionRow>()
                    .Where(e => e.State == EntityState.Modified)
                    .Select(e => e.Entity)
            );
            this.CapturedTrackedSteps.AddRange(
                dbContext.ChangeTracker.Entries<BrewSessionStepRow>().Select(e => e.Entity)
            );
            this.CapturedTrackedOperations.AddRange(
                dbContext.ChangeTracker.Entries<DomainOperationRow>().Select(e => e.Entity)
            );
            return Task.CompletedTask;
        }

        public async Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        )
        {
            var tx = await dbContext.Database.BeginTransactionAsync(cancellationToken);
            return new DbContextTransactionAdapter(tx);
        }

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private sealed class DbContextTransactionAdapter(
            Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction inner
        ) : IUnitOfWorkTransaction
        {
            public Task CommitAsync(CancellationToken cancellationToken = default) =>
                inner.CommitAsync(cancellationToken);

            public Task RollbackAsync(CancellationToken cancellationToken = default) =>
                inner.RollbackAsync(cancellationToken);

            public ValueTask DisposeAsync() => inner.DisposeAsync();
        }
    }

    private sealed class OfflineDbConnection : DbConnection
    {
        [System.Diagnostics.CodeAnalysis.AllowNull]
        public override string ConnectionString { get; set; } = dummyConnectionString;
        public override string Database => "brewbot_tracking_test";
        public override string DataSource => "localhost";
        public override string ServerVersion => "18.6";
        public override ConnectionState State => ConnectionState.Open;

        public override void ChangeDatabase(string databaseName) { }

        public override void Close() { }

        public override void Open() { }

        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) =>
            new NoOpDbTransaction(this);

        protected override DbCommand CreateDbCommand() => new OfflineDbCommand(this);
    }

    private sealed class OfflineDbCommand(DbConnection connection) : DbCommand
    {
        private readonly OfflineParameterCollection parameters = new();

        [System.Diagnostics.CodeAnalysis.AllowNull]
        public override string CommandText { get; set; } = string.Empty;
        public override int CommandTimeout { get; set; }
        public override CommandType CommandType { get; set; }
        public override bool DesignTimeVisible { get; set; }
        public override UpdateRowSource UpdatedRowSource { get; set; }

        [System.Diagnostics.CodeAnalysis.AllowNull]
        protected override DbConnection DbConnection { get; set; } = connection;
        protected override DbParameterCollection DbParameterCollection => this.parameters;
        protected override DbTransaction? DbTransaction { get; set; }

        public override void Cancel() { }

        public override int ExecuteNonQuery() => 0;

        public override object? ExecuteScalar() => null;

        public override void Prepare() { }

        protected override DbParameter CreateDbParameter() => new Npgsql.NpgsqlParameter();

        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) =>
            new SingleRowDictionaryReader([], null);
    }

    private sealed class OfflineParameterCollection : DbParameterCollection
    {
        private readonly List<DbParameter> items = [];

        public override int Count => this.items.Count;
        public override object SyncRoot => this.items;

        public override int Add(object value)
        {
            this.items.Add((DbParameter)value);
            return this.items.Count - 1;
        }

        public override void AddRange(Array values)
        {
            foreach (var v in values)
            {
                this.Add(v!);
            }
        }

        public override void Clear() => this.items.Clear();

        public override bool Contains(object value) => this.items.Contains((DbParameter)value);

        public override bool Contains(string value) =>
            this.items.Any(p => p.ParameterName == value);

        public override void CopyTo(Array array, int index) =>
            ((ICollection)this.items).CopyTo(array, index);

        public override IEnumerator GetEnumerator() => this.items.GetEnumerator();

        public override int IndexOf(object value) => this.items.IndexOf((DbParameter)value);

        public override int IndexOf(string parameterName) =>
            this.items.FindIndex(p => p.ParameterName == parameterName);

        public override void Insert(int index, object value) =>
            this.items.Insert(index, (DbParameter)value);

        public override void Remove(object value) => this.items.Remove((DbParameter)value);

        public override void RemoveAt(int index) => this.items.RemoveAt(index);

        public override void RemoveAt(string parameterName)
        {
            var idx = this.IndexOf(parameterName);
            if (idx >= 0)
            {
                this.items.RemoveAt(idx);
            }
        }

        protected override DbParameter GetParameter(int index) => this.items[index];

        protected override DbParameter GetParameter(string parameterName) =>
            this.items[this.IndexOf(parameterName)];

        protected override void SetParameter(int index, DbParameter value) =>
            this.items[index] = value;

        protected override void SetParameter(string parameterName, DbParameter value) =>
            this.items[this.IndexOf(parameterName)] = value;
    }

    private sealed class NoOpDbTransaction(DbConnection connection) : DbTransaction
    {
        public override IsolationLevel IsolationLevel => IsolationLevel.ReadCommitted;
        protected override DbConnection DbConnection => connection;

        public override void Commit() { }

        public override void Rollback() { }
    }

    private sealed class TableRowReaderInterceptor(
        IReadOnlyDictionary<string, Dictionary<string, object?>?> rowsByTable
    ) : DbCommandInterceptor
    {
        private static readonly Regex fromTablePattern = new(
            @"\bFROM\s+(?:""?[a-z_]+""?\.)?""?(?<table>[a-z_]+)""?",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled
        );

        private static readonly Regex selectClausePattern = new(
            @"^\s*SELECT\s+(?<cols>.+?)\s+FROM\b",
            RegexOptions.IgnoreCase
                | RegexOptions.Singleline
                | RegexOptions.CultureInvariant
                | RegexOptions.Compiled
        );

        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result
        ) => InterceptionResult<int>.SuppressWithResult(0);

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result
        ) => InterceptionResult<DbDataReader>.SuppressWithResult(this.CreateReader(command));

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        ) =>
            ValueTask.FromResult(
                InterceptionResult<DbDataReader>.SuppressWithResult(this.CreateReader(command))
            );

        private DbDataReader CreateReader(DbCommand command)
        {
            var sql = command.CommandText;
            var tableMatch = fromTablePattern.Match(sql);
            if (!tableMatch.Success)
            {
                return new SingleRowDictionaryReader([], null);
            }

            var table = tableMatch.Groups["table"].Value;
            if (!rowsByTable.TryGetValue(table, out var row) || row is null)
            {
                return new SingleRowDictionaryReader([], null);
            }

            var selectMatch = selectClausePattern.Match(sql);
            if (!selectMatch.Success)
            {
                return new SingleRowDictionaryReader([], null);
            }

            var rawCols = selectMatch.Groups["cols"].Value.Split(',');
            var columns = new string[rawCols.Length];
            for (var i = 0; i < rawCols.Length; i++)
            {
                var segment = rawCols[i].Trim();
                var asIndex = segment.IndexOf(" AS ", StringComparison.OrdinalIgnoreCase);
                if (asIndex >= 0)
                {
                    segment = segment[..asIndex].Trim();
                }

                var dotIndex = segment.LastIndexOf('.');
                if (dotIndex >= 0)
                {
                    segment = segment[(dotIndex + 1)..];
                }

                columns[i] = segment.Trim('"', ' ', '\r', '\n', '\t');
            }

            return new SingleRowDictionaryReader(columns, row);
        }
    }

    private sealed class SingleRowDictionaryReader(
        string[] columns,
        IReadOnlyDictionary<string, object?>? row
    ) : DbDataReader
    {
        private int readIndex = -1;

        public override int FieldCount => columns.Length;
        public override bool HasRows => row is not null;
        public override bool IsClosed => false;
        public override int RecordsAffected => 0;
        public override int Depth => 0;

        public override object this[int ordinal] => this.GetValue(ordinal);
        public override object this[string name] => this.GetValue(this.GetOrdinal(name));

        public override bool Read()
        {
            if (row is null || this.readIndex >= 0)
            {
                return false;
            }

            this.readIndex = 0;
            return true;
        }

        public override Task<bool> ReadAsync(CancellationToken cancellationToken) =>
            Task.FromResult(this.Read());

        public override bool NextResult() => false;

        public override Task<bool> NextResultAsync(CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public override bool IsDBNull(int ordinal) => this.GetRaw(ordinal) is null;

        public override Task<bool> IsDBNullAsync(
            int ordinal,
            CancellationToken cancellationToken
        ) => Task.FromResult(this.IsDBNull(ordinal));

        public override object GetValue(int ordinal) => this.GetRaw(ordinal) ?? DBNull.Value;

        public override T GetFieldValue<T>(int ordinal) => (T)this.GetRaw(ordinal)!;

        public override Task<T> GetFieldValueAsync<T>(
            int ordinal,
            CancellationToken cancellationToken
        ) => Task.FromResult(this.GetFieldValue<T>(ordinal));

        public override bool GetBoolean(int ordinal) => (bool)this.GetRaw(ordinal)!;

        public override byte GetByte(int ordinal) => (byte)this.GetRaw(ordinal)!;

        public override char GetChar(int ordinal) => (char)this.GetRaw(ordinal)!;

        public override DateTime GetDateTime(int ordinal) => (DateTime)this.GetRaw(ordinal)!;

        public override decimal GetDecimal(int ordinal) => (decimal)this.GetRaw(ordinal)!;

        public override double GetDouble(int ordinal) => (double)this.GetRaw(ordinal)!;

        public override float GetFloat(int ordinal) => (float)this.GetRaw(ordinal)!;

        public override Guid GetGuid(int ordinal) => (Guid)this.GetRaw(ordinal)!;

        public override short GetInt16(int ordinal) => (short)this.GetRaw(ordinal)!;

        public override int GetInt32(int ordinal) => (int)this.GetRaw(ordinal)!;

        public override long GetInt64(int ordinal) => (long)this.GetRaw(ordinal)!;

        public override string GetString(int ordinal) => (string)this.GetRaw(ordinal)!;

        public override string GetName(int ordinal) => columns[ordinal];

        public override int GetOrdinal(string name) =>
            Array.FindIndex(
                columns,
                c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase)
            );

        public override string GetDataTypeName(int ordinal) => this.GetFieldType(ordinal).Name;

        public override Type GetFieldType(int ordinal) =>
            this.GetRaw(ordinal)?.GetType() ?? typeof(object);

        public override int GetValues(object[] values)
        {
            var count = Math.Min(values.Length, columns.Length);
            for (var i = 0; i < count; i++)
            {
                values[i] = this.GetValue(i);
            }

            return count;
        }

        public override long GetBytes(
            int ordinal,
            long dataOffset,
            byte[]? buffer,
            int bufferOffset,
            int length
        ) => throw new NotSupportedException();

        public override long GetChars(
            int ordinal,
            long dataOffset,
            char[]? buffer,
            int bufferOffset,
            int length
        ) => throw new NotSupportedException();

        public override IEnumerator GetEnumerator() => throw new NotSupportedException();

        private object? GetRaw(int ordinal)
        {
            var column = columns[ordinal];
            if (row is not null && row.TryGetValue(column, out var value))
            {
                return value;
            }

            return null;
        }
    }
}
