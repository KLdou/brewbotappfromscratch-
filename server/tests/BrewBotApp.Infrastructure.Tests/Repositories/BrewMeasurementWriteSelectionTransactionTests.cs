using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewMeasurementWriteSelectionTransactionTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly Guid measurementId = Guid.Parse("99999999-9999-9999-9999-999999999901");
    private static readonly Guid rev1Id = Guid.Parse("99999999-9999-9999-9999-999999999911");
    private static readonly DateTimeOffset fixedNow = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly observedDate = new(2026, 12, 13);

    [Fact]
    public async Task ChangeSelectionAsync_with_real_EfUnitOfWork_maps_concurrency_on_flush_and_allows_confirm_after_preview_in_same_scope()
    {
        // 1. Concurrency exception on flush -> Conflict(ExpectedSessionConcurrencyVersion), 1 rollback, 0 commits
        var raceSession = CreateSeededSession(selectedAsOg: false);
        raceSession.FlushFailureAt = 1;
        raceSession.FlushFailure = new DbUpdateConcurrencyException("selection race");
        var raceUow = new EfUnitOfWork(raceSession, new FixedTimeProvider(fixedNow));
        var raceDb = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(fixedNow);
        var raceRepo = new BrewMeasurementWriteRepository(
            raceUow,
            raceDb,
            new UnavailableBrewMeasurementConfirmationContext(),
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(raceUow, raceDb),
            new FixedTimeProvider(fixedNow)
        );

        var raceRes = await raceRepo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "tx-sel-race",
                sessionId,
                4,
                "OG",
                "Set",
                measurementId,
                rev1Id
            )
        );
        Assert.False(raceRes.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, raceRes.Error?.Kind);
        Assert.Equal("ExpectedSessionConcurrencyVersion", raceRes.Error?.Field);
        Assert.Equal(1, raceSession.RollbackCount);
        Assert.Equal(0, raceSession.CommitCount);

        // 2. Preview clean rollback leaves the SAME EfUnitOfWork scope usable for confirmation
        var previewSession = CreateSeededSession(selectedAsOg: true);
        var previewUow = new EfUnitOfWork(previewSession, new FixedTimeProvider(fixedNow));
        var previewDb = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(fixedNow);
        var confirmationContext = new TestBrewMeasurementConfirmationContext();
        var previewRepo = new BrewMeasurementWriteRepository(
            previewUow,
            previewDb,
            confirmationContext,
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(previewUow, previewDb),
            new FixedTimeProvider(fixedNow)
        );

        var preview = await previewRepo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "tx-sel-clear",
                sessionId,
                4,
                "OG",
                "Clear",
                measurementId,
                rev1Id
            )
        );
        Assert.True(preview.IsSuccess, $"Unexpected error: {preview.Error}");
        Assert.False(preview.Value!.Committed);
        Assert.Equal(1, previewSession.RollbackCount);
        Assert.Equal(0, previewSession.CommitCount);

        confirmationContext.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "tx-sel-clear",
            sessionId,
            measurementId,
            preview.Value.Preview!.PreviewHash,
            preview.Value.Preview.IssuedAtUtc,
            preview.Value.Preview.ExpiresAtUtc,
            fixedNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0xAA, 32).ToArray()
        );
        var confirmed = await previewRepo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "tx-sel-clear",
                sessionId,
                4,
                "OG",
                "Clear",
                measurementId,
                rev1Id,
                preview.Value.Preview.PreviewHash
            )
        );
        Assert.True(confirmed.IsSuccess, $"Unexpected error: {confirmed.Error}");
        Assert.True(confirmed.Value!.Committed);
        Assert.Equal(1, previewSession.RollbackCount);
        Assert.Equal(1, previewSession.CommitCount);
    }

    private static InMemorySelectionSession CreateSeededSession(bool selectedAsOg)
    {
        var s = new InMemorySelectionSession();
        var opId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var planRevisionId = Guid.NewGuid();
        s.Plans.Add(
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                SourceRecipeVersionId = Guid.NewGuid(),
                SourceRecipeName = "Test Recipe",
                SchedulePrecision = "Date",
                CurrentRevisionId = planRevisionId,
                FrozenRevisionId = planRevisionId,
                Name = "Test Plan",
                Status = "Confirmed",
                CreatedAt = fixedNow.AddDays(-2),
                UpdatedAt = fixedNow.AddDays(-2),
                ConcurrencyVersion = 1L,
            }
        );
        s.PlanRevisions.Add(
            new BrewPlanRevisionRow
            {
                Id = planRevisionId,
                UserId = ownerId,
                BrewPlanId = planId,
                SourceRecipeVersionId = Guid.NewGuid(),
                RevisionNumber = 1,
                NameSnapshot = "Test Plan",
                TargetVolumeMl = 20_000m,
                CreatedAt = fixedNow.AddDays(-2),
            }
        );
        s.Sessions.Add(
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                Status = "Fermenting",
                StartedAt = fixedNow.AddDays(-2),
                CreatedAt = fixedNow.AddDays(-2),
                UpdatedAt = fixedNow.AddDays(-1),
                ConcurrencyVersion = 4L,
            }
        );
        s.Measurements.Add(
            new BrewMeasurementRow
            {
                Id = measurementId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Kind = "Density",
                CurrentRevisionId = rev1Id,
                CreatedAt = fixedNow.AddHours(-2),
                UpdatedAt = fixedNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
        s.Revisions.Add(
            new MeasurementRevisionRow
            {
                Id = rev1Id,
                UserId = ownerId,
                MeasurementId = measurementId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = opId,
                RawValue = 1.052m,
                RawUnit = "SG",
                Stage = "PostBoil",
                Method = "Hydrometer",
                TemperatureC = 20m,
                CalibrationTemperatureC = 20m,
                ObservedOn = observedDate,
                ObservedTimeZone = "UTC",
                TimePrecision = "Date",
                FermentationContext = "BeforeAlcohol",
                IsVoid = false,
                CreatedAt = fixedNow.AddHours(-2),
            }
        );
        if (selectedAsOg)
        {
            s.Selections.Add(
                new BrewMeasurementSelectionRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    Role = "OG",
                    MeasurementId = measurementId,
                    OperationId = opId,
                    CreatedAt = fixedNow.AddHours(-2),
                    UpdatedAt = fixedNow.AddHours(-2),
                    ConcurrencyVersion = 1L,
                }
            );
        }

        return s;
    }

    private sealed class InMemorySelectionSession : IUnitOfWorkSession
    {
        private int flushCalls;

        public List<DomainOperationRow> Operations { get; } = [];
        public List<DomainAuditRow> Audits { get; } = [];
        public List<BrewSessionRow> Sessions { get; } = [];
        public List<BrewPlanRow> Plans { get; } = [];
        public List<BrewPlanRevisionRow> PlanRevisions { get; } = [];
        public List<BrewSessionStepRow> Steps { get; } = [];
        public List<BrewMeasurementRow> Measurements { get; } = [];
        public List<MeasurementRevisionRow> Revisions { get; } = [];
        public List<BrewMeasurementSelectionRow> Selections { get; } = [];
        public List<MeasurementCorrectionRow> Corrections { get; } = [];
        public List<BrewIngredientUsageRow> Usages { get; } = [];
        public List<BrewUsageRevisionRow> UsageRevisions { get; } = [];
        public List<BrewCalculationRow> Calculations { get; } = [];
        public List<CalculationMeasurementInputRow> CalculationMeasurementInputs { get; } = [];
        public List<CalculationUsageInputRow> CalculationUsageInputs { get; } = [];
        public List<BrewEventRow> Events { get; } = [];
        public List<ConversationMessageRow> Messages { get; } = [];

        public bool HasQueryFault { get; set; }
        public bool HasPendingChanges { get; private set; }
        public int FlushFailureAt { get; set; }
        public Exception? FlushFailure { get; set; }
        public int CommitCount { get; private set; }
        public int RollbackCount { get; private set; }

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

            if (typeof(T) == typeof(BrewPlanRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewPlanRow>(this.Plans);
            }

            if (typeof(T) == typeof(BrewPlanRevisionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewPlanRevisionRow>(this.PlanRevisions);
            }

            if (typeof(T) == typeof(BrewSessionStepRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewSessionStepRow>(this.Steps);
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
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewCalculationRow>(this.Calculations);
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

            if (typeof(T) == typeof(BrewMeasurementRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewMeasurementRow>(this.Measurements);
            }

            if (typeof(T) == typeof(MeasurementRevisionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<MeasurementRevisionRow>(this.Revisions);
            }

            if (typeof(T) == typeof(BrewMeasurementSelectionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewMeasurementSelectionRow>(this.Selections);
            }

            if (typeof(T) == typeof(MeasurementCorrectionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<MeasurementCorrectionRow>(this.Corrections);
            }

            if (typeof(T) == typeof(BrewEventRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewEventRow>(this.Events);
            }

            if (typeof(T) == typeof(ConversationMessageRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<ConversationMessageRow>(this.Messages);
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
                case BrewMeasurementSelectionRow sel:
                    this.Selections.Add(sel);
                    break;
                case MeasurementCorrectionRow corr:
                    this.Corrections.Add(corr);
                    break;
                case BrewEventRow ev:
                    this.Events.Add(ev);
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
            where T : class
        {
            this.HasPendingChanges = true;
            if (entity is BrewMeasurementSelectionRow sel)
            {
                this.Selections.Remove(sel);
                return;
            }

            throw new NotSupportedException($"Unexpected Remove {typeof(T).Name}");
        }

        public void RemoveRange<T>(IReadOnlyCollection<T> entities)
            where T : class => throw new NotSupportedException();

        public Task BeginAsync(CancellationToken cancellationToken) => Task.CompletedTask;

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
            this.CommitCount++;
            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken cancellationToken)
        {
            this.RollbackCount++;
            this.HasPendingChanges = false;
            return Task.CompletedTask;
        }

        public Task DisposeTransactionAsync(CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
