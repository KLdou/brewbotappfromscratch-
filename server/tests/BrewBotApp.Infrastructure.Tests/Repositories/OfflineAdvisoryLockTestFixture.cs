using System.Collections;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

internal sealed class OfflineAdvisoryLockTestFixture
{
    public sealed record CapturedLockCommand(
        string CommandText,
        long? LockKey,
        CancellationToken CancellationToken
    );

    public sealed class RecordingDbConnection : DbConnection
    {
        private ConnectionState state = ConnectionState.Closed;

        public int OpenCount { get; private set; }
        public int CloseCount { get; private set; }
        public int BeginTransactionCount { get; private set; }
        public List<RecordingDbTransaction> Transactions { get; } = [];

        [AllowNull]
        public override string ConnectionString { get; set; } = string.Empty;

        public override string Database => "brewbot_offline_test";
        public override string DataSource => "localhost";
        public override string ServerVersion => "16.0";
        public override ConnectionState State => this.state;

        public override void ChangeDatabase(string databaseName) { }

        public override void Close()
        {
            this.CloseCount++;
            this.state = ConnectionState.Closed;
        }

        public override void Open()
        {
            this.OpenCount++;
            this.state = ConnectionState.Open;
        }

        public override Task OpenAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.OpenCount++;
            this.state = ConnectionState.Open;
            return Task.CompletedTask;
        }

        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel)
        {
            this.BeginTransactionCount++;
            var tx = new RecordingDbTransaction(this, isolationLevel);
            this.Transactions.Add(tx);
            return tx;
        }

        protected override DbCommand CreateDbCommand() => new RecordingDbCommand(this);
    }

    public sealed class RecordingDbTransaction(
        RecordingDbConnection connection,
        IsolationLevel isolationLevel
    ) : DbTransaction
    {
        public int CommitCount { get; private set; }
        public int RollbackCount { get; private set; }
        public int DisposeCount { get; private set; }

        public override IsolationLevel IsolationLevel { get; } = isolationLevel;
        protected override DbConnection DbConnection { get; } = connection;

        public override void Commit() => this.CommitCount++;

        public override Task CommitAsync(CancellationToken cancellationToken = default)
        {
            this.CommitCount++;
            return Task.CompletedTask;
        }

        public override void Rollback() => this.RollbackCount++;

        public override Task RollbackAsync(CancellationToken cancellationToken = default)
        {
            this.RollbackCount++;
            return Task.CompletedTask;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                this.DisposeCount++;
            }

            base.Dispose(disposing);
        }

        public override ValueTask DisposeAsync()
        {
            this.DisposeCount++;
            return ValueTask.CompletedTask;
        }
    }

    public sealed class RecordingLockCommandInterceptor : DbCommandInterceptor
    {
        public List<CapturedLockCommand> Commands { get; } = [];

        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result
        )
        {
            Record(command, CancellationToken.None);
            return InterceptionResult<int>.SuppressWithResult(0);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            Record(command, cancellationToken);
            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));
        }

        private void Record(DbCommand command, CancellationToken cancellationToken)
        {
            long? lockKey = null;
            if (
                command.CommandText.Contains("pg_advisory_xact_lock", StringComparison.Ordinal)
                && command.Parameters.Count > 0
                && command.Parameters[0].Value is long parsedKey
            )
            {
                lockKey = parsedKey;
            }

            this.Commands.Add(
                new CapturedLockCommand(command.CommandText, lockKey, cancellationToken)
            );
        }
    }

    public static (
        BrewBotDbContext Db,
        RecordingDbConnection Connection,
        RecordingLockCommandInterceptor Interceptor
    ) CreateContext(DateTimeOffset now)
    {
        var connection = new RecordingDbConnection();
        var interceptor = new RecordingLockCommandInterceptor();
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(connection)
            .AddInterceptors(interceptor)
            .Options;
        var db = new BrewBotDbContext(options, new FixedTimeProvider(now));
        return (db, connection, interceptor);
    }

    public static RecordingDbTransaction AttachExternalTransaction(
        BrewBotDbContext db,
        RecordingDbConnection connection
    )
    {
        connection.Open();
        var tx = new RecordingDbTransaction(connection, IsolationLevel.ReadCommitted);
        db.Database.UseTransaction(tx);
        return tx;
    }

    public static BrewBotDbContext AttachOfflineTransaction(BrewBotDbContext db)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            connection.Open();
        }

        db.Database.UseTransaction(
            new OfflineDbTransaction(connection, IsolationLevel.ReadCommitted)
        );
        return db;
    }

    public sealed class OfflineDbTransaction(DbConnection connection, IsolationLevel isolationLevel)
        : DbTransaction
    {
        public override IsolationLevel IsolationLevel { get; } = isolationLevel;
        protected override DbConnection DbConnection { get; } = connection;

        public override void Commit() { }

        public override void Rollback() { }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class RecordingDbCommand(RecordingDbConnection connection) : DbCommand
    {
        private readonly RecordingDbParameterCollection parameters = new();

        [AllowNull]
        public override string CommandText { get; set; } = string.Empty;

        public override int CommandTimeout { get; set; }
        public override CommandType CommandType { get; set; } = CommandType.Text;
        public override bool DesignTimeVisible { get; set; }
        public override UpdateRowSource UpdatedRowSource { get; set; }
        protected override DbConnection? DbConnection { get; set; } = connection;
        protected override DbParameterCollection DbParameterCollection => this.parameters;
        protected override DbTransaction? DbTransaction { get; set; }

        public override void Cancel() { }

        public override int ExecuteNonQuery() => 0;

        public override object? ExecuteScalar() => null;

        public override void Prepare() { }

        protected override DbParameter CreateDbParameter() => new RecordingDbParameter();

        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) =>
            throw new NotSupportedException();
    }

    private sealed class RecordingDbParameter : DbParameter
    {
        public override DbType DbType { get; set; }
        public override ParameterDirection Direction { get; set; }
        public override bool IsNullable { get; set; }

        [AllowNull]
        public override string ParameterName { get; set; } = string.Empty;

        public override int Size { get; set; }

        [AllowNull]
        public override string SourceColumn { get; set; } = string.Empty;

        public override bool SourceColumnNullMapping { get; set; }
        public override object? Value { get; set; }

        public override void ResetDbType() { }
    }

    private sealed class RecordingDbParameterCollection : DbParameterCollection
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
            foreach (var value in values)
            {
                this.items.Add((DbParameter)value!);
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
            var idx = IndexOf(parameterName);
            if (idx >= 0)
            {
                this.items.RemoveAt(idx);
            }
        }

        protected override DbParameter GetParameter(int index) => this.items[index];

        protected override DbParameter GetParameter(string parameterName) =>
            this.items[IndexOf(parameterName)];

        protected override void SetParameter(int index, DbParameter value) =>
            this.items[index] = value;

        protected override void SetParameter(string parameterName, DbParameter value) =>
            this.items[IndexOf(parameterName)] = value;
    }
}
