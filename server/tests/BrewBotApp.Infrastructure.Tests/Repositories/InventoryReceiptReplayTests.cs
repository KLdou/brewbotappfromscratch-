using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class InventoryReceiptReplayTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid packageId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid transactionId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly string validHash = new('a', 64);
    private static readonly DateTimeOffset committedAt = new(2026, 12, 2, 16, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Valid_replay_returns_committed_dto_and_completes_via_rollback_clean_without_commit()
    {
        var opId = Guid.NewGuid();
        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = "RecordInventoryReceipt",
                IdempotencyKey = "receipt-replay",
                RequestHash = validHash,
                Status = "Committed",
                CommittedAt = committedAt,
                CreatedAt = committedAt,
                UpdatedAt = committedAt,
                ConcurrencyVersion = 1L,
            },
        ]);
        uow.RegisterTable([
            new InventoryItemRow
            {
                Id = packageId,
                UserId = ownerId,
                OriginalName = "Cascade",
                InitialAmount = 250m,
                CurrentAmount = 120m,
                InitialUnit = "g",
                PackageState = "Open",
                CreatedAt = committedAt,
                UpdatedAt = committedAt.AddHours(2),
                ConcurrencyVersion = 3L,
            },
        ]);
        uow.RegisterTable([
            new InventoryTransactionRow
            {
                Id = transactionId,
                UserId = ownerId,
                InventoryItemId = packageId,
                OperationId = opId,
                LineNumber = 0,
                Kind = "Receipt",
                AmountDelta = 250m,
                CreatedAt = committedAt,
            },
        ]);

        await using var db = CreateDummyDbContext();
        var repo = new InventoryReceiptRepository(uow, db, new FixedTimeProvider(committedAt));

        var result = await repo.RecordReceiptAsync(
            ownerId,
            new PreparedInventoryReceipt(
                "receipt-replay",
                validHash,
                "Cascade",
                250m,
                "g",
                null,
                "Hop",
                null
            )
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var value = result.Value!;
        Assert.True(value.WasReplayed);
        Assert.Equal(opId, value.OperationId);
        Assert.Equal(packageId, value.InventoryItemId);
        Assert.Equal(transactionId, value.InventoryTransactionId);
        Assert.Equal(250m, value.ReceivedAmount);
        Assert.Equal("g", value.Unit);
        Assert.Equal(committedAt, value.CommittedAt);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.Equal(0, uow.CommitCallCount);
        Assert.Equal(1, uow.RollbackCleanCallCount);
        Assert.Empty(uow.AddedEntities);
    }

    [Theory]
    [InlineData("hash-mismatch")]
    [InlineData("kind-mismatch")]
    [InlineData("non-committed")]
    public async Task Replay_conflict_fails_without_commit_or_rollback_clean(string scenario)
    {
        var opId = Guid.NewGuid();
        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = scenario == "kind-mismatch" ? "OtherKind" : "RecordInventoryReceipt",
                IdempotencyKey = "receipt-conflict",
                RequestHash = scenario == "hash-mismatch" ? new string('b', 64) : validHash,
                Status = scenario == "non-committed" ? "Prepared" : "Committed",
                CommittedAt = committedAt,
                CreatedAt = committedAt,
                UpdatedAt = committedAt,
                ConcurrencyVersion = 1L,
            },
        ]);

        await using var db = CreateDummyDbContext();
        var repo = new InventoryReceiptRepository(uow, db, new FixedTimeProvider(committedAt));

        var result = await repo.RecordReceiptAsync(
            ownerId,
            new PreparedInventoryReceipt(
                "receipt-conflict",
                validHash,
                "Cascade",
                250m,
                "g",
                null,
                "Hop",
                null
            )
        );

        Assert.Equal(
            new CommandError(
                CommandFailureKind.Conflict,
                nameof(PreparedInventoryReceipt.IdempotencyKey)
            ),
            result.Error
        );
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.Equal(0, uow.CommitCallCount);
        Assert.Equal(0, uow.RollbackCleanCallCount);
    }

    [Fact]
    public async Task Replay_with_missing_committed_at_returns_invalid_data_without_commit()
    {
        var opId = Guid.NewGuid();
        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = "RecordInventoryReceipt",
                IdempotencyKey = "receipt-invalid",
                RequestHash = validHash,
                Status = "Committed",
                CommittedAt = null,
                CreatedAt = committedAt,
                UpdatedAt = committedAt,
                ConcurrencyVersion = 1L,
            },
        ]);

        await using var db = CreateDummyDbContext();
        var repo = new InventoryReceiptRepository(uow, db, new FixedTimeProvider(committedAt));

        var result = await repo.RecordReceiptAsync(
            ownerId,
            new PreparedInventoryReceipt(
                "receipt-invalid",
                validHash,
                "Cascade",
                250m,
                "g",
                null,
                "Hop",
                null
            )
        );

        Assert.Equal(
            new CommandError(
                CommandFailureKind.InvalidData,
                nameof(PreparedInventoryReceipt.IdempotencyKey)
            ),
            result.Error
        );
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.Equal(0, uow.CommitCallCount);
        Assert.Equal(0, uow.RollbackCleanCallCount);
    }

    private static BrewBotDbContext CreateDummyDbContext()
    {
        var dbOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(new SuppressLockCommandInterceptor())
            .Options;
        return OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(dbOptions, new FixedTimeProvider(committedAt))
        );
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class SuppressOpenDbConnection : DbConnection
    {
        [AllowNull]
        public override string ConnectionString { get; set; } = string.Empty;
        public override string Database => "unused";
        public override string DataSource => "unused";
        public override string ServerVersion => "18.0";
        public override System.Data.ConnectionState State => System.Data.ConnectionState.Open;

        public override void ChangeDatabase(string databaseName) { }

        public override void Close() { }

        public override void Open() { }

        public override Task OpenAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        protected override DbTransaction BeginDbTransaction(
            System.Data.IsolationLevel isolationLevel
        ) => throw new NotSupportedException();

        protected override DbCommand CreateDbCommand() => new SuppressDbCommand(this);
    }

    private sealed class SuppressDbCommand(DbConnection connection) : DbCommand
    {
        private readonly DbParameterCollection parameters = new SuppressParameterCollection();

        [AllowNull]
        public override string CommandText { get; set; } = string.Empty;
        public override int CommandTimeout { get; set; }
        public override System.Data.CommandType CommandType { get; set; }
        public override bool DesignTimeVisible { get; set; }
        public override System.Data.UpdateRowSource UpdatedRowSource { get; set; }

        [AllowNull]
        protected override DbConnection DbConnection { get; set; } = connection;
        protected override DbParameterCollection DbParameterCollection => this.parameters;
        protected override DbTransaction? DbTransaction { get; set; }

        public override void Cancel() { }

        public override int ExecuteNonQuery() => 0;

        public override object? ExecuteScalar() => null;

        public override void Prepare() { }

        protected override DbParameter CreateDbParameter() => new SuppressDbParameter();

        protected override DbDataReader ExecuteDbDataReader(System.Data.CommandBehavior behavior) =>
            throw new NotSupportedException();
    }

    private sealed class SuppressDbParameter : DbParameter
    {
        public override System.Data.DbType DbType { get; set; }
        public override System.Data.ParameterDirection Direction { get; set; }
        public override bool IsNullable { get; set; }

        [AllowNull]
        public override string ParameterName { get; set; } = string.Empty;

        [AllowNull]
        public override string SourceColumn { get; set; } = string.Empty;
        public override object? Value { get; set; }
        public override bool SourceColumnNullMapping { get; set; }
        public override int Size { get; set; }

        public override void ResetDbType() { }
    }

    private sealed class SuppressParameterCollection : DbParameterCollection
    {
        private readonly List<object> items = [];
        public override int Count => this.items.Count;
        public override object SyncRoot => this.items;

        public override int Add(object value)
        {
            this.items.Add(value);
            return this.items.Count - 1;
        }

        public override void AddRange(Array values)
        {
            foreach (var v in values)
            {
                this.items.Add(v!);
            }
        }

        public override void Clear() => this.items.Clear();

        public override bool Contains(object value) => this.items.Contains(value);

        public override bool Contains(string value) => false;

        public override void CopyTo(Array array, int index) =>
            this.items.ToArray().CopyTo(array, index);

        public override System.Collections.IEnumerator GetEnumerator() =>
            this.items.GetEnumerator();

        public override int IndexOf(object value) => this.items.IndexOf(value);

        public override int IndexOf(string parameterName) => -1;

        public override void Insert(int index, object value) => this.items.Insert(index, value);

        public override void Remove(object value) => this.items.Remove(value);

        public override void RemoveAt(int index) => this.items.RemoveAt(index);

        public override void RemoveAt(string parameterName) { }

        protected override DbParameter GetParameter(int index) => (DbParameter)this.items[index];

        protected override DbParameter GetParameter(string parameterName) =>
            throw new NotSupportedException();

        protected override void SetParameter(int index, DbParameter value) =>
            this.items[index] = value;

        protected override void SetParameter(string parameterName, DbParameter value) { }
    }

    private sealed class SuppressLockCommandInterceptor : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));
    }
}
