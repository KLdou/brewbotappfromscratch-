using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Application.Account.Models.Commands;
using BrewBotApp.Application.BrewPlans.Models.Commands;
using BrewBotApp.Application.Equipment.Models.Commands;
using BrewBotApp.Application.Equipment.Models.Results;
using BrewBotApp.Application.Inventory.Balances;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Application.Recipes.Models.Commands;
using BrewBotApp.Application.WaterChemistry.Models.Commands;
using BrewBotApp.BrewingCalculations.Volumes;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class ReplayUnitOfWorkNonPoisoningTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly string validHash = new('a', 64);
    private static readonly DateTimeOffset fixedNow = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Account_profile_replay_does_not_poison_scoped_ef_unit_of_work()
    {
        var session = new InMemorySession();
        var opId = Guid.NewGuid();
        session.RegisterTable([
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = "UpdateAccountProfile",
                IdempotencyKey = "k-prof",
                RequestHash = validHash,
                Status = "Committed",
                CommittedAt = fixedNow,
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 1L,
            },
        ]);
        using var auditDoc = AccountProfileAuditSnapshot.CreateAuditDetails(
            ownerId,
            "Replayed",
            2L,
            fixedNow
        );
        session.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = opId,
                EntityKind = "AppUser",
                EntityId = ownerId,
                Action = "AccountProfileUpdated",
                Details = auditDoc,
                CreatedAt = fixedNow,
            },
        ]);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        await using var db = CreateDummyDbContext();
        var repo = new AccountWriteRepository(uow, db, new FixedTimeProvider(fixedNow));

        var res = await repo.UpdateProfileAsync(
            ownerId,
            new PreparedAccountProfileUpdate(
                "k-prof",
                validHash,
                1L,
                AccountFieldPatch<string>.Set("Replayed")
            )
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.True(res.Value!.WasReplayed);
        Assert.Equal(1, session.CommitCount);
        Assert.Equal(0, session.RollbackCount);

        // Subsequent operation on the same scoped IUnitOfWork must succeed without poisoning.
        await uow.SaveChangesAsync();
        Assert.Equal(2, session.FlushCount);
    }

    [Fact]
    public async Task Equipment_create_replay_does_not_poison_scoped_ef_unit_of_work()
    {
        var session = new InMemorySession();
        var opId = Guid.NewGuid();
        var equipmentId = Guid.NewGuid();
        session.RegisterTable([
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = "CreateEquipment",
                IdempotencyKey = "k-eq",
                RequestHash = validHash,
                Status = "Committed",
                CommittedAt = fixedNow,
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 1L,
            },
        ]);
        using var auditDoc = EquipmentAuditSnapshots.CreateEquipmentDetailsAudit(
            new EquipmentDetails(
                new EquipmentSummary(
                    equipmentId,
                    "Kettle",
                    "Kettle",
                    "Unknown",
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    fixedNow,
                    fixedNow,
                    null
                ),
                null,
                null,
                1L,
                [],
                null
            )
        );
        session.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = opId,
                EntityKind = "Equipment",
                Action = "EquipmentCreated",
                Details = auditDoc,
                CreatedAt = fixedNow,
            },
        ]);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        await using var db = CreateDummyDbContext();
        var repo = new EquipmentWriteRepository(uow, db, new FixedTimeProvider(fixedNow));

        var res = await repo.CreateEquipmentAsync(
            ownerId,
            new PreparedCreateEquipment(
                "k-eq",
                validHash,
                "Kettle",
                "Kettle",
                "Unknown",
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                []
            )
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.True(res.Value!.WasReplayed);
        Assert.Equal(1, session.CommitCount);
        Assert.Equal(0, session.RollbackCount);
        await uow.SaveChangesAsync();
    }

    [Theory]
    [InlineData(RecordInventoryWasteStatus.InsufficientPhysicalStock)]
    [InlineData(RecordInventoryWasteStatus.ConfirmationRequired)]
    public async Task Inventory_waste_non_mutating_success_exits_do_not_poison_scoped_ef_unit_of_work(
        RecordInventoryWasteStatus expectedStatus
    )
    {
        var session = new InMemorySession();
        var packageId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        var planId = Guid.NewGuid();

        session.RegisterTable([
            new InventoryItemRow
            {
                Id = packageId,
                UserId = ownerId,
                CanonicalIngredientId = canonicalId,
                OriginalName = "Cascade",
                InitialAmount = 100m,
                CurrentAmount = 50m,
                InitialUnit = "g",
                PackageState = "Open",
                CreatedAt = fixedNow.AddDays(-1),
                UpdatedAt = fixedNow.AddDays(-1),
                ConcurrencyVersion = 1L,
            },
        ]);

        if (expectedStatus == RecordInventoryWasteStatus.ConfirmationRequired)
        {
            session.RegisterTable([
                new InventoryReservationRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewPlanId = planId,
                    InventoryItemId = packageId,
                    CanonicalIngredientId = canonicalId,
                    ReservedAmount = 40m,
                    RequiredUnit = "g",
                    Status = "Active",
                    CreatedAt = fixedNow.AddHours(-1),
                    UpdatedAt = fixedNow.AddHours(-1),
                    ConcurrencyVersion = 1L,
                },
            ]);
            session.RegisterTable([
                new BrewPlanRow
                {
                    Id = planId,
                    UserId = ownerId,
                    Name = "Test Plan",
                    Status = "Planned",
                    SourceRecipeVersionId = Guid.NewGuid(),
                    CurrentRevisionId = Guid.NewGuid(),
                    CreatedAt = fixedNow.AddHours(-1),
                    UpdatedAt = fixedNow.AddHours(-1),
                    ConcurrencyVersion = 1L,
                },
            ]);
        }

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        await using var db = CreateDummyDbContext();
        var repo = new InventoryWasteRepository(uow, db, new FixedTimeProvider(fixedNow));

        var amount =
            expectedStatus == RecordInventoryWasteStatus.InsufficientPhysicalStock ? 80m : 20m;
        var res = await repo.RecordWasteAsync(
            ownerId,
            new PreparedInventoryWaste(
                "k-waste",
                validHash,
                packageId,
                amount,
                "g",
                1L,
                InventoryWasteIntent.Requested,
                "Spoiled",
                OccurredAt: null
            )
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.Equal(expectedStatus, res.Value!.Status);
        Assert.Equal(1, session.CommitCount);
        Assert.Equal(0, session.RollbackCount);
        await uow.SaveChangesAsync();
    }

    [Fact]
    public async Task Inventory_waste_replay_does_not_poison_scoped_ef_unit_of_work()
    {
        var session = new InMemorySession();
        var opId = Guid.NewGuid();
        var packageId = Guid.NewGuid();
        session.RegisterTable([
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = "RecordInventoryWaste",
                IdempotencyKey = "k-waste-replay",
                RequestHash = validHash,
                Status = "Committed",
                CommittedAt = fixedNow,
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 1L,
            },
        ]);
        session.RegisterTable([
            new InventoryItemRow
            {
                Id = packageId,
                UserId = ownerId,
                OriginalName = "Cascade",
                InitialAmount = 50m,
                CurrentAmount = 40m,
                InitialUnit = "g",
                PackageState = "Open",
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 2L,
            },
        ]);
        session.RegisterTable([
            new InventoryTransactionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                InventoryItemId = packageId,
                OperationId = opId,
                LineNumber = 0,
                Kind = "Waste",
                AmountDelta = -10m,
                Reason = "Spoiled",
                CreatedAt = fixedNow,
            },
        ]);
        using var auditDoc = JsonDocument.Parse(
            """{"schemaVersion":1,"previousAmount":50,"remainingAmount":40,"shortfalls":[]}"""
        );
        session.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = opId,
                EntityKind = "InventoryItem",
                EntityId = packageId,
                Action = "InventoryWasteRecorded",
                Details = auditDoc,
                CreatedAt = fixedNow,
            },
        ]);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        await using var db = CreateDummyDbContext();
        var repo = new InventoryWasteRepository(uow, db, new FixedTimeProvider(fixedNow));

        var res = await repo.RecordWasteAsync(
            ownerId,
            new PreparedInventoryWaste(
                "k-waste-replay",
                validHash,
                packageId,
                10m,
                "g",
                1L,
                InventoryWasteIntent.Requested,
                "Spoiled",
                OccurredAt: null
            )
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.True(res.Value!.WasReplayed);
        Assert.Equal(1, session.CommitCount);
        Assert.Equal(0, session.RollbackCount);
        await uow.SaveChangesAsync();
    }

    [Fact]
    public async Task Recipe_and_water_profile_replays_do_not_poison_scoped_ef_unit_of_work()
    {
        var session = new InMemorySession();
        var opId = Guid.NewGuid();
        var profileId = Guid.NewGuid();
        session.RegisterTable([
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = "ArchiveWaterProfile",
                IdempotencyKey = "k-wp",
                RequestHash = validHash,
                Status = "Committed",
                CommittedAt = fixedNow,
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 1L,
            },
        ]);
        using var auditDoc = WaterProfileAuditSnapshots.CreateArchiveAudit(
            profileId,
            "Tap",
            fixedNow,
            2L,
            null
        );
        session.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = opId,
                EntityKind = "WaterProfile",
                EntityId = profileId,
                Action = "WaterProfileArchived",
                Details = auditDoc,
                CreatedAt = fixedNow,
            },
        ]);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        await using var db = CreateDummyDbContext();
        var repo = new WaterProfileWriteRepository(uow, db, new FixedTimeProvider(fixedNow));

        var res = await repo.ArchiveProfileAsync(
            ownerId,
            new PreparedArchiveWaterProfile("k-wp", validHash, profileId, 1L, null)
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.True(res.Value!.WasReplayed);
        Assert.Equal(1, session.CommitCount);
        Assert.Equal(0, session.RollbackCount);
        await uow.SaveChangesAsync();
    }

    private static BrewBotDbContext CreateDummyDbContext()
    {
        var dbOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(new SuppressLockCommandInterceptor())
            .Options;
        return new BrewBotDbContext(dbOptions, new FixedTimeProvider(fixedNow));
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class InMemorySession : IUnitOfWorkSession
    {
        private readonly Dictionary<Type, object> tables = new();
        public bool HasQueryFault { get; set; }
        public int FlushCount { get; private set; }
        public int CommitCount { get; private set; }
        public int RollbackCount { get; private set; }

        public void RegisterTable<T>(IEnumerable<T> rows)
            where T : class => this.tables[typeof(T)] = rows.ToList();

        public IQueryable<T> GetTable<T>()
            where T : class =>
            this.tables.TryGetValue(typeof(T), out var rows) && rows is IEnumerable<T> typed
                ? typed.AsTestAsyncQueryable()
                : Enumerable.Empty<T>().AsTestAsyncQueryable();

        public void Add<T>(T entity)
            where T : class { }

        public void AddRange<T>(IReadOnlyCollection<T> entities)
            where T : class { }

        public void Remove<T>(T entity)
            where T : class { }

        public void RemoveRange<T>(IReadOnlyCollection<T> entities)
            where T : class { }

        public Task BeginAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task FlushAsync(CancellationToken cancellationToken)
        {
            this.FlushCount++;
            return Task.CompletedTask;
        }

        public Task CommitAsync(CancellationToken cancellationToken)
        {
            this.CommitCount++;
            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken cancellationToken)
        {
            this.RollbackCount++;
            return Task.CompletedTask;
        }

        public Task DisposeTransactionAsync(CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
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
