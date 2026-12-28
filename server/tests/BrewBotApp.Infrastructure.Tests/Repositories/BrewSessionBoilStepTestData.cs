using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

internal static class BrewSessionBoilStepTestData
{
    public static readonly Guid OwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    public static readonly Guid OtherOwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    public static readonly Guid SessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    public static readonly Guid OtherSessionId = Guid.Parse("88888888-8888-8888-8888-888888888802");
    public static readonly Guid PlanId = Guid.Parse("77777777-7777-7777-7777-777777777701");
    public static readonly Guid OtherPlanId = Guid.Parse("77777777-7777-7777-7777-777777777702");
    public static readonly Guid PlanRevisionId = Guid.Parse("66666666-6666-6666-6666-666666666601");
    public static readonly Guid OtherPlanRevisionId = Guid.Parse(
        "66666666-6666-6666-6666-666666666602"
    );
    public static readonly Guid CalcId = Guid.Parse("55555555-5555-5555-5555-555555555501");
    public static readonly Guid StepAId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    public static readonly Guid StepBId = Guid.Parse("10000000-0000-0000-0000-000000000002");
    public static readonly Guid StepOtherId = Guid.Parse("10000000-0000-0000-0000-000000000003");
    public static readonly DateTimeOffset BaseNow = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    public static PreparedChangeBrewSessionBoilStep PrepareChange(
        string key,
        Guid brewSessionId,
        long expectedSessionVersion,
        string action,
        Guid stepId,
        long expectedStepVersion,
        string? confirmedPreviewHash = null
    )
    {
        var cmd = new ChangeBrewSessionBoilStepCommand(
            key,
            brewSessionId,
            expectedSessionVersion,
            action,
            stepId,
            expectedStepVersion,
            confirmedPreviewHash
        );
        return new PreparedChangeBrewSessionBoilStep(
            cmd,
            BrewSessionBoilStepHash.ComputeChangeBoilStepHash(cmd)
        );
    }

    public static BrewSessionRow CreateSession(
        Guid? id = null,
        Guid? userId = null,
        Guid? brewPlanId = null,
        Guid? planRevisionId = null,
        string status = "Fermenting",
        long concurrencyVersion = 4L,
        Guid? boilStepId = null,
        Guid? currentCalculationId = null,
        DateTimeOffset? archivedAt = null,
        DateTimeOffset? updatedAt = null
    ) =>
        new()
        {
            Id = id ?? SessionId,
            UserId = userId ?? OwnerId,
            BrewPlanId = brewPlanId ?? PlanId,
            PlanRevisionId = planRevisionId ?? PlanRevisionId,
            Name = "Boil Test Session",
            Status = status,
            StartedAt = BaseNow.AddHours(-3),
            CompletedAt = string.Equals(status, "Completed", StringComparison.Ordinal)
                ? BaseNow.AddHours(-1)
                : null,
            CancelledAt = string.Equals(status, "Cancelled", StringComparison.Ordinal)
                ? BaseNow.AddHours(-1)
                : null,
            CurrentCalculationId = currentCalculationId,
            BoilStepId = boilStepId,
            CreatedAt = BaseNow.AddHours(-3),
            UpdatedAt = updatedAt ?? BaseNow.AddHours(-1),
            ConcurrencyVersion = concurrencyVersion,
            ArchivedAt = archivedAt,
        };

    public static BrewSessionStepRow CreateStep(
        Guid id,
        Guid? userId = null,
        Guid? sessionId = null,
        Guid? brewPlanId = null,
        Guid? planRevisionId = null,
        string kind = "Timed",
        string nameSnapshot = "Boil",
        string status = "Completed",
        long concurrencyVersion = 2L,
        DateTimeOffset? actualStartAt = null,
        DateTimeOffset? actualEndAt = null,
        int position = 1,
        string? notes = null
    ) =>
        new()
        {
            Id = id,
            UserId = userId ?? OwnerId,
            BrewSessionId = sessionId ?? SessionId,
            BrewPlanId = brewPlanId ?? PlanId,
            PlanRevisionId = planRevisionId ?? PlanRevisionId,
            Kind = kind,
            NameSnapshot = nameSnapshot,
            Position = position,
            Status = status,
            ActualStartAt = actualStartAt,
            ActualEndAt = actualEndAt,
            Notes = notes,
            CreatedAt = BaseNow.AddHours(-3),
            UpdatedAt = BaseNow.AddHours(-1),
            ConcurrencyVersion = concurrencyVersion,
        };

    public static ConversationMessageRow CreateUserMessage(
        Guid id,
        Guid? userId = null,
        Guid? brewSessionId = null,
        string role = "User",
        string kind = "Text"
    ) =>
        new()
        {
            Id = id,
            UserId = userId ?? OwnerId,
            ConversationId = Guid.NewGuid(),
            Role = role,
            Kind = kind,
            Text = "Confirmed boil step change",
            BrewSessionId = brewSessionId,
            CreatedAt = BaseNow,
        };

    public static BrewSessionBoilStepConfirmation CreateConfirmation(
        Guid userId,
        string key,
        Guid sessionId,
        Guid stepId,
        string previewHash,
        DateTimeOffset issuedAtUtc,
        DateTimeOffset expiresAtUtc,
        DateTimeOffset confirmedAtUtc,
        Guid? sourceMessageId = null,
        byte[]? callbackDigest = null,
        string operationKind = "BrewSessionBoilStepChange"
    ) =>
        new(
            userId,
            operationKind,
            key,
            sessionId,
            stepId,
            previewHash,
            issuedAtUtc,
            expiresAtUtc,
            confirmedAtUtc,
            sourceMessageId,
            callbackDigest
        );

    public static BrewBotDbContext CreateDummyDbContext(
        DateTimeOffset utcNow,
        List<long>? capturedLocks = null
    )
    {
        var conn = new SuppressDbConnection();
        var builder = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(conn)
            .AddInterceptors(new LockCaptureInterceptor(capturedLocks));

        return OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(builder.Options, new FixedTimeProvider(utcNow))
        );
    }

    public static BrewSessionBoilStepWriteRepository CreateRepository(
        BrewSessionBoilStepTestSession session,
        TimeProvider? clock = null,
        IBrewSessionBoilStepConfirmationContext? confirmation = null,
        BrewBotDbContext? dbOverride = null,
        List<long>? capturedLocks = null
    )
    {
        if (dbOverride is not null && capturedLocks is not null)
        {
            throw new ArgumentException(
                "Pass either dbOverride or capturedLocks, not both.",
                nameof(capturedLocks)
            );
        }

        var tp = clock ?? new FixedTimeProvider(BaseNow);
        var uow = new EfUnitOfWork(session, tp);
        var db = dbOverride ?? CreateDummyDbContext(BaseNow, capturedLocks);
        return new BrewSessionBoilStepWriteRepository(
            uow,
            db,
            confirmation ?? new UnavailableBrewSessionBoilStepConfirmationContext(),
            CreateRealAutoRecalculator(uow, db),
            tp
        );
    }

    public static IBrewActualResultAutoRecalculator CreateRealAutoRecalculator(
        IUnitOfWork uow,
        BrewBotDbContext db
    ) =>
        new BrewActualResultAutoRecalculator(
            uow,
            db,
            new BrewActualResultWriter(
                uow,
                new BrewActualResultCalculator(
                    new BrewMeasurementCorrectionService(
                        new MeasurementCorrectionCalculator(),
                        new UnitConversionCalculator()
                    ),
                    new MeasurementCorrectionCalculator(),
                    new BrewRecipeAndBatchCalculator()
                )
            )
        );

    internal sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    internal sealed class AdjustableTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;

        public override DateTimeOffset GetUtcNow() => this.UtcNow;
    }

    internal sealed class TestBoilStepConfirmationContext : IBrewSessionBoilStepConfirmationContext
    {
        public BrewSessionBoilStepConfirmation? Current { get; set; }
    }

    private sealed class LockCaptureInterceptor(List<long>? capturedLocks) : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (
                capturedLocks is not null
                && command.CommandText.Contains("pg_advisory_xact_lock", StringComparison.Ordinal)
                && command.Parameters.Count > 0
                && command.Parameters[0].Value is long lockKey
            )
            {
                capturedLocks.Add(lockKey);
            }

            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));
        }
    }

    private sealed class SuppressDbConnection : DbConnection
    {
        [AllowNull]
        public override string ConnectionString { get; set; } = string.Empty;
        public override string Database => "dummy";
        public override string DataSource => "dummy";
        public override string ServerVersion => "18.6";
        public override System.Data.ConnectionState State => System.Data.ConnectionState.Open;

        public override void ChangeDatabase(string databaseName) { }

        public override void Close() { }

        public override void Open() { }

        protected override DbTransaction BeginDbTransaction(
            System.Data.IsolationLevel isolationLevel
        ) => throw new NotSupportedException();

        protected override DbCommand CreateDbCommand() => new SuppressDbCommand(this);
    }

    private sealed class SuppressDbCommand(DbConnection connection) : DbCommand
    {
        private readonly SuppressParameterCollection parameters = new();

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
}
