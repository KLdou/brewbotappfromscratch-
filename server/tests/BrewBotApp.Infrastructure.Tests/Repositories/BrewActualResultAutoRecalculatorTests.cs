using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Persistence;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewActualResultAutoRecalculatorTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly Guid planId = Guid.Parse("77777777-7777-7777-7777-777777777701");
    private static readonly Guid planRevisionId = Guid.Parse(
        "66666666-6666-6666-6666-666666666601"
    );
    private static readonly DateTimeOffset baseNow = new(2026, 12, 21, 14, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Boundary_guards_reject_null_dependencies_null_arguments_and_cancellation()
    {
        var session = new BrewActualResultCommandTestSession();
        var uow = new EfUnitOfWork(session, new FixedTimeProvider(baseNow));
        using var db = CreateDummyDbContext(baseNow);
        var writer = CreateRealWriter(uow);

        Assert.Throws<ArgumentNullException>(() =>
            new BrewActualResultAutoRecalculator(null!, db, writer)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewActualResultAutoRecalculator(uow, null!, writer)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewActualResultAutoRecalculator(uow, db, null!)
        );

        var sut = new BrewActualResultAutoRecalculator(uow, db, writer);
        var row = MakeSession();
        var ctx = new BrewActualResultWriteContext(ownerId, sessionId, 5L, baseNow);

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            sut.ApplyAfterDomainFlushAsync(null!, ctx)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            sut.ApplyAfterDomainFlushAsync(row, null!)
        );

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.ApplyAfterDomainFlushAsync(row, ctx, cts.Token)
        );
    }

    [Fact]
    public async Task ApplyAfterDomainFlushAsync_executes_phase2_and_phase3_with_single_version_advance_on_real_BrewBotDbContext_and_zero_extra_audits()
    {
        var previousCalcId = Guid.Parse("55555555-5555-5555-5555-555555555501");
        var testSession = new BrewActualResultCommandTestSession();
        var trackedSession = MakeSession(
            status: "Fermenting",
            concurrencyVersion: 7L,
            currentCalculationId: previousCalcId,
            updatedAt: baseNow
        );
        testSession.Sessions.Add(trackedSession);
        testSession.Plans.Add(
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
                CreatedAt = baseNow.AddDays(-3),
                UpdatedAt = baseNow.AddDays(-3),
                ConcurrencyVersion = 3L,
            }
        );
        testSession.PlanRevisions.Add(
            new BrewPlanRevisionRow
            {
                Id = planRevisionId,
                UserId = ownerId,
                BrewPlanId = planId,
                SourceRecipeVersionId = Guid.NewGuid(),
                RevisionNumber = 1,
                NameSnapshot = "Test Plan",
                TargetVolumeMl = 20_000m,
                CreatedAt = baseNow.AddDays(-3),
            }
        );
        testSession.Calculations.Add(
            new BrewCalculationRow
            {
                Id = previousCalcId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                BrewSessionId = sessionId,
                Scope = "ActualForecast",
                PlanVersion = 3L,
                SessionVersion = 7L,
                EngineVersion = "1.0.0",
                EfficiencySource = "Unknown",
                MissingInputCodes = [],
                CreatedAt = baseNow.AddMinutes(-15),
            }
        );

        var saveSnapshots =
            new List<(
                long Version,
                Guid? CurrentCalculationId,
                DateTimeOffset UpdatedAt,
                int Calcs
            )>();
        var interceptor = new SuppressDbSaveChangesInterceptor(() =>
        {
            saveSnapshots.Add(
                (
                    trackedSession.ConcurrencyVersion,
                    trackedSession.CurrentCalculationId,
                    trackedSession.UpdatedAt,
                    testSession.Calculations.Count
                )
            );
        });

        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=model_only;Username=unused")
            .AddInterceptors(interceptor)
            .Options;
        await using var db = new BrewBotDbContext(
            options,
            new FixedTimeProvider(baseNow.AddMinutes(5))
        );
        db.Attach(trackedSession);

        var uow = new DbContextBackedTestUnitOfWork(db, testSession);
        var writer = CreateRealWriter(uow);
        var sut = new BrewActualResultAutoRecalculator(uow, db, writer);

        // Simulate caller Phase 1 flush (even when UpdatedAt == baseNow)
        trackedSession.UpdatedAt = baseNow;
        db.Entry(trackedSession).Property(x => x.UpdatedAt).IsModified = true;
        await uow.SaveChangesAsync();

        var result = await sut.ApplyAfterDomainFlushAsync(
            trackedSession,
            new BrewActualResultWriteContext(ownerId, sessionId, 8L, baseNow)
        );

        Assert.True(result.IsSuccess, $"Unexpected failure: {result.Error}");
        Assert.NotNull(result.Value?.Receipt);
        var newCalcId = result.Value!.Receipt!.CalculationId;
        Assert.NotEqual(previousCalcId, newCalcId);
        Assert.Equal(newCalcId, trackedSession.CurrentCalculationId);
        Assert.Equal(8L, trackedSession.ConcurrencyVersion);
        Assert.Equal(baseNow, trackedSession.UpdatedAt);
        Assert.Empty(testSession.Audits);

        Assert.Equal(3, saveSnapshots.Count);
        // Phase 1: version 7 -> 8, old CurrentCalculationId kept, 1 existing calc
        Assert.Equal((8L, (Guid?)previousCalcId, baseNow, 1), saveSnapshots[0]);
        // Phase 2: new calculation row added BEFORE CurrentCalculationId changes
        Assert.Equal((8L, (Guid?)previousCalcId, baseNow, 2), saveSnapshots[1]);
        // Phase 3: CurrentCalculationId updated to newCalcId WITHOUT advancing ConcurrencyVersion or overwriting UpdatedAt
        Assert.Equal((8L, (Guid?)newCalcId, baseNow, 2), saveSnapshots[2]);
    }

    [Fact]
    public async Task ApplyAfterDomainFlushAsync_for_Cancelled_session_clears_CurrentCalculationId_without_calling_StageAsync_or_advancing_version()
    {
        var previousCalcId = Guid.Parse("55555555-5555-5555-5555-555555555502");
        var testSession = new BrewActualResultCommandTestSession();
        var trackedSession = MakeSession(
            status: "Cancelled",
            concurrencyVersion: 7L,
            currentCalculationId: previousCalcId,
            updatedAt: baseNow
        );
        testSession.Sessions.Add(trackedSession);

        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=model_only;Username=unused")
            .AddInterceptors(new SuppressDbSaveChangesInterceptor())
            .Options;
        await using var db = new BrewBotDbContext(
            options,
            new FixedTimeProvider(baseNow.AddMinutes(5))
        );
        db.Attach(trackedSession);

        var uow = new DbContextBackedTestUnitOfWork(db, testSession);
        var spyWriter = new SpyActualResultWriter(_ =>
            throw new InvalidOperationException(
                "StageAsync must not be called for Cancelled session."
            )
        );
        var sut = new BrewActualResultAutoRecalculator(uow, db, spyWriter);

        // Simulate caller Phase 1 flush advancing version once
        trackedSession.UpdatedAt = baseNow;
        db.Entry(trackedSession).Property(x => x.UpdatedAt).IsModified = true;
        await uow.SaveChangesAsync();
        Assert.Equal(8L, trackedSession.ConcurrencyVersion);

        var result = await sut.ApplyAfterDomainFlushAsync(
            trackedSession,
            new BrewActualResultWriteContext(ownerId, sessionId, 8L, baseNow)
        );

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value?.Receipt);
        Assert.Equal(0, spyWriter.CallCount);
        Assert.Null(trackedSession.CurrentCalculationId);
        Assert.Equal(8L, trackedSession.ConcurrencyVersion);
        Assert.Equal(2, uow.SaveChangesCount);
        Assert.Empty(testSession.Audits);
    }

    [Fact]
    public async Task ApplyAfterDomainFlushAsync_when_StageAsync_fails_returns_failure_without_Phase2_or_Phase3_flush()
    {
        var previousCalcId = Guid.Parse("55555555-5555-5555-5555-555555555503");
        var testSession = new BrewActualResultCommandTestSession();
        var trackedSession = MakeSession(
            status: "Fermenting",
            concurrencyVersion: 8L,
            currentCalculationId: previousCalcId,
            updatedAt: baseNow
        );
        testSession.Sessions.Add(trackedSession);

        var uow = new EfUnitOfWork(testSession, new FixedTimeProvider(baseNow));
        await using var db = CreateDummyDbContext(baseNow);
        var expectedError = new CommandError(CommandFailureKind.InvalidData, "BrewPlanId");
        var spyWriter = new SpyActualResultWriter(_ =>
            CommandResult<BrewActualResultWriteReceipt>.Failure(expectedError)
        );
        var sut = new BrewActualResultAutoRecalculator(uow, db, spyWriter);

        await using var tx = await uow.BeginTransactionAsync();
        var result = await sut.ApplyAfterDomainFlushAsync(
            trackedSession,
            new BrewActualResultWriteContext(ownerId, sessionId, 8L, baseNow)
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(expectedError, result.Error);
        Assert.Equal(1, spyWriter.CallCount);
        Assert.Equal(0, testSession.FlushCount);
        Assert.Equal(previousCalcId, trackedSession.CurrentCalculationId);
        Assert.Empty(testSession.Audits);
        await tx.DisposeAsync();
    }

    [Fact]
    public async Task AddBrewBotPersistence_and_AddBrewBotApplication_resolve_recalculator_and_all_triggered_commands_with_ValidateScopes_and_ValidateOnBuild()
    {
        var persistenceOnly = new ServiceCollection();
        persistenceOnly.AddBrewBotPersistence("Host=localhost;Database=unused_di_test;Username=u");
        await using (
            var persistenceProvider = persistenceOnly.BuildServiceProvider(
                new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
            )
        )
        {
            await using var scope1 = persistenceProvider.CreateAsyncScope();
            var recalc1 =
                scope1.ServiceProvider.GetRequiredService<IBrewActualResultAutoRecalculator>();
            var recalc2 =
                scope1.ServiceProvider.GetRequiredService<IBrewActualResultAutoRecalculator>();
            Assert.IsType<BrewActualResultAutoRecalculator>(recalc1);
            Assert.Same(recalc1, recalc2);

            await using var scope2 = persistenceProvider.CreateAsyncScope();
            Assert.NotSame(
                recalc1,
                scope2.ServiceProvider.GetRequiredService<IBrewActualResultAutoRecalculator>()
            );
        }

        var fullServices = new ServiceCollection();
        fullServices.AddBrewBotApplication();
        fullServices.AddBrewBotPersistence("Host=localhost;Database=unused_di_test;Username=u");
        fullServices.AddScoped<IApplicationActorContext>(_ => new TestActor(ownerId));
        await using var provider = fullServices.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        await using var scope = provider.CreateAsyncScope();
        Assert.NotNull(
            scope.ServiceProvider.GetRequiredService<IBrewActualResultAutoRecalculator>()
        );
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IBrewMeasurementCommands>());
        Assert.NotNull(
            scope.ServiceProvider.GetRequiredService<IBrewMeasurementSelectionCommands>()
        );
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IBrewSessionBoilStepCommands>());
    }

    private static BrewSessionRow MakeSession(
        string status = "Fermenting",
        long concurrencyVersion = 7L,
        Guid? currentCalculationId = null,
        DateTimeOffset? updatedAt = null
    ) =>
        new()
        {
            Id = sessionId,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            Status = status,
            StartedAt = baseNow.AddHours(-3),
            CurrentCalculationId = currentCalculationId,
            CreatedAt = baseNow.AddHours(-3),
            UpdatedAt = updatedAt ?? baseNow.AddHours(-1),
            ConcurrencyVersion = concurrencyVersion,
        };

    private static IBrewActualResultWriter CreateRealWriter(IUnitOfWork uow) =>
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
        );

    private static BrewBotDbContext CreateDummyDbContext(DateTimeOffset utcNow)
    {
        var conn = new NoOpDbConnection();
        var options = new DbContextOptionsBuilder<BrewBotDbContext>().UseNpgsql(conn).Options;
        return new BrewBotDbContext(options, new FixedTimeProvider(utcNow));
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class TestActor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId => userId;
        public bool CanMutateDomain => true;
    }

    private sealed class SpyActualResultWriter(
        Func<BrewActualResultWriteContext, CommandResult<BrewActualResultWriteReceipt>> handler
    ) : IBrewActualResultWriter
    {
        public int CallCount { get; private set; }

        public Task<CommandResult<BrewActualResultWriteReceipt>> StageAsync(
            BrewActualResultWriteContext context,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            return Task.FromResult(handler(context));
        }
    }

    private sealed class SuppressDbSaveChangesInterceptor(Action? onSaving = null)
        : SaveChangesInterceptor
    {
        public override InterceptionResult<int> SavingChanges(
            DbContextEventData eventData,
            InterceptionResult<int> result
        )
        {
            onSaving?.Invoke();
            return InterceptionResult<int>.SuppressWithResult(1);
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            onSaving?.Invoke();
            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(1));
        }
    }

    private sealed class DbContextBackedTestUnitOfWork(
        BrewBotDbContext db,
        BrewActualResultCommandTestSession backingSession
    ) : IUnitOfWork
    {
        public int SaveChangesCount { get; private set; }

        public IRepository<TEntity> GetRepository<TEntity>()
            where TEntity : class => throw new NotSupportedException();

        public IQueryable<TEntity> GetTable<TEntity>()
            where TEntity : class => backingSession.GetTable<TEntity>();

        public void Add<TEntity>(TEntity entity)
            where TEntity : class => backingSession.Add(entity);

        public void AddRange<TEntity>(IEnumerable<TEntity> entities)
            where TEntity : class => backingSession.AddRange(entities.ToArray());

        public void Remove<TEntity>(TEntity entity)
            where TEntity : class => backingSession.Remove(entity);

        public void RemoveRange<TEntity>(IEnumerable<TEntity> entities)
            where TEntity : class => backingSession.RemoveRange(entities.ToArray());

        public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            this.SaveChangesCount++;
            await db.SaveChangesAsync(cancellationToken);
        }

        public Task<TResult> ExecuteAsync<TResult>(
            Func<IUnitOfWorkScope, CancellationToken, Task<TResult>> action,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class NoOpDbConnection : DbConnection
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

        protected override DbCommand CreateDbCommand() => throw new NotSupportedException();
    }
}
