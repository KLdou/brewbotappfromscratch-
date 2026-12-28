using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Balances;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class InventoryBalanceReplayTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid packageId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid planA = Guid.Parse("cccccccc-0000-0000-0000-000000000001");
    private static readonly Guid planB = Guid.Parse("cccccccc-0000-0000-0000-000000000002");

    [Fact]
    public async Task Valid_replay_succeeds_independently_of_later_package_archive_or_stock_changes()
    {
        var committedAt = new DateTimeOffset(2026, 12, 2, 16, 0, 0, TimeSpan.Zero);
        var auditJson = $$"""
            {
              "schemaVersion": 1,
              "shortfalls": [
                { "scope": "Package", "missingAmount": 27, "brewPlanIds": ["{{planA}}"] },
                { "scope": "CanonicalPool", "missingAmount": 40, "brewPlanIds": ["{{planB}}"] }
              ]
            }
            """;

        var repository = CreateRepository(
            remainingAmount: 73m,
            unit: "g",
            expectedConcurrencyVersion: 1L,
            persistedDelta: -100m,
            persistedUnit: "g",
            committedAt: committedAt,
            auditJson: auditJson,
            liveCurrentAmount: 999m,
            liveConcurrencyVersion: 9L,
            liveArchivedAt: committedAt.AddHours(1),
            out var correction,
            out var uow
        );

        var result = await repository.CorrectPackageBalanceAsync(ownerId, correction);

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var value = result.Value!;
        Assert.True(value.WasReplayed);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.Equal(0, uow.CommitCallCount);
        Assert.Equal(1, uow.RollbackCleanCallCount);
        Assert.Equal(173m, value.PreviousAmount);
        Assert.Equal(73m, value.CorrectedAmount);
        Assert.Equal(-100m, value.DeltaAmount);
        Assert.Equal("g", value.Unit);
        Assert.Equal(2L, value.ResultingConcurrencyVersion);
        Assert.Equal(committedAt, value.CommittedAt);
        Assert.Equal(2, value.Shortfalls.Count);
        Assert.Equal(InventoryBalanceShortfallScope.Package, value.Shortfalls[0].Scope);
        Assert.Equal(27m, value.Shortfalls[0].MissingAmount);
        Assert.Equal([planA], value.Shortfalls[0].BrewPlanIds);
        Assert.Equal(InventoryBalanceShortfallScope.CanonicalPool, value.Shortfalls[1].Scope);
        Assert.Equal(40m, value.Shortfalls[1].MissingAmount);
        Assert.Equal([planB], value.Shortfalls[1].BrewPlanIds);
    }

    [Fact]
    public async Task Replays_a_shortfall_above_the_limit_of_one_reservation()
    {
        var committedAt = new DateTimeOffset(2026, 12, 2, 16, 0, 0, TimeSpan.Zero);
        var auditJson = $$"""
            {
              "schemaVersion": 1,
              "shortfalls": [
                { "scope": "CanonicalPool", "missingAmount": 1200000000000, "brewPlanIds": ["{{planA}}", "{{planB}}"] }
              ]
            }
            """;
        var repository = CreateRepository(
            remainingAmount: 0m,
            unit: "g",
            expectedConcurrencyVersion: 1L,
            persistedDelta: -100m,
            persistedUnit: "g",
            committedAt: committedAt,
            auditJson: auditJson,
            liveCurrentAmount: 0m,
            liveConcurrencyVersion: 2L,
            liveArchivedAt: null,
            out var correction
        );

        var result = await repository.CorrectPackageBalanceAsync(ownerId, correction);

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var shortfall = Assert.Single(result.Value!.Shortfalls);
        Assert.Equal(1_200_000_000_000m, shortfall.MissingAmount);
        Assert.Equal([planA, planB], shortfall.BrewPlanIds);
    }

    [Fact]
    public async Task Valid_each_replay_with_integer_delta_and_empty_shortfalls_succeeds()
    {
        var committedAt = new DateTimeOffset(2026, 12, 2, 16, 0, 0, TimeSpan.Zero);
        var repository = CreateRepository(
            remainingAmount: 2m,
            unit: "each",
            expectedConcurrencyVersion: 3L,
            persistedDelta: -3m,
            persistedUnit: "each",
            committedAt: committedAt,
            auditJson: """{"schemaVersion":1,"shortfalls":[]}""",
            liveCurrentAmount: 2m,
            liveConcurrencyVersion: 4L,
            liveArchivedAt: null,
            out var correction
        );

        var result = await repository.CorrectPackageBalanceAsync(ownerId, correction);

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.True(result.Value!.WasReplayed);
        Assert.Equal(5m, result.Value.PreviousAmount);
        Assert.Equal(2m, result.Value.CorrectedAmount);
        Assert.Equal(-3m, result.Value.DeltaAmount);
        Assert.Equal(4L, result.Value.ResultingConcurrencyVersion);
        Assert.Empty(result.Value.Shortfalls);
    }

    [Theory]
    [InlineData("previous-exceeds-numeric-18-6")]
    [InlineData("previous-negative")]
    [InlineData("each-fractional-delta")]
    [InlineData("audit-duplicate-package-scope")]
    [InlineData("audit-duplicate-pool-scope")]
    [InlineData("audit-reversed-scope-order")]
    [InlineData("audit-numeric-enum-string")]
    [InlineData("audit-lowercase-scope-string")]
    public async Task Corrupted_historical_delta_or_audit_snapshot_returns_invalid_data_on_idempotency_key(
        string scenario
    )
    {
        var committedAt = new DateTimeOffset(2026, 12, 2, 16, 0, 0, TimeSpan.Zero);
        var validAuditJson = $$"""
            {
              "schemaVersion": 1,
              "shortfalls": [
                { "scope": "Package", "missingAmount": 27, "brewPlanIds": ["{{planA}}"] }
              ]
            }
            """;

        (decimal remaining, string unit, decimal delta, string auditJson) = scenario switch
        {
            "previous-exceeds-numeric-18-6" => (999_999_999_999.999999m, "g", -1m, validAuditJson),
            "previous-negative" => (50m, "g", 100m, validAuditJson),
            "each-fractional-delta" => (
                2m,
                "each",
                -1.5m,
                """{"schemaVersion":1,"shortfalls":[]}"""
            ),
            "audit-duplicate-package-scope" => (
                73m,
                "g",
                -100m,
                $$"""
                {
                  "schemaVersion": 1,
                  "shortfalls": [
                    { "scope": "Package", "missingAmount": 10, "brewPlanIds": ["{{planA}}"] },
                    { "scope": "Package", "missingAmount": 20, "brewPlanIds": ["{{planB}}"] }
                  ]
                }
                """
            ),
            "audit-duplicate-pool-scope" => (
                73m,
                "g",
                -100m,
                $$"""
                {
                  "schemaVersion": 1,
                  "shortfalls": [
                    { "scope": "CanonicalPool", "missingAmount": 10, "brewPlanIds": ["{{planA}}"] },
                    { "scope": "CanonicalPool", "missingAmount": 20, "brewPlanIds": ["{{planB}}"] }
                  ]
                }
                """
            ),
            "audit-reversed-scope-order" => (
                73m,
                "g",
                -100m,
                $$"""
                {
                  "schemaVersion": 1,
                  "shortfalls": [
                    { "scope": "CanonicalPool", "missingAmount": 40, "brewPlanIds": ["{{planB}}"] },
                    { "scope": "Package", "missingAmount": 27, "brewPlanIds": ["{{planA}}"] }
                  ]
                }
                """
            ),
            "audit-numeric-enum-string" => (
                73m,
                "g",
                -100m,
                $$"""
                {
                  "schemaVersion": 1,
                  "shortfalls": [
                    { "scope": "0", "missingAmount": 27, "brewPlanIds": ["{{planA}}"] }
                  ]
                }
                """
            ),
            "audit-lowercase-scope-string" => (
                73m,
                "g",
                -100m,
                $$"""
                {
                  "schemaVersion": 1,
                  "shortfalls": [
                    { "scope": "package", "missingAmount": 27, "brewPlanIds": ["{{planA}}"] }
                  ]
                }
                """
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var repository = CreateRepository(
            remainingAmount: remaining,
            unit: unit,
            expectedConcurrencyVersion: 1L,
            persistedDelta: delta,
            persistedUnit: unit,
            committedAt: committedAt,
            auditJson: auditJson,
            liveCurrentAmount: remaining,
            liveConcurrencyVersion: 2L,
            liveArchivedAt: null,
            out var correction
        );

        var result = await repository.CorrectPackageBalanceAsync(ownerId, correction);

        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"),
            result.Error
        );
    }

    private static InventoryBalanceRepository CreateRepository(
        decimal remainingAmount,
        string unit,
        long expectedConcurrencyVersion,
        decimal persistedDelta,
        string persistedUnit,
        DateTimeOffset committedAt,
        string auditJson,
        decimal liveCurrentAmount,
        long liveConcurrencyVersion,
        DateTimeOffset? liveArchivedAt,
        out PreparedInventoryBalanceCorrection correction
    ) =>
        CreateRepository(
            remainingAmount,
            unit,
            expectedConcurrencyVersion,
            persistedDelta,
            persistedUnit,
            committedAt,
            auditJson,
            liveCurrentAmount,
            liveConcurrencyVersion,
            liveArchivedAt,
            out correction,
            out _
        );

    private static InventoryBalanceRepository CreateRepository(
        decimal remainingAmount,
        string unit,
        long expectedConcurrencyVersion,
        decimal persistedDelta,
        string persistedUnit,
        DateTimeOffset committedAt,
        string auditJson,
        decimal liveCurrentAmount,
        long liveConcurrencyVersion,
        DateTimeOffset? liveArchivedAt,
        out PreparedInventoryBalanceCorrection correction,
        out RepositoryTestUnitOfWork uow
    )
    {
        var operationId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var key = $"replay-key-{Guid.NewGuid():N}";
        const string reason = "Manual balance correction";
        var captureRepo = new CapturePreparedRepository();
        var commands = new InventoryBalanceCommands(
            captureRepo,
            new CommandAccessService(new FixedActor(ownerId))
        );
        commands
            .CorrectPackageBalanceAsync(
                new CorrectInventoryPackageBalanceCommand(
                    key,
                    packageId,
                    remainingAmount,
                    unit,
                    expectedConcurrencyVersion,
                    reason,
                    null
                )
            )
            .GetAwaiter()
            .GetResult();
        correction = captureRepo.Captured!;
        var requestHash = correction.RequestHash;

        uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new DomainOperationRow
            {
                Id = operationId,
                UserId = ownerId,
                Kind = "CorrectInventoryPackageBalance",
                IdempotencyKey = key,
                RequestHash = requestHash,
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
                OriginalName = "Pilsner",
                InitialAmount = 173m,
                InitialUnit = persistedUnit,
                CurrentAmount = liveCurrentAmount,
                PackageState = "Open",
                ArchivedAt = liveArchivedAt,
                CreatedAt = committedAt,
                UpdatedAt = committedAt,
                ConcurrencyVersion = liveConcurrencyVersion,
            },
        ]);
        uow.RegisterTable([
            new InventoryTransactionRow
            {
                Id = transactionId,
                UserId = ownerId,
                InventoryItemId = packageId,
                OperationId = operationId,
                LineNumber = 0,
                Kind = "ManualAdjustment",
                AmountDelta = persistedDelta,
                Reason = reason,
                CreatedAt = committedAt,
            },
        ]);
        uow.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = operationId,
                EntityKind = "InventoryItem",
                EntityId = packageId,
                Action = "InventoryPackageBalanceCorrected",
                Details = JsonDocument.Parse(auditJson),
                CreatedAt = committedAt,
            },
        ]);

        var dbOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(new SuppressLockCommandInterceptor())
            .Options;
        var dbContext = OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(dbOptions)
        );
        return new InventoryBalanceRepository(uow, dbContext, TimeProvider.System);
    }

    private sealed class FixedActor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain => true;
    }

    private sealed class CapturePreparedRepository : IInventoryBalanceRepository
    {
        public PreparedInventoryBalanceCorrection? Captured { get; private set; }

        public Task<CommandResult<CorrectInventoryPackageBalanceResult>> CorrectPackageBalanceAsync(
            Guid ownerId,
            PreparedInventoryBalanceCorrection correction,
            CancellationToken cancellationToken = default
        )
        {
            this.Captured = correction;
            return Task.FromResult(
                CommandResult<CorrectInventoryPackageBalanceResult>.Failure(
                    new CommandError(CommandFailureKind.NotFound, "PackageId")
                )
            );
        }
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
