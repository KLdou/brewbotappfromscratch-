using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class InventoryWasteReplayTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid packageId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid otherPackageId = Guid.Parse(
        "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbc"
    );
    private static readonly Guid planA = Guid.Parse("cccccccc-0000-0000-0000-000000000001");
    private static readonly Guid planB = Guid.Parse("cccccccc-0000-0000-0000-000000000002");
    private static readonly string validRequestHash = new('a', 64);

    [Fact]
    public async Task Valid_replay_succeeds_independently_of_later_package_archive_or_stock_changes()
    {
        var committedAt = new DateTimeOffset(2026, 12, 2, 16, 0, 0, TimeSpan.Zero);
        var auditJson = $$"""
            {
              "schemaVersion": 1,
              "previousAmount": 100,
              "remainingAmount": 50,
              "shortfalls": [
                { "scope": "Package", "missingAmount": 10, "brewPlanIds": ["{{planA}}"] },
                { "scope": "CanonicalPool", "missingAmount": 25, "brewPlanIds": ["{{planB}}"] }
              ]
            }
            """;

        var repository = CreateRepository(
            requestedAmount: 50m,
            unit: "g",
            expectedConcurrencyVersion: 1L,
            persistedDelta: -50m,
            persistedUnit: "g",
            committedAt: committedAt,
            auditJson: auditJson,
            liveCurrentAmount: 999m,
            liveConcurrencyVersion: 9L,
            liveArchivedAt: committedAt.AddHours(1),
            out var waste
        );

        var result = await repository.RecordWasteAsync(ownerId, waste);

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var value = result.Value!;
        Assert.Equal(RecordInventoryWasteStatus.Committed, value.Status);
        Assert.True(value.WasReplayed);
        Assert.Equal(100m, value.PreviousAmount);
        Assert.Equal(50m, value.RequestedAmount);
        Assert.Equal(50m, value.RemainingAmount);
        Assert.Equal(-50m, value.DeltaAmount);
        Assert.Equal("g", value.Unit);
        Assert.Equal(2L, value.PackageConcurrencyVersion);
        Assert.Equal(committedAt, value.CommittedAt);
        Assert.Null(value.MissingPhysicalAmount);
        Assert.Equal(2, value.Shortfalls.Count);
        Assert.Equal(InventoryBalanceShortfallScope.Package, value.Shortfalls[0].Scope);
        Assert.Equal(10m, value.Shortfalls[0].MissingAmount);
        Assert.Equal([planA], value.Shortfalls[0].BrewPlanIds);
        Assert.Equal(InventoryBalanceShortfallScope.CanonicalPool, value.Shortfalls[1].Scope);
        Assert.Equal(25m, value.Shortfalls[1].MissingAmount);
        Assert.Equal([planB], value.Shortfalls[1].BrewPlanIds);
    }

    [Fact]
    public async Task Replays_a_shortfall_above_the_limit_of_one_reservation()
    {
        var committedAt = new DateTimeOffset(2026, 12, 2, 16, 0, 0, TimeSpan.Zero);
        var auditJson = $$"""
            {
              "schemaVersion": 1,
              "previousAmount": 100,
              "remainingAmount": 0,
              "shortfalls": [
                { "scope": "CanonicalPool", "missingAmount": 1200000000000, "brewPlanIds": ["{{planA}}", "{{planB}}"] }
              ]
            }
            """;
        var repository = CreateRepository(
            requestedAmount: 100m,
            unit: "g",
            expectedConcurrencyVersion: 1L,
            persistedDelta: -100m,
            persistedUnit: "g",
            committedAt: committedAt,
            auditJson: auditJson,
            liveCurrentAmount: 0m,
            liveConcurrencyVersion: 2L,
            liveArchivedAt: null,
            out var waste
        );

        var result = await repository.RecordWasteAsync(ownerId, waste);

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
            requestedAmount: 3m,
            unit: "each",
            expectedConcurrencyVersion: 3L,
            persistedDelta: -3m,
            persistedUnit: "each",
            committedAt: committedAt,
            auditJson: """{"schemaVersion":1,"previousAmount":5,"remainingAmount":2,"shortfalls":[]}""",
            liveCurrentAmount: 2m,
            liveConcurrencyVersion: 4L,
            liveArchivedAt: null,
            out var waste
        );

        var result = await repository.RecordWasteAsync(ownerId, waste);

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.Equal(RecordInventoryWasteStatus.Committed, result.Value!.Status);
        Assert.True(result.Value.WasReplayed);
        Assert.Equal(5m, result.Value.PreviousAmount);
        Assert.Equal(3m, result.Value.RequestedAmount);
        Assert.Equal(2m, result.Value.RemainingAmount);
        Assert.Equal(-3m, result.Value.DeltaAmount);
        Assert.Equal(4L, result.Value.PackageConcurrencyVersion);
        Assert.Empty(result.Value.Shortfalls);
    }

    [Theory]
    [InlineData("different-kind")]
    [InlineData("non-committed-status")]
    [InlineData("different-request-hash")]
    public async Task Operation_kind_status_or_hash_mismatch_returns_conflict_on_idempotency_key(
        string scenario
    )
    {
        var committedAt = new DateTimeOffset(2026, 12, 2, 16, 0, 0, TimeSpan.Zero);
        (string kind, string status, DateTimeOffset? opCommittedAt, string storedHash) =
            scenario switch
            {
                "different-kind" => (
                    "CorrectInventoryPackageBalance",
                    "Committed",
                    committedAt,
                    validRequestHash
                ),
                "non-committed-status" => (
                    "RecordInventoryWaste",
                    "Prepared",
                    (DateTimeOffset?)null,
                    validRequestHash
                ),
                "different-request-hash" => (
                    "RecordInventoryWaste",
                    "Committed",
                    committedAt,
                    new string('b', 64)
                ),
                _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
            };

        var repository = CreateRepository(
            requestedAmount: 30m,
            unit: "g",
            expectedConcurrencyVersion: 1L,
            persistedDelta: -30m,
            persistedUnit: "g",
            committedAt: opCommittedAt,
            auditJson: """{"schemaVersion":1,"previousAmount":100,"remainingAmount":70,"shortfalls":[]}""",
            liveCurrentAmount: 70m,
            liveConcurrencyVersion: 2L,
            liveArchivedAt: null,
            out var waste,
            operationKind: kind,
            operationStatus: status,
            storedRequestHash: storedHash
        );

        var result = await repository.RecordWasteAsync(ownerId, waste);

        Assert.Equal(new CommandError(CommandFailureKind.Conflict, "IdempotencyKey"), result.Error);
    }

    [Theory]
    [InlineData("missing-committed-at")]
    [InlineData("max-expected-version")]
    [InlineData("missing-ledger")]
    [InlineData("extra-ledger-line")]
    [InlineData("wrong-ledger-kind")]
    [InlineData("wrong-ledger-package")]
    [InlineData("delta-mismatch")]
    [InlineData("unit-mismatch")]
    [InlineData("missing-audit")]
    [InlineData("wrong-audit-action")]
    [InlineData("previous-exceeds-numeric-18-6")]
    [InlineData("previous-exceeds-scale-6")]
    [InlineData("remaining-negative")]
    [InlineData("remaining-exceeds-scale-6")]
    [InlineData("each-fractional-previous")]
    [InlineData("each-fractional-remaining")]
    [InlineData("arithmetic-mismatch")]
    [InlineData("audit-missing-previous-amount")]
    [InlineData("audit-missing-remaining-amount")]
    [InlineData("audit-duplicate-package-scope")]
    [InlineData("audit-duplicate-pool-scope")]
    [InlineData("audit-reversed-scope-order")]
    [InlineData("audit-numeric-enum-string")]
    [InlineData("audit-lowercase-scope-string")]
    public async Task Corrupted_historical_record_returns_invalid_data_on_idempotency_key(
        string scenario
    )
    {
        var committedAt = new DateTimeOffset(2026, 12, 2, 16, 0, 0, TimeSpan.Zero);
        var validAuditJson = $$"""
            {
              "schemaVersion": 1,
              "previousAmount": 100,
              "remainingAmount": 50,
              "shortfalls": [
                { "scope": "Package", "missingAmount": 10, "brewPlanIds": ["{{planA}}"] }
              ]
            }
            """;

        var requestedAmount = 50m;
        var unit = "g";
        var expectedVersion = 1L;
        var delta = -50m;
        var persistedUnit = "g";
        DateTimeOffset? opCommittedAt = committedAt;
        var txKind = "Waste";
        var txPackageId = packageId;
        var includeTx = true;
        var includeExtraTx = false;
        var auditAction = "InventoryWasteRecorded";
        var includeAudit = true;
        var auditJson = validAuditJson;

        switch (scenario)
        {
            case "missing-committed-at":
                opCommittedAt = null;
                break;
            case "max-expected-version":
                expectedVersion = long.MaxValue;
                break;
            case "missing-ledger":
                includeTx = false;
                break;
            case "extra-ledger-line":
                includeExtraTx = true;
                break;
            case "wrong-ledger-kind":
                txKind = "ManualAdjustment";
                break;
            case "wrong-ledger-package":
                txPackageId = otherPackageId;
                break;
            case "delta-mismatch":
                delta = -40m;
                break;
            case "unit-mismatch":
                persistedUnit = "ml";
                break;
            case "missing-audit":
                includeAudit = false;
                break;
            case "wrong-audit-action":
                auditAction = "InventoryPackageBalanceCorrected";
                break;
            case "previous-exceeds-numeric-18-6":
                auditJson =
                    """{"schemaVersion":1,"previousAmount":1000000000000,"remainingAmount":999999999950,"shortfalls":[]}""";
                break;
            case "previous-exceeds-scale-6":
                requestedAmount = 50m;
                auditJson =
                    """{"schemaVersion":1,"previousAmount":100.0000001,"remainingAmount":50.0000001,"shortfalls":[]}""";
                break;
            case "remaining-negative":
                requestedAmount = 100m;
                delta = -100m;
                auditJson =
                    """{"schemaVersion":1,"previousAmount":90,"remainingAmount":-10,"shortfalls":[]}""";
                break;
            case "remaining-exceeds-scale-6":
                requestedAmount = 0.000001m;
                delta = -0.000001m;
                auditJson =
                    """{"schemaVersion":1,"previousAmount":1.0000015,"remainingAmount":1.0000005,"shortfalls":[]}""";
                break;
            case "each-fractional-previous":
                requestedAmount = 1m;
                unit = "each";
                persistedUnit = "each";
                delta = -1m;
                auditJson =
                    """{"schemaVersion":1,"previousAmount":2.5,"remainingAmount":1.5,"shortfalls":[]}""";
                break;
            case "each-fractional-remaining":
                requestedAmount = 2m;
                unit = "each";
                persistedUnit = "each";
                delta = -2m;
                auditJson =
                    """{"schemaVersion":1,"previousAmount":4,"remainingAmount":2.5,"shortfalls":[]}""";
                break;
            case "arithmetic-mismatch":
                auditJson =
                    """{"schemaVersion":1,"previousAmount":100,"remainingAmount":60,"shortfalls":[]}""";
                break;
            case "audit-missing-previous-amount":
                auditJson = """{"schemaVersion":1,"remainingAmount":50,"shortfalls":[]}""";
                break;
            case "audit-missing-remaining-amount":
                auditJson = """{"schemaVersion":1,"previousAmount":100,"shortfalls":[]}""";
                break;
            case "audit-duplicate-package-scope":
                auditJson = $$"""
                    {
                      "schemaVersion": 1,
                      "previousAmount": 100,
                      "remainingAmount": 50,
                      "shortfalls": [
                        { "scope": "Package", "missingAmount": 10, "brewPlanIds": ["{{planA}}"] },
                        { "scope": "Package", "missingAmount": 20, "brewPlanIds": ["{{planB}}"] }
                      ]
                    }
                    """;
                break;
            case "audit-duplicate-pool-scope":
                auditJson = $$"""
                    {
                      "schemaVersion": 1,
                      "previousAmount": 100,
                      "remainingAmount": 50,
                      "shortfalls": [
                        { "scope": "CanonicalPool", "missingAmount": 10, "brewPlanIds": ["{{planA}}"] },
                        { "scope": "CanonicalPool", "missingAmount": 20, "brewPlanIds": ["{{planB}}"] }
                      ]
                    }
                    """;
                break;
            case "audit-reversed-scope-order":
                auditJson = $$"""
                    {
                      "schemaVersion": 1,
                      "previousAmount": 100,
                      "remainingAmount": 50,
                      "shortfalls": [
                        { "scope": "CanonicalPool", "missingAmount": 40, "brewPlanIds": ["{{planB}}"] },
                        { "scope": "Package", "missingAmount": 27, "brewPlanIds": ["{{planA}}"] }
                      ]
                    }
                    """;
                break;
            case "audit-numeric-enum-string":
                auditJson = $$"""
                    {
                      "schemaVersion": 1,
                      "previousAmount": 100,
                      "remainingAmount": 50,
                      "shortfalls": [
                        { "scope": "0", "missingAmount": 27, "brewPlanIds": ["{{planA}}"] }
                      ]
                    }
                    """;
                break;
            case "audit-lowercase-scope-string":
                auditJson = $$"""
                    {
                      "schemaVersion": 1,
                      "previousAmount": 100,
                      "remainingAmount": 50,
                      "shortfalls": [
                        { "scope": "package", "missingAmount": 27, "brewPlanIds": ["{{planA}}"] }
                      ]
                    }
                    """;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(scenario));
        }

        var repository = CreateRepository(
            requestedAmount: requestedAmount,
            unit: unit,
            expectedConcurrencyVersion: expectedVersion,
            persistedDelta: delta,
            persistedUnit: persistedUnit,
            committedAt: opCommittedAt,
            auditJson: auditJson,
            liveCurrentAmount: 50m,
            liveConcurrencyVersion: 2L,
            liveArchivedAt: null,
            out var waste,
            transactionKind: txKind,
            transactionPackageId: txPackageId,
            includeTransaction: includeTx,
            includeExtraTransactionLine: includeExtraTx,
            auditAction: auditAction,
            includeAudit: includeAudit
        );

        var result = await repository.RecordWasteAsync(ownerId, waste);

        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"),
            result.Error
        );
    }

    private static InventoryWasteRepository CreateRepository(
        decimal requestedAmount,
        string unit,
        long expectedConcurrencyVersion,
        decimal persistedDelta,
        string persistedUnit,
        DateTimeOffset? committedAt,
        string auditJson,
        decimal liveCurrentAmount,
        long liveConcurrencyVersion,
        DateTimeOffset? liveArchivedAt,
        out PreparedInventoryWaste waste,
        string operationKind = "RecordInventoryWaste",
        string operationStatus = "Committed",
        string? storedRequestHash = null,
        string transactionKind = "Waste",
        Guid? transactionPackageId = null,
        bool includeTransaction = true,
        bool includeExtraTransactionLine = false,
        string auditAction = "InventoryWasteRecorded",
        bool includeAudit = true
    )
    {
        var operationId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var key = $"replay-waste-{Guid.NewGuid():N}";
        const string reason = "Spoiled hop pellets";

        waste = new PreparedInventoryWaste(
            key,
            validRequestHash,
            packageId,
            requestedAmount,
            unit,
            expectedConcurrencyVersion,
            InventoryWasteIntent.AlreadyDiscarded,
            reason,
            null
        );

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new DomainOperationRow
            {
                Id = operationId,
                UserId = ownerId,
                Kind = operationKind,
                IdempotencyKey = key,
                RequestHash = storedRequestHash ?? validRequestHash,
                Status = operationStatus,
                CommittedAt = committedAt,
                CreatedAt = committedAt ?? new DateTimeOffset(2026, 12, 2, 16, 0, 0, TimeSpan.Zero),
                UpdatedAt = committedAt ?? new DateTimeOffset(2026, 12, 2, 16, 0, 0, TimeSpan.Zero),
                ConcurrencyVersion = 1L,
            },
        ]);
        uow.RegisterTable([
            new InventoryItemRow
            {
                Id = packageId,
                UserId = ownerId,
                OriginalName = "Cascade Hops",
                InitialAmount = 100m,
                InitialUnit = persistedUnit,
                CurrentAmount = liveCurrentAmount,
                PackageState = "Open",
                ArchivedAt = liveArchivedAt,
                CreatedAt = new DateTimeOffset(2026, 12, 2, 15, 0, 0, TimeSpan.Zero),
                UpdatedAt = new DateTimeOffset(2026, 12, 2, 15, 0, 0, TimeSpan.Zero),
                ConcurrencyVersion = liveConcurrencyVersion,
            },
            new InventoryItemRow
            {
                Id = otherPackageId,
                UserId = ownerId,
                OriginalName = "Other Hops",
                InitialAmount = 100m,
                InitialUnit = persistedUnit,
                CurrentAmount = liveCurrentAmount,
                PackageState = "Open",
                ArchivedAt = liveArchivedAt,
                CreatedAt = new DateTimeOffset(2026, 12, 2, 15, 0, 0, TimeSpan.Zero),
                UpdatedAt = new DateTimeOffset(2026, 12, 2, 15, 0, 0, TimeSpan.Zero),
                ConcurrencyVersion = liveConcurrencyVersion,
            },
        ]);

        List<InventoryTransactionRow> txs = [];
        if (includeTransaction)
        {
            txs.Add(
                new InventoryTransactionRow
                {
                    Id = transactionId,
                    UserId = ownerId,
                    InventoryItemId = transactionPackageId ?? packageId,
                    OperationId = operationId,
                    LineNumber = 0,
                    Kind = transactionKind,
                    AmountDelta = persistedDelta,
                    Reason = reason,
                    CreatedAt =
                        committedAt ?? new DateTimeOffset(2026, 12, 2, 16, 0, 0, TimeSpan.Zero),
                }
            );
        }

        if (includeExtraTransactionLine)
        {
            txs.Add(
                new InventoryTransactionRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    InventoryItemId = packageId,
                    OperationId = operationId,
                    LineNumber = 1,
                    Kind = transactionKind,
                    AmountDelta = -1m,
                    Reason = reason,
                    CreatedAt =
                        committedAt ?? new DateTimeOffset(2026, 12, 2, 16, 0, 0, TimeSpan.Zero),
                }
            );
        }

        uow.RegisterTable(txs);

        List<DomainAuditRow> audits = [];
        if (includeAudit)
        {
            audits.Add(
                new DomainAuditRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    OperationId = operationId,
                    EntityKind = "InventoryItem",
                    EntityId = packageId,
                    Action = auditAction,
                    Details = JsonDocument.Parse(auditJson),
                    CreatedAt =
                        committedAt ?? new DateTimeOffset(2026, 12, 2, 16, 0, 0, TimeSpan.Zero),
                }
            );
        }

        uow.RegisterTable(audits);

        var dbOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(new SuppressLockCommandInterceptor())
            .Options;
        var dbContext = OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(dbOptions)
        );
        return new InventoryWasteRepository(uow, dbContext, TimeProvider.System);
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
