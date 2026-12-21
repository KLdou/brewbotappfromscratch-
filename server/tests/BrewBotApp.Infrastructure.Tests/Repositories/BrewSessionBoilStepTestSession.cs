using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

internal sealed class BrewSessionBoilStepTestSession : IUnitOfWorkSession
{
    private int flushCalls;

    public List<DomainOperationRow> Operations { get; } = [];
    public List<DomainAuditRow> Audits { get; } = [];
    public List<BrewSessionRow> Sessions { get; } = [];
    public List<BrewSessionStepRow> Steps { get; } = [];
    public List<BrewPlanRow> Plans { get; } =
    [
        new BrewPlanRow
        {
            Id = BrewSessionBoilStepTestData.PlanId,
            UserId = BrewSessionBoilStepTestData.OwnerId,
            SourceRecipeVersionId = Guid.NewGuid(),
            SourceRecipeName = "Boil Test Recipe",
            SchedulePrecision = "Date",
            CurrentRevisionId = BrewSessionBoilStepTestData.PlanRevisionId,
            FrozenRevisionId = BrewSessionBoilStepTestData.PlanRevisionId,
            Name = "Boil Test Plan",
            Status = "Confirmed",
            CreatedAt = BrewSessionBoilStepTestData.BaseNow.AddDays(-2),
            UpdatedAt = BrewSessionBoilStepTestData.BaseNow.AddDays(-2),
            ConcurrencyVersion = 1L,
        },
    ];
    public List<BrewPlanRevisionRow> PlanRevisions { get; } =
    [
        new BrewPlanRevisionRow
        {
            Id = BrewSessionBoilStepTestData.PlanRevisionId,
            UserId = BrewSessionBoilStepTestData.OwnerId,
            BrewPlanId = BrewSessionBoilStepTestData.PlanId,
            SourceRecipeVersionId = Guid.NewGuid(),
            RevisionNumber = 1,
            NameSnapshot = "Boil Test Plan",
            TargetVolumeMl = 20_000m,
            CreatedAt = BrewSessionBoilStepTestData.BaseNow.AddDays(-2),
        },
    ];
    public List<BrewMeasurementSelectionRow> Selections { get; } = [];
    public List<BrewMeasurementRow> Measurements { get; } = [];
    public List<MeasurementRevisionRow> MeasurementRevisions { get; } = [];
    public List<MeasurementCorrectionRow> MeasurementCorrections { get; } = [];
    public List<BrewIngredientUsageRow> Usages { get; } = [];
    public List<BrewUsageRevisionRow> UsageRevisions { get; } = [];
    public List<BrewCalculationRow> Calculations { get; } =
    [
        new BrewCalculationRow
        {
            Id = BrewSessionBoilStepTestData.CalcId,
            UserId = BrewSessionBoilStepTestData.OwnerId,
            BrewPlanId = BrewSessionBoilStepTestData.PlanId,
            PlanRevisionId = BrewSessionBoilStepTestData.PlanRevisionId,
            BrewSessionId = BrewSessionBoilStepTestData.SessionId,
            Scope = "ActualForecast",
            PlanVersion = 1L,
            SessionVersion = 4L,
            EngineVersion = "1.0.0",
            EfficiencySource = "Unknown",
            MissingInputCodes = [],
            CreatedAt = BrewSessionBoilStepTestData.BaseNow.AddHours(-2),
        },
    ];
    public List<CalculationMeasurementInputRow> CalculationMeasurementInputs { get; } = [];
    public List<CalculationUsageInputRow> CalculationUsageInputs { get; } = [];
    public List<BrewEventRow> Events { get; } = [];
    public List<ConversationMessageRow> Messages { get; } = [];

    public bool HasQueryFault { get; set; }
    public bool HasPendingChanges { get; private set; }
    public int FlushFailureAt { get; set; }
    public Exception? FlushFailure { get; set; }
    public int FlushCount => this.flushCalls;
    public int CommitCount { get; private set; }
    public int RollbackCount { get; private set; }
    public Action? OnMessageTableAccess { get; set; }

    public IQueryable<T> GetTable<T>()
        where T : class
    {
        if (typeof(T) == typeof(DomainOperationRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<DomainOperationRow>(this.Operations);
        }

        if (typeof(T) == typeof(DomainAuditRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<DomainAuditRow>(this.Audits);
        }

        if (typeof(T) == typeof(BrewSessionRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<BrewSessionRow>(this.Sessions);
        }

        if (typeof(T) == typeof(BrewSessionStepRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<BrewSessionStepRow>(this.Steps);
        }

        if (typeof(T) == typeof(BrewPlanRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<BrewPlanRow>(this.Plans);
        }

        if (typeof(T) == typeof(BrewPlanRevisionRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<BrewPlanRevisionRow>(this.PlanRevisions);
        }

        if (typeof(T) == typeof(BrewMeasurementSelectionRow))
        {
            return (IQueryable<T>)
                new TestAsyncEnumerable<BrewMeasurementSelectionRow>(this.Selections);
        }

        if (typeof(T) == typeof(BrewMeasurementRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<BrewMeasurementRow>(this.Measurements);
        }

        if (typeof(T) == typeof(MeasurementRevisionRow))
        {
            return (IQueryable<T>)
                new TestAsyncEnumerable<MeasurementRevisionRow>(this.MeasurementRevisions);
        }

        if (typeof(T) == typeof(MeasurementCorrectionRow))
        {
            return (IQueryable<T>)
                new TestAsyncEnumerable<MeasurementCorrectionRow>(this.MeasurementCorrections);
        }

        if (typeof(T) == typeof(BrewIngredientUsageRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<BrewIngredientUsageRow>(this.Usages);
        }

        if (typeof(T) == typeof(BrewUsageRevisionRow))
        {
            return (IQueryable<T>)
                new TestAsyncEnumerable<BrewUsageRevisionRow>(this.UsageRevisions);
        }

        if (typeof(T) == typeof(BrewCalculationRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<BrewCalculationRow>(this.Calculations);
        }

        if (typeof(T) == typeof(CalculationMeasurementInputRow))
        {
            return (IQueryable<T>)
                new TestAsyncEnumerable<CalculationMeasurementInputRow>(
                    this.CalculationMeasurementInputs
                );
        }

        if (typeof(T) == typeof(CalculationUsageInputRow))
        {
            return (IQueryable<T>)
                new TestAsyncEnumerable<CalculationUsageInputRow>(this.CalculationUsageInputs);
        }

        if (typeof(T) == typeof(BrewEventRow))
        {
            return (IQueryable<T>)new TestAsyncEnumerable<BrewEventRow>(this.Events);
        }

        if (typeof(T) == typeof(ConversationMessageRow))
        {
            this.OnMessageTableAccess?.Invoke();
            return (IQueryable<T>)new TestAsyncEnumerable<ConversationMessageRow>(this.Messages);
        }

        throw new NotSupportedException($"Unexpected table {typeof(T).Name}");
    }

    public void Add<T>(T entity)
        where T : class
    {
        this.HasPendingChanges = true;
        switch (entity)
        {
            case DomainOperationRow op:
                this.Operations.Add(op);
                break;
            case DomainAuditRow audit:
                this.Audits.Add(audit);
                break;
            case BrewEventRow ev:
                this.Events.Add(ev);
                break;
            case MeasurementCorrectionRow corr:
                this.MeasurementCorrections.Add(corr);
                break;
            case BrewCalculationRow calc:
                this.Calculations.Add(calc);
                break;
            case CalculationMeasurementInputRow mi:
                this.CalculationMeasurementInputs.Add(mi);
                break;
            case CalculationUsageInputRow ui:
                this.CalculationUsageInputs.Add(ui);
                break;
            default:
                throw new NotSupportedException($"Unexpected Add {typeof(T).Name}");
        }
    }

    public void AddRange<T>(IReadOnlyCollection<T> entities)
        where T : class
    {
        foreach (var entity in entities)
        {
            this.Add(entity);
        }
    }

    public void Remove<T>(T entity)
        where T : class => throw new NotSupportedException($"Unexpected Remove {typeof(T).Name}");

    public void RemoveRange<T>(IReadOnlyCollection<T> entities)
        where T : class =>
        throw new NotSupportedException($"Unexpected RemoveRange {typeof(T).Name}");

    public Task BeginAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }

    public Task FlushAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        this.flushCalls++;
        if (this.FlushFailure is not null && this.flushCalls == this.FlushFailureAt)
        {
            throw this.FlushFailure;
        }

        this.HasPendingChanges = false;
        return Task.CompletedTask;
    }

    public Task CommitAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        this.CommitCount++;
        return Task.CompletedTask;
    }

    public Task RollbackAsync(CancellationToken cancellationToken)
    {
        this.RollbackCount++;
        this.HasPendingChanges = false;
        return Task.CompletedTask;
    }

    public Task DisposeTransactionAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
