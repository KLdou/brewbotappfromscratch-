using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

internal static class BrewActualResultCommandTestData
{
    public static readonly Guid OwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    public static readonly Guid OtherOwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    public static readonly Guid SessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    public static readonly Guid OtherSessionId = Guid.Parse("88888888-8888-8888-8888-888888888802");
    public static readonly Guid PlanId = Guid.Parse("77777777-7777-7777-7777-777777777701");
    public static readonly Guid PlanRevisionId = Guid.Parse("66666666-6666-6666-6666-666666666601");
    public static readonly Guid RecipeVersionId = Guid.Parse(
        "55555555-5555-5555-5555-555555555501"
    );
    public static readonly Guid BoilStepId = Guid.Parse("44444444-4444-4444-4444-444444444401");
    public static readonly DateTimeOffset BoilStartUtc = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);
    public static readonly DateTimeOffset BoilEndUtc = new(2026, 12, 21, 11, 30, 0, TimeSpan.Zero);
    public static readonly DateTimeOffset BaseNow = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    public const long PlanConcurrencyVersion = 11L;
    public const int PlanRevisionNumber = 3;
    public const long BoilStepConcurrencyVersion = 5L;

    public static PreparedRecalculateBrewActualResult PrepareRecalculate(
        string key,
        Guid brewSessionId,
        long expectedSessionVersion
    )
    {
        var cmd = new RecalculateBrewActualResultCommand(
            key,
            brewSessionId,
            expectedSessionVersion
        );
        return new PreparedRecalculateBrewActualResult(
            cmd,
            BrewActualResultHash.ComputeRecalculateHash(cmd)
        );
    }

    public static BrewActualResultCalculator CreateRealCalculator()
    {
        var measCalc = new MeasurementCorrectionCalculator();
        var unitConv = new UnitConversionCalculator();
        var corrSvc = new BrewMeasurementCorrectionService(measCalc, unitConv);
        var recipeCalc = new BrewRecipeAndBatchCalculator();
        return new BrewActualResultCalculator(corrSvc, measCalc, recipeCalc);
    }

    public static BrewActualResultWriteRepository CreateRepo(
        BrewActualResultCommandTestSession session,
        TimeProvider? clock = null,
        List<long>? capturedLocks = null,
        IBrewActualResultWriter? writerOverride = null,
        BrewBotDbContext? dbOverride = null
    )
    {
        var tp = clock ?? new FixedTimeProvider(BaseNow);
        var uow = new EfUnitOfWork(session, tp);
        var db = dbOverride ?? CreateDummyDbContext(BaseNow, capturedLocks);
        var writer = writerOverride ?? new BrewActualResultWriter(uow, CreateRealCalculator());
        return new BrewActualResultWriteRepository(uow, db, writer, tp);
    }

    public static BrewPlanRow MakePlan(
        Guid? userId = null,
        Guid? planId = null,
        Guid? frozenRevisionId = null,
        long concurrencyVersion = PlanConcurrencyVersion
    ) =>
        new()
        {
            Id = planId ?? PlanId,
            UserId = userId ?? OwnerId,
            SourceRecipeVersionId = RecipeVersionId,
            SourceRecipeName = "Test IPA",
            Name = "Plan 1",
            Status = "Frozen",
            SchedulePrecision = "None",
            ConcurrencyVersion = concurrencyVersion,
            CurrentRevisionId = frozenRevisionId ?? PlanRevisionId,
            FrozenRevisionId = frozenRevisionId ?? PlanRevisionId,
            CreatedAt = BoilStartUtc.AddDays(-2),
            UpdatedAt = BoilStartUtc.AddDays(-1),
        };

    public static BrewPlanRevisionRow MakePlanRevision(
        Guid? userId = null,
        Guid? planId = null,
        Guid? revisionId = null,
        int revisionNumber = PlanRevisionNumber
    ) =>
        new()
        {
            Id = revisionId ?? PlanRevisionId,
            UserId = userId ?? OwnerId,
            BrewPlanId = planId ?? PlanId,
            SourceRecipeVersionId = RecipeVersionId,
            RevisionNumber = revisionNumber,
            NameSnapshot = "Plan 1",
            OperationId = DeterministicGuid("plan-rev-op"),
            CreatedAt = BoilStartUtc.AddDays(-2),
        };

    public static BrewSessionRow MakeSession(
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
            Name = "Recalc Test Session",
            Status = status,
            StartedAt = BoilStartUtc.AddHours(-1),
            CompletedAt = string.Equals(status, "Completed", StringComparison.Ordinal)
                ? BoilEndUtc
                : null,
            CancelledAt = string.Equals(status, "Cancelled", StringComparison.Ordinal)
                ? BoilEndUtc
                : null,
            CurrentCalculationId = currentCalculationId,
            BoilStepId = boilStepId,
            CreatedAt = BoilStartUtc.AddHours(-1),
            UpdatedAt = updatedAt ?? BoilEndUtc,
            ConcurrencyVersion = concurrencyVersion,
            ArchivedAt = archivedAt,
        };

    public static BrewSessionStepRow MakeBoilStep(
        Guid? stepId = null,
        Guid? userId = null,
        Guid? sessionId = null,
        Guid? brewPlanId = null,
        Guid? planRevisionId = null,
        string kind = "Timed",
        string status = "Completed",
        DateTimeOffset? startAt = null,
        DateTimeOffset? endAt = null,
        long concurrencyVersion = BoilStepConcurrencyVersion
    ) =>
        new()
        {
            Id = stepId ?? BoilStepId,
            UserId = userId ?? OwnerId,
            BrewSessionId = sessionId ?? SessionId,
            BrewPlanId = brewPlanId ?? PlanId,
            PlanRevisionId = planRevisionId ?? PlanRevisionId,
            Kind = kind,
            NameSnapshot = "Boil",
            Position = 1,
            Status = status,
            ActualStartAt = startAt ?? BoilStartUtc,
            ActualEndAt = endAt ?? BoilEndUtc,
            ConcurrencyVersion = concurrencyVersion,
            CreatedAt = BoilStartUtc.AddHours(-1),
            UpdatedAt = BoilEndUtc,
        };

    public static (
        BrewMeasurementSelectionRow Selection,
        BrewMeasurementRow Measurement,
        MeasurementRevisionRow Revision
    ) MakeHydrometerMeasurement(
        string role,
        decimal rawSg,
        string stage,
        string fermentationContext = "BeforeAlcohol",
        decimal? tempC = 20m,
        decimal? calTempC = 20m,
        Guid? measurementId = null,
        Guid? revisionId = null
    )
    {
        var mId = measurementId ?? DeterministicGuid($"meas-hydro:{role}:{stage}");
        var rId = revisionId ?? DeterministicGuid($"rev-hydro:{role}:{rawSg}:{stage}");
        var sel = new BrewMeasurementSelectionRow
        {
            Id = DeterministicGuid($"sel:{role}:{mId}"),
            UserId = OwnerId,
            BrewSessionId = SessionId,
            Role = role,
            MeasurementId = mId,
            OperationId = DeterministicGuid($"op-sel:{role}"),
            ConcurrencyVersion = 1L,
            CreatedAt = BoilStartUtc,
            UpdatedAt = BoilStartUtc,
        };
        var meas = new BrewMeasurementRow
        {
            Id = mId,
            UserId = OwnerId,
            BrewSessionId = SessionId,
            Kind = "Density",
            CurrentRevisionId = rId,
            ConcurrencyVersion = 1L,
            CreatedAt = BoilStartUtc,
            UpdatedAt = BoilStartUtc,
        };
        var rev = new MeasurementRevisionRow
        {
            Id = rId,
            UserId = OwnerId,
            BrewSessionId = SessionId,
            MeasurementId = mId,
            RevisionNumber = 1,
            OperationId = DeterministicGuid($"op-meas:{role}"),
            RawValue = rawSg,
            RawUnit = "SG",
            Stage = stage,
            Method = "Hydrometer",
            ObservedOn = DateOnly.FromDateTime(BoilStartUtc.UtcDateTime),
            ObservedTimeZone = "UTC",
            TimePrecision = "Date",
            FermentationContext = fermentationContext,
            TemperatureC = tempC,
            CalibrationTemperatureC = calTempC,
            IsVoid = false,
            CreatedAt = BoilStartUtc,
        };
        return (sel, meas, rev);
    }

    public static (
        BrewMeasurementSelectionRow Selection,
        BrewMeasurementRow Measurement,
        MeasurementRevisionRow Revision
    ) MakeVolumeMeasurement(
        string role,
        decimal rawValue,
        string rawUnit,
        string stage,
        Guid? measurementId = null,
        Guid? revisionId = null
    )
    {
        var mId = measurementId ?? DeterministicGuid($"meas-vol:{role}:{stage}");
        var rId = revisionId ?? DeterministicGuid($"rev-vol:{role}:{rawValue}:{rawUnit}:{stage}");
        var sel = new BrewMeasurementSelectionRow
        {
            Id = DeterministicGuid($"sel:{role}:{mId}"),
            UserId = OwnerId,
            BrewSessionId = SessionId,
            Role = role,
            MeasurementId = mId,
            OperationId = DeterministicGuid($"op-sel:{role}"),
            ConcurrencyVersion = 1L,
            CreatedAt = BoilStartUtc,
            UpdatedAt = BoilStartUtc,
        };
        var meas = new BrewMeasurementRow
        {
            Id = mId,
            UserId = OwnerId,
            BrewSessionId = SessionId,
            Kind = "Volume",
            CurrentRevisionId = rId,
            ConcurrencyVersion = 1L,
            CreatedAt = BoilStartUtc,
            UpdatedAt = BoilStartUtc,
        };
        var rev = new MeasurementRevisionRow
        {
            Id = rId,
            UserId = OwnerId,
            BrewSessionId = SessionId,
            MeasurementId = mId,
            RevisionNumber = 1,
            OperationId = DeterministicGuid($"op-meas:{role}"),
            RawValue = rawValue,
            RawUnit = rawUnit,
            Stage = stage,
            Method = "Volumetric",
            ObservedOn = DateOnly.FromDateTime(BoilStartUtc.UtcDateTime),
            ObservedTimeZone = "UTC",
            TimePrecision = "Date",
            FermentationContext = "Unknown",
            IsVoid = false,
            CreatedAt = BoilStartUtc,
        };
        return (sel, meas, rev);
    }

    public static (BrewIngredientUsageRow Usage, BrewUsageRevisionRow Revision) MakeHopUsage(
        string name,
        decimal amountG,
        string form,
        decimal alphaAcidPercent,
        DateTimeOffset occurredAtUtc,
        Guid? usageId = null,
        Guid? revisionId = null
    )
    {
        var uId = usageId ?? DeterministicGuid($"usage:{name}:{amountG}:{alphaAcidPercent}");
        var rId = revisionId ?? DeterministicGuid($"usage-rev:{uId}:{occurredAtUtc:O}");
        var usage = new BrewIngredientUsageRow
        {
            Id = uId,
            UserId = OwnerId,
            BrewSessionId = SessionId,
            BrewPlanId = PlanId,
            PlanRevisionId = PlanRevisionId,
            StockMode = "AssumedAvailable",
            CurrentRevisionId = rId,
            ConcurrencyVersion = 1L,
            CreatedAt = BoilStartUtc,
            UpdatedAt = BoilStartUtc,
        };
        var rev = new BrewUsageRevisionRow
        {
            Id = rId,
            UserId = OwnerId,
            BrewSessionId = SessionId,
            UsageId = uId,
            RevisionNumber = 1,
            OperationId = DeterministicGuid($"op-usage:{uId}"),
            OriginalName = name,
            Amount = amountG,
            Unit = "g",
            IngredientKind = "Hop",
            Form = form,
            AlphaAcidPercent = alphaAcidPercent,
            OccurredAt = occurredAtUtc,
            IsVoid = false,
            CreatedAt = BoilStartUtc,
        };
        return (usage, rev);
    }

    public static void SeedStandardBrewFacts(BrewActualResultCommandTestSession session)
    {
        session.Plans.Add(MakePlan());
        session.PlanRevisions.Add(MakePlanRevision());
        session.Steps.Add(MakeBoilStep());

        var og = MakeHydrometerMeasurement("OG", 1.050m, "PostBoil", "BeforeAlcohol");
        var fg = MakeHydrometerMeasurement("FG", 1.010m, "Fermentation", "AlcoholPresent");
        var preBoil = MakeHydrometerMeasurement(
            "PreBoilGravity",
            1.050m,
            "PreBoil",
            "BeforeAlcohol"
        );
        var postVol = MakeVolumeMeasurement("PostBoilVolume", 20m, "L", "PostBoil");
        var hop = MakeHopUsage(
            "Magnum",
            30m,
            "WholeLeaf",
            12m,
            BoilStartUtc.AddMinutes(30) // 60 minutes remaining until BoilEndUtc (10:00..11:30, added at 10:30)
        );

        session.Selections.AddRange([
            og.Selection,
            fg.Selection,
            preBoil.Selection,
            postVol.Selection,
        ]);
        session.Measurements.AddRange([
            og.Measurement,
            fg.Measurement,
            preBoil.Measurement,
            postVol.Measurement,
        ]);
        session.MeasurementRevisions.AddRange([
            og.Revision,
            fg.Revision,
            preBoil.Revision,
            postVol.Revision,
        ]);
        session.Usages.Add(hop.Usage);
        session.UsageRevisions.Add(hop.Revision);
    }

    public static Guid DeterministicGuid(string seed)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(seed));
        Span<byte> bytes = stackalloc byte[16];
        hash.AsSpan(0, 16).CopyTo(bytes);
        return new Guid(bytes);
    }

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

    internal sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    internal sealed class AdjustableTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;

        public override DateTimeOffset GetUtcNow() => this.UtcNow;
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
