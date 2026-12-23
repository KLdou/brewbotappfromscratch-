using System.Collections;
using System.Linq.Expressions;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore.Query;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

internal static class BrewActualResultWriterTestData
{
    public static readonly Guid OwnerId = Guid.Parse("11111111-1111-1111-1111-111111111101");
    public static readonly Guid OtherOwnerId = Guid.Parse("99999999-9999-9999-9999-999999999901");
    public static readonly Guid PlanId = Guid.Parse("22222222-2222-2222-2222-222222222201");
    public static readonly Guid OtherPlanId = Guid.Parse("22222222-2222-2222-2222-222222222299");
    public static readonly Guid PlanRevisionId = Guid.Parse("33333333-3333-3333-3333-333333333301");
    public static readonly Guid OtherPlanRevisionId = Guid.Parse(
        "33333333-3333-3333-3333-333333333399"
    );
    public static readonly Guid SessionId = Guid.Parse("44444444-4444-4444-4444-444444444401");
    public static readonly Guid OtherSessionId = Guid.Parse("44444444-4444-4444-4444-444444444499");
    public static readonly Guid BoilStepId = Guid.Parse("55555555-5555-5555-5555-555555555501");
    public static readonly Guid OtherStepId = Guid.Parse("55555555-5555-5555-5555-555555555502");
    public static readonly Guid RecipeVersionId = Guid.Parse(
        "66666666-6666-6666-6666-666666666601"
    );

    public const long PlanConcurrencyVersion = 11;
    public const int PlanRevisionNumber = 3;
    public const long SessionConcurrencyVersion = 7;
    public const long BoilStepConcurrencyVersion = 5;

    public static readonly DateTimeOffset BoilStartUtc = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);
    public static readonly DateTimeOffset BoilEndUtc = new(2026, 12, 21, 11, 30, 0, TimeSpan.Zero);
    public static readonly DateTimeOffset OperationAtUtc = new(
        2026,
        12,
        21,
        12,
        15,
        30,
        TimeSpan.Zero
    );

    public static BrewActualResultCalculator CreateRealCalculator()
    {
        var measCalc = new MeasurementCorrectionCalculator();
        var unitConv = new UnitConversionCalculator();
        var corrSvc = new BrewMeasurementCorrectionService(measCalc, unitConv);
        var recipeCalc = new BrewRecipeAndBatchCalculator();
        return new BrewActualResultCalculator(corrSvc, measCalc, recipeCalc);
    }

    public static BrewActualResultWriteContext DefaultContext(
        IReadOnlyDictionary<Guid, Guid>? opCorrectionIds = null,
        long? sessionVersion = null,
        DateTimeOffset? operationAtUtc = null
    ) =>
        new(
            OwnerId,
            SessionId,
            sessionVersion ?? SessionConcurrencyVersion,
            operationAtUtc ?? OperationAtUtc,
            opCorrectionIds
        );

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
        Guid? userId = null,
        Guid? sessionId = null,
        Guid? planId = null,
        Guid? planRevisionId = null,
        string status = "Brewing",
        long concurrencyVersion = SessionConcurrencyVersion,
        DateTimeOffset? archivedAt = null,
        Guid? currentCalculationId = null,
        Guid? boilStepId = null
    ) =>
        new()
        {
            Id = sessionId ?? SessionId,
            UserId = userId ?? OwnerId,
            BrewPlanId = planId ?? PlanId,
            PlanRevisionId = planRevisionId ?? PlanRevisionId,
            Status = status,
            StartedAt = BoilStartUtc.AddHours(-1),
            ConcurrencyVersion = concurrencyVersion,
            ArchivedAt = archivedAt,
            CurrentCalculationId = currentCalculationId,
            BoilStepId = boilStepId,
            CreatedAt = BoilStartUtc.AddHours(-1),
            UpdatedAt = BoilStartUtc,
        };

    public static BrewSessionStepRow MakeStep(
        Guid? stepId = null,
        Guid? userId = null,
        Guid? sessionId = null,
        Guid? planId = null,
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
            BrewPlanId = planId ?? PlanId,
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
        decimal? offset = null,
        string? offsetUnit = null,
        Guid? measurementId = null,
        Guid? revisionId = null,
        bool isVoid = false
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
            ConcurrencyVersion = 1,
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
            ConcurrencyVersion = 2,
            CreatedAt = BoilStartUtc,
            UpdatedAt = BoilStartUtc,
        };
        var rev = new MeasurementRevisionRow
        {
            Id = rId,
            UserId = OwnerId,
            MeasurementId = mId,
            BrewSessionId = SessionId,
            RevisionNumber = 4,
            OperationId = DeterministicGuid($"op-rev:{rId}"),
            RawValue = rawSg,
            RawUnit = "SG",
            Stage = stage,
            Method = "Hydrometer",
            TemperatureC = tempC,
            ObservedOn = new DateOnly(2026, 12, 21),
            ObservedTimeZone = "UTC",
            TimePrecision = "Date",
            FermentationContext = fermentationContext,
            InstrumentOffset = offset,
            InstrumentOffsetUnit = offsetUnit,
            CalibrationTemperatureC = calTempC,
            WortCorrectionFactor = null,
            IsVoid = isVoid,
            CreatedAt = BoilStartUtc.AddMinutes(5),
        };
        return (sel, meas, rev);
    }

    public static (
        BrewMeasurementSelectionRow Selection,
        BrewMeasurementRow Measurement,
        MeasurementRevisionRow Revision
    ) MakeRefractometerMeasurement(
        string role,
        decimal rawBrix,
        string stage,
        string fermentationContext,
        decimal? wcf = 1.04m,
        decimal? offset = null,
        string? offsetUnit = null,
        Guid? measurementId = null,
        Guid? revisionId = null
    )
    {
        var mId = measurementId ?? DeterministicGuid($"meas-ref:{role}:{stage}");
        var rId = revisionId ?? DeterministicGuid($"rev-ref:{role}:{rawBrix}:{stage}");
        var sel = new BrewMeasurementSelectionRow
        {
            Id = DeterministicGuid($"sel:{role}:{mId}"),
            UserId = OwnerId,
            BrewSessionId = SessionId,
            Role = role,
            MeasurementId = mId,
            OperationId = DeterministicGuid($"op-sel:{role}"),
            ConcurrencyVersion = 1,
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
            ConcurrencyVersion = 2,
            CreatedAt = BoilStartUtc,
            UpdatedAt = BoilStartUtc,
        };
        var rev = new MeasurementRevisionRow
        {
            Id = rId,
            UserId = OwnerId,
            MeasurementId = mId,
            BrewSessionId = SessionId,
            RevisionNumber = 4,
            OperationId = DeterministicGuid($"op-rev:{rId}"),
            RawValue = rawBrix,
            RawUnit = "Brix",
            Stage = stage,
            Method = "Refractometer",
            TemperatureC = null,
            ObservedOn = new DateOnly(2026, 12, 21),
            ObservedTimeZone = "UTC",
            TimePrecision = "Date",
            FermentationContext = fermentationContext,
            InstrumentOffset = offset,
            InstrumentOffsetUnit = offsetUnit,
            CalibrationTemperatureC = null,
            WortCorrectionFactor = wcf,
            IsVoid = false,
            CreatedAt = BoilStartUtc.AddMinutes(5),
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
        var mId = measurementId ?? DeterministicGuid($"meas-vol:{role}");
        var rId = revisionId ?? DeterministicGuid($"rev-vol:{role}:{rawValue}:{rawUnit}");
        var sel = new BrewMeasurementSelectionRow
        {
            Id = DeterministicGuid($"sel:{role}:{mId}"),
            UserId = OwnerId,
            BrewSessionId = SessionId,
            Role = role,
            MeasurementId = mId,
            OperationId = DeterministicGuid($"op-sel:{role}"),
            ConcurrencyVersion = 1,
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
            ConcurrencyVersion = 2,
            CreatedAt = BoilStartUtc,
            UpdatedAt = BoilStartUtc,
        };
        var rev = new MeasurementRevisionRow
        {
            Id = rId,
            UserId = OwnerId,
            MeasurementId = mId,
            BrewSessionId = SessionId,
            RevisionNumber = 2,
            OperationId = DeterministicGuid($"op-rev:{rId}"),
            RawValue = rawValue,
            RawUnit = rawUnit,
            Stage = stage,
            Method = "Volumetric",
            ObservedOn = new DateOnly(2026, 12, 21),
            ObservedTimeZone = "UTC",
            TimePrecision = "Date",
            FermentationContext = "Unknown",
            IsVoid = false,
            CreatedAt = BoilStartUtc.AddMinutes(5),
        };
        return (sel, meas, rev);
    }

    public static (BrewIngredientUsageRow Usage, BrewUsageRevisionRow Revision) MakeUsage(
        string name,
        decimal amount,
        string unit,
        string? form,
        decimal? alphaAcidPercent,
        DateTimeOffset? occurredAt,
        Guid? usageId = null,
        Guid? revisionId = null,
        Guid? operationId = null,
        Guid? canonicalAtUseId = null,
        bool isVoid = false,
        string? ingredientKind = "Hop"
    )
    {
        var uId = usageId ?? DeterministicGuid($"usage:{name}:{occurredAt?.Ticks}");
        var rId = revisionId ?? DeterministicGuid($"usage-rev:{name}:{occurredAt?.Ticks}");
        var opId = operationId ?? DeterministicGuid($"usage-op:{rId}");
        var usage = new BrewIngredientUsageRow
        {
            Id = uId,
            UserId = OwnerId,
            BrewSessionId = SessionId,
            BrewPlanId = PlanId,
            PlanRevisionId = PlanRevisionId,
            StockMode = "Untracked",
            CurrentRevisionId = rId,
            ConcurrencyVersion = 3,
            CreatedAt = BoilStartUtc,
            UpdatedAt = BoilStartUtc,
        };
        var rev = new BrewUsageRevisionRow
        {
            Id = rId,
            UserId = OwnerId,
            UsageId = uId,
            BrewSessionId = SessionId,
            RevisionNumber = 2,
            OperationId = opId,
            OriginalName = name,
            CanonicalAtUseId = canonicalAtUseId,
            Amount = amount,
            Unit = unit,
            IngredientKind = ingredientKind,
            Form = form,
            AlphaAcidPercent = alphaAcidPercent,
            OccurredAt = occurredAt,
            IsVoid = isVoid,
            CreatedAt = BoilStartUtc.AddMinutes(10),
        };
        return (usage, rev);
    }

    public static BrewEventRow MakeUsageEvent(
        Guid usageId,
        Guid operationId,
        Guid? stepId,
        DateTimeOffset? eventOccurredAt = null,
        Guid? eventId = null
    ) =>
        new()
        {
            Id = eventId ?? DeterministicGuid($"evt:{usageId}:{operationId}:{stepId}"),
            UserId = OwnerId,
            BrewSessionId = SessionId,
            OperationId = operationId,
            Kind = "IngredientAdded",
            OccurredAt = eventOccurredAt ?? BoilStartUtc.AddMinutes(59),
            Description = "Added",
            StepId = stepId,
            UsageId = usageId,
            CreatedAt = BoilStartUtc.AddMinutes(10),
        };

    public static RepositoryTestUnitOfWork CreateBaseUnitOfWork(
        BrewSessionRow? session = null,
        IEnumerable<BrewSessionStepRow>? steps = null
    )
    {
        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([MakePlan()]);
        uow.RegisterTable([MakePlanRevision()]);
        uow.RegisterTable([session ?? MakeSession(boilStepId: BoilStepId)]);
        uow.RegisterTable(steps ?? [MakeStep(BoilStepId), MakeStep(OtherStepId)]);
        return uow;
    }

    public static Guid DeterministicGuid(string seed)
    {
        var hash = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(seed)
        );
        return new Guid(hash.AsSpan(0, 16));
    }

    public sealed class RecordingActualResultCalculator(IBrewActualResultCalculator inner)
        : IBrewActualResultCalculator
    {
        public List<BrewActualResultFacts> Calls { get; } = [];
        public Func<
            BrewActualResultFacts,
            CommandResult<BrewActualResultSnapshot>
        >? Override { get; set; }
        public Action<BrewActualResultFacts>? OnCalculate { get; set; }

        public CommandResult<BrewActualResultSnapshot> Calculate(BrewActualResultFacts facts)
        {
            this.Calls.Add(facts);
            this.OnCalculate?.Invoke(facts);
            return this.Override is not null ? this.Override(facts) : inner.Calculate(facts);
        }
    }

    public sealed class CountingUnitOfWork(RepositoryTestUnitOfWork inner) : IUnitOfWork
    {
        public Dictionary<Type, int> MaterializationCounts { get; } = new();
        public Action<object?>? OnObservedElement { get; set; }
        public int TotalMaterializations => this.MaterializationCounts.Values.Sum();
        public IReadOnlyList<object> AddedEntities => inner.AddedEntities;
        public IReadOnlyList<object> RemovedEntities => inner.RemovedEntities;
        public int SaveChangesCallCount => inner.SaveChangesCallCount;
        public int BeginTransactionCallCount => inner.BeginTransactionCallCount;

        public IRepository<T> GetRepository<T>()
            where T : class => inner.GetRepository<T>();

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            var source = inner.GetTable<T>();
            return new CountingAsyncQueryable<T>(
                source,
                () =>
                {
                    this.MaterializationCounts.TryGetValue(typeof(T), out var count);
                    this.MaterializationCounts[typeof(T)] = count + 1;
                },
                item => this.OnObservedElement?.Invoke(item)
            );
        }

        public void Add<T>(T entity)
            where T : class => inner.Add(entity);

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class => inner.AddRange(entities);

        public void Remove<T>(T entity)
            where T : class => inner.Remove(entity);

        public void RemoveRange<T>(IEnumerable<T> entities)
            where T : class => inner.RemoveRange(entities);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            inner.SaveChangesAsync(cancellationToken);

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        ) => inner.BeginTransactionAsync(cancellationToken);

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => inner.ExecuteAsync(action, cancellationToken);

        public ValueTask DisposeAsync() => inner.DisposeAsync();

        private sealed class CountingAsyncQueryable<T> : IOrderedQueryable<T>, IAsyncEnumerable<T>
        {
            private readonly IQueryable<T> innerQueryable;
            private readonly Action onMaterialize;
            private readonly Action<object?> onObservedElement;
            private readonly CountingAsyncQueryProvider provider;

            public CountingAsyncQueryable(
                IQueryable<T> innerQueryable,
                Action onMaterialize,
                Action<object?> onObservedElement
            )
            {
                this.innerQueryable = innerQueryable;
                this.onMaterialize = onMaterialize;
                this.onObservedElement = onObservedElement;
                this.provider = new CountingAsyncQueryProvider(
                    innerQueryable.Provider,
                    onMaterialize,
                    onObservedElement
                );
            }

            public Type ElementType => this.innerQueryable.ElementType;
            public Expression Expression => this.innerQueryable.Expression;
            public IQueryProvider Provider => this.provider;

            public IEnumerator<T> GetEnumerator()
            {
                this.onMaterialize();
                return new ObservingEnumerator<T>(
                    this.innerQueryable.GetEnumerator(),
                    this.onObservedElement
                );
            }

            IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();

            public IAsyncEnumerator<T> GetAsyncEnumerator(
                CancellationToken cancellationToken = default
            )
            {
                this.onMaterialize();
                return new ObservingAsyncEnumerator<T>(
                    ((IAsyncEnumerable<T>)this.innerQueryable).GetAsyncEnumerator(
                        cancellationToken
                    ),
                    this.onObservedElement
                );
            }
        }

        private sealed class ObservingEnumerator<T>(
            IEnumerator<T> inner,
            Action<object?> onObservedElement
        ) : IEnumerator<T>
        {
            public T Current => inner.Current;
            object? IEnumerator.Current => inner.Current;

            public bool MoveNext()
            {
                if (!inner.MoveNext())
                {
                    return false;
                }

                onObservedElement(inner.Current);
                return true;
            }

            public void Reset() => inner.Reset();

            public void Dispose() => inner.Dispose();
        }

        private sealed class ObservingAsyncEnumerator<T>(
            IAsyncEnumerator<T> inner,
            Action<object?> onObservedElement
        ) : IAsyncEnumerator<T>
        {
            public T Current => inner.Current;

            public async ValueTask<bool> MoveNextAsync()
            {
                if (!await inner.MoveNextAsync())
                {
                    return false;
                }

                onObservedElement(inner.Current);
                return true;
            }

            public ValueTask DisposeAsync() => inner.DisposeAsync();
        }

        private sealed class CountingAsyncQueryProvider(
            IQueryProvider innerProvider,
            Action onMaterialize,
            Action<object?> onObservedElement
        ) : IAsyncQueryProvider
        {
            public IQueryable CreateQuery(Expression expression)
            {
                var q = innerProvider.CreateQuery(expression);
                var elementType = q.ElementType;
                var wrapperType = typeof(CountingAsyncQueryable<>).MakeGenericType(elementType);
                return (IQueryable)
                    Activator.CreateInstance(wrapperType, q, onMaterialize, onObservedElement)!;
            }

            public IQueryable<TElement> CreateQuery<TElement>(Expression expression) =>
                new CountingAsyncQueryable<TElement>(
                    innerProvider.CreateQuery<TElement>(expression),
                    onMaterialize,
                    onObservedElement
                );

            public object? Execute(Expression expression)
            {
                onMaterialize();
                return innerProvider.Execute(expression);
            }

            public TResult Execute<TResult>(Expression expression)
            {
                onMaterialize();
                return innerProvider.Execute<TResult>(expression);
            }

            public TResult ExecuteAsync<TResult>(
                Expression expression,
                CancellationToken cancellationToken = default
            )
            {
                onMaterialize();
                return ((IAsyncQueryProvider)innerProvider).ExecuteAsync<TResult>(
                    expression,
                    cancellationToken
                );
            }
        }
    }
}
