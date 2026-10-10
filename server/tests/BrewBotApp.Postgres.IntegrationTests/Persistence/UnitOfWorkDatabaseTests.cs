using System.Data.Common;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.TestSupport.Fixtures;
using BrewBotApp.TestSupport.Postgres;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit.Abstractions;

namespace BrewBotApp.Postgres.IntegrationTests.Persistence;

public sealed class UnitOfWorkDatabaseTests(
    OwnedPersistenceFixture fixture,
    ITestOutputHelper output
) : IClassFixture<OwnedPersistenceFixture>
{
    [Fact]
    public async Task Get_table_supports_provider_backed_filtering_ordering_projection_and_async_execution()
    {
        var prefix = $"uow-query.{Guid.NewGuid():N}";
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var parentId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        await using (var seed = fixture.CreateRuntimeContext())
        {
            var parent = CreateCanonical(parentId, $"{prefix}.parent");
            var child = CreateCanonical(childId, $"{prefix}.child");
            child.ParentId = parentId;
            seed.CanonicalIngredients.AddRange(
                CreateCanonical(ids[0], $"{prefix}.z"),
                CreateCanonical(ids[1], $"{prefix}.a"),
                parent,
                child
            );
            await seed.SaveChangesAsync();
        }

        await using var context = fixture.CreateRuntimeContext();
        await using var unitOfWork = new EfUnitOfWork(context, TimeProvider.System);
        var keys = await unitOfWork
            .GetTable<CanonicalIngredientRow>()
            .Where(row => row.CanonicalKey == $"{prefix}.a" || row.CanonicalKey == $"{prefix}.z")
            .OrderBy(row => row.CanonicalKey)
            .Select(row => row.CanonicalKey)
            .ToArrayAsync();

        Assert.Equal(new[] { $"{prefix}.a", $"{prefix}.z" }, keys);

        var childWithParent = await unitOfWork
            .GetTable<CanonicalIngredientRow>()
            .Where(row => row.Id == childId)
            .Include(row => row.CanonicalIngredient)
            .SingleAsync();
        Assert.Equal($"{prefix}.parent", childWithParent.CanonicalIngredient!.CanonicalKey);
    }

    [Fact]
    public async Task Get_table_results_are_tracked_and_saved_by_the_same_unit_of_work()
    {
        var id = Guid.NewGuid();
        var key = $"uow-query-tracked.{id:N}";
        await using (var seed = fixture.CreateRuntimeContext())
        {
            seed.CanonicalIngredients.Add(CreateCanonical(id, key));
            await seed.SaveChangesAsync();
        }

        await using (var context = fixture.CreateRuntimeContext())
        await using (var unitOfWork = new EfUnitOfWork(context, TimeProvider.System))
        {
            var row = await unitOfWork
                .GetTable<CanonicalIngredientRow>()
                .SingleAsync(item => item.Id == id);
            row.Name = "Updated through tracked Unit of Work query";
            await unitOfWork.SaveChangesAsync();
        }

        await using var verify = fixture.CreateRuntimeContext();
        Assert.Equal(
            "Updated through tracked Unit of Work query",
            await verify
                .CanonicalIngredients.AsNoTracking()
                .Where(row => row.Id == id)
                .Select(row => row.Name)
                .SingleAsync()
        );
    }

    [Fact]
    public async Task Get_table_changes_flushed_inside_uncommitted_transaction_are_rolled_back()
    {
        var id = Guid.NewGuid();
        var key = $"uow-query-rollback.{id:N}";
        await using (var seed = fixture.CreateRuntimeContext())
        {
            seed.CanonicalIngredients.Add(CreateCanonical(id, key));
            await seed.SaveChangesAsync();
        }

        await using (var context = fixture.CreateRuntimeContext())
        await using (var unitOfWork = new EfUnitOfWork(context, TimeProvider.System))
        {
            var row = await unitOfWork
                .GetTable<CanonicalIngredientRow>()
                .SingleAsync(item => item.Id == id);
            row.Name = "Must roll back";
            var transaction = await unitOfWork.BeginTransactionAsync();
            await unitOfWork.SaveChangesAsync();
            await transaction.DisposeAsync();
        }

        await using var verify = fixture.CreateRuntimeContext();
        Assert.Equal(
            "Direct Unit of Work proof",
            await verify
                .CanonicalIngredients.AsNoTracking()
                .Where(row => row.Id == id)
                .Select(row => row.Name)
                .SingleAsync()
        );
    }

    [Fact]
    public async Task Direct_saves_without_transaction_commit_independently_and_can_repeat()
    {
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        await using var context = fixture.CreateRuntimeContext();
        await using var unitOfWork = new EfUnitOfWork(context, TimeProvider.System);

        context.CanonicalIngredients.Add(CreateCanonical(firstId, $"direct-save.{firstId:N}"));
        await unitOfWork.SaveChangesAsync();
        context.CanonicalIngredients.Add(CreateCanonical(secondId, $"direct-save.{secondId:N}"));
        await unitOfWork.SaveChangesAsync();

        await using var verify = fixture.CreateRuntimeContext();
        Assert.Equal(
            2,
            await verify
                .CanonicalIngredients.AsNoTracking()
                .CountAsync(row => row.Id == firstId || row.Id == secondId)
        );
    }

    [Fact]
    public async Task Direct_explicit_transaction_hides_flush_until_final_commit_save()
    {
        var flushedId = Guid.NewGuid();
        var finalId = Guid.NewGuid();
        await using var context = fixture.CreateRuntimeContext();
        await using var unitOfWork = new EfUnitOfWork(context, TimeProvider.System);
        await using var transaction = await unitOfWork.BeginTransactionAsync();

        context.CanonicalIngredients.Add(
            CreateCanonical(flushedId, $"direct-transaction.{flushedId:N}")
        );
        await unitOfWork.SaveChangesAsync();
        await using (var independentRead = fixture.CreateRuntimeContext())
        {
            Assert.False(
                await independentRead
                    .CanonicalIngredients.AsNoTracking()
                    .AnyAsync(row => row.Id == flushedId)
            );
        }

        context.CanonicalIngredients.Add(
            CreateCanonical(finalId, $"direct-transaction.{finalId:N}")
        );
        await transaction.CommitAsync();

        await using var verify = fixture.CreateRuntimeContext();
        Assert.Equal(
            2,
            await verify
                .CanonicalIngredients.AsNoTracking()
                .CountAsync(row => row.Id == flushedId || row.Id == finalId)
        );
    }

    [Fact]
    public async Task Direct_uncommitted_transaction_disposal_rolls_back_flushed_rows()
    {
        var id = Guid.NewGuid();
        await using var context = fixture.CreateRuntimeContext();
        await using var unitOfWork = new EfUnitOfWork(context, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();
        context.CanonicalIngredients.Add(CreateCanonical(id, $"direct-rollback.{id:N}"));
        await unitOfWork.SaveChangesAsync();

        await transaction.DisposeAsync();

        await using var verify = fixture.CreateRuntimeContext();
        Assert.False(
            await verify.CanonicalIngredients.AsNoTracking().AnyAsync(row => row.Id == id)
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.SaveChangesAsync());
    }

    [Fact]
    public async Task Disposing_di_scope_with_forgotten_transaction_rolls_back_flushed_rows()
    {
        var id = Guid.NewGuid();
        var key = $"di-scope-rollback.{id:N}";
        var services = new ServiceCollection();
        services.AddDbContext<BrewBotDbContext>(options =>
            options.UseNpgsql(fixture.Lease.RuntimeDataSource)
        );
        services.AddScoped<EfUnitOfWorkSession>(provider => new EfUnitOfWorkSession(
            provider.GetRequiredService<BrewBotDbContext>()
        ));
        services.AddScoped<IUnitOfWork>(provider => new EfUnitOfWork(
            provider.GetRequiredService<EfUnitOfWorkSession>(),
            TimeProvider.System
        ));
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using (var scope = provider.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            _ = await unitOfWork.BeginTransactionAsync();
            context.CanonicalIngredients.Add(CreateCanonical(id, key));
            await unitOfWork.SaveChangesAsync();
        }

        await using var verify = fixture.CreateRuntimeContext();
        Assert.False(
            await verify.CanonicalIngredients.AsNoTracking().AnyAsync(row => row.Id == id)
        );
    }

    [Fact]
    public async Task Two_scoped_consumers_share_one_uow_and_persist_both_changes_with_one_final_save()
    {
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        var firstKey = $"shared-scope.{firstId:N}";
        var secondKey = $"shared-scope.{secondId:N}";
        var services = new ServiceCollection();
        services.AddDbContext<BrewBotDbContext>(options =>
            options.UseNpgsql(fixture.Lease.RuntimeDataSource)
        );
        services.AddScoped<EfUnitOfWorkSession>(provider => new EfUnitOfWorkSession(
            provider.GetRequiredService<BrewBotDbContext>()
        ));
        services.AddScoped<IUnitOfWork>(provider => new EfUnitOfWork(
            provider.GetRequiredService<EfUnitOfWorkSession>(),
            TimeProvider.System
        ));
        services.AddScoped<FirstScopedConsumer>();
        services.AddScoped<SecondScopedConsumer>();
        await using var provider = services.BuildServiceProvider(validateScopes: true);

        await using (var scope = provider.CreateAsyncScope())
        {
            var first = scope.ServiceProvider.GetRequiredService<FirstScopedConsumer>();
            var second = scope.ServiceProvider.GetRequiredService<SecondScopedConsumer>();
            Assert.Same(first.UnitOfWork, second.UnitOfWork);
            Assert.Same(first.Context, second.Context);

            first.Stage(firstId, firstKey);
            second.Stage(secondId, secondKey);

            await using (var independentRead = fixture.CreateRuntimeContext())
            {
                Assert.False(
                    await independentRead
                        .CanonicalIngredients.AsNoTracking()
                        .AnyAsync(row => row.Id == firstId || row.Id == secondId)
                );
            }

            await first.UnitOfWork.SaveChangesAsync();
        }

        await using var verify = fixture.CreateRuntimeContext();
        var stored = await verify
            .CanonicalIngredients.AsNoTracking()
            .Where(row => row.Id == firstId || row.Id == secondId)
            .Select(row => row.CanonicalKey)
            .ToArrayAsync();
        Assert.Equal(2, stored.Length);
        Assert.Contains(firstKey, stored);
        Assert.Contains(secondKey, stored);
    }

    [Fact]
    public async Task Direct_caught_postgres_save_failure_cannot_be_committed()
    {
        var graph = CreateInventoryGraph();
        await SeedInventoryGraphAsync(fixture, graph);
        await using var context = fixture.CreateRuntimeContext();
        await using var unitOfWork = new EfUnitOfWork(context, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();
        var item = await context.InventoryItems.SingleAsync(row => row.Id == graph.Item.Id);
        item.CurrentAmount = -1m;

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() =>
            unitOfWork.SaveChangesAsync()
        );
        Assert.Equal("23514", FindPostgresException(failure).SqlState);
        await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.CommitAsync());

        await using var verify = fixture.CreateRuntimeContext();
        Assert.Equal(
            4_900m,
            (
                await verify
                    .InventoryItems.AsNoTracking()
                    .SingleAsync(row => row.Id == graph.Item.Id)
            ).CurrentAmount
        );
    }

    [Fact]
    public async Task Caught_server_query_failure_after_flush_cannot_report_successful_commit()
    {
        var graph = CreateInventoryGraph();
        await SeedInventoryGraphAsync(fixture, graph);

        var txInterceptor = new CountingTransactionInterceptor();
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(fixture.Lease.RuntimeDataSource)
            .AddInterceptors(txInterceptor)
            .Options;

        await using var context = new BrewBotDbContext(options);
        await using var unitOfWork = new EfUnitOfWork(context, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();
        var item = await context.InventoryItems.SingleAsync(row => row.Id == graph.Item.Id);
        item.CurrentAmount = 4_000m;
        await unitOfWork.SaveChangesAsync();

        Assert.False(context.ChangeTracker.HasChanges());

        decimal denominator = 0m;
        var failure = await Assert.ThrowsAsync<PostgresException>(() =>
            context
                .InventoryItems.Where(row => row.Id == graph.Item.Id)
                .Select(row => row.CurrentAmount / denominator)
                .ToListAsync()
        );
        Assert.Equal("22012", failure.SqlState);

        await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.CommitAsync());
        Assert.Equal(0, txInterceptor.CommittingCalls);
        Assert.Equal(0, txInterceptor.CommittedCalls);

        await transaction.DisposeAsync();
        Assert.True(txInterceptor.RollbackCalls >= 1);

        await using var verify = fixture.CreateRuntimeContext();
        Assert.Equal(
            4_900m,
            (
                await verify
                    .InventoryItems.AsNoTracking()
                    .SingleAsync(row => row.Id == graph.Item.Id)
            ).CurrentAmount
        );
    }

    [Fact]
    public async Task Query_fault_is_isolated_between_scopes()
    {
        var graph = CreateInventoryGraph();
        await SeedInventoryGraphAsync(fixture, graph);

        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();

        await using (var contextA = fixture.CreateRuntimeContext())
        await using (var uowA = new EfUnitOfWork(contextA, TimeProvider.System))
        {
            var txA = await uowA.BeginTransactionAsync();
            contextA.CanonicalIngredients.Add(CreateCanonical(firstId, $"scope-a.{firstId:N}"));
            await uowA.SaveChangesAsync();

            decimal denominator = 0m;
            var failure = await Assert.ThrowsAsync<PostgresException>(() =>
                contextA
                    .InventoryItems.Where(row => row.Id == graph.Item.Id)
                    .Select(row => row.CurrentAmount / denominator)
                    .ToListAsync()
            );
            Assert.Equal("22012", failure.SqlState);

            Assert.Throws<InvalidOperationException>(() => uowA.GetTable<CanonicalIngredientRow>());
            await Assert.ThrowsAsync<InvalidOperationException>(() => uowA.SaveChangesAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => txA.CommitAsync());

            await txA.DisposeAsync();
        }

        await using (var contextB = fixture.CreateRuntimeContext())
        await using (var uowB = new EfUnitOfWork(contextB, TimeProvider.System))
        {
            var txB = await uowB.BeginTransactionAsync();
            contextB.CanonicalIngredients.Add(CreateCanonical(secondId, $"scope-b.{secondId:N}"));
            await uowB.SaveChangesAsync();
            await txB.CommitAsync();
            await txB.DisposeAsync();
        }

        await using var verify = fixture.CreateRuntimeContext();
        Assert.False(
            await verify.CanonicalIngredients.AsNoTracking().AnyAsync(row => row.Id == firstId)
        );
        Assert.True(
            await verify.CanonicalIngredients.AsNoTracking().AnyAsync(row => row.Id == secondId)
        );
    }

    [Fact]
    public async Task Disposing_active_handle_after_observed_query_fault_rolls_back_without_masking_failure()
    {
        var graph = CreateInventoryGraph();
        await SeedInventoryGraphAsync(fixture, graph);
        await using var context = fixture.CreateRuntimeContext();
        await using var unitOfWork = new EfUnitOfWork(context, TimeProvider.System);

        IUnitOfWorkTransaction? transaction = null;
        PostgresException? expectedException = null;
        var emergingException = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using (transaction = await unitOfWork.BeginTransactionAsync())
            {
                var item = await context.InventoryItems.SingleAsync(row => row.Id == graph.Item.Id);
                item.CurrentAmount = 4_000m;
                await unitOfWork.SaveChangesAsync();

                decimal denominator = 0m;
                var queryTask = context
                    .InventoryItems.Where(row => row.Id == graph.Item.Id)
                    .Select(row => row.CurrentAmount / denominator)
                    .ToListAsync();

                try
                {
                    await queryTask;
                }
                catch (PostgresException ex)
                {
                    expectedException = ex;
                    ExceptionDispatchInfo.Capture(ex).Throw();
                }
            }
        });

        Assert.NotNull(expectedException);
        Assert.Same(expectedException, emergingException);
        Assert.Equal("22012", emergingException.SqlState);

        // Repeat disposal is idempotent
        Assert.NotNull(transaction);
        await transaction.DisposeAsync();

        await using var verify = fixture.CreateRuntimeContext();
        var currentAmount = await verify
            .InventoryItems.AsNoTracking()
            .Where(row => row.Id == graph.Item.Id)
            .Select(row => row.CurrentAmount)
            .SingleAsync();
        Assert.Equal(4_900m, currentAmount);
    }

    [Fact]
    public async Task Synchronous_database_query_failure_faults_the_same_unit_of_work()
    {
        var graph = CreateInventoryGraph();
        await SeedInventoryGraphAsync(fixture, graph);

        var txInterceptor = new CountingTransactionInterceptor();
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(fixture.Lease.RuntimeDataSource)
            .AddInterceptors(txInterceptor)
            .Options;

        await using var context = new BrewBotDbContext(options);
        await using var unitOfWork = new EfUnitOfWork(context, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();
        var item = await context.InventoryItems.SingleAsync(row => row.Id == graph.Item.Id);
        item.CurrentAmount = 4_000m;
        await unitOfWork.SaveChangesAsync();

        Assert.False(context.ChangeTracker.HasChanges());

        decimal denominator = 0m;
        var failure = Assert.Throws<PostgresException>(() =>
            context
                .InventoryItems.Where(row => row.Id == graph.Item.Id)
                .Select(row => row.CurrentAmount / denominator)
                .ToList()
        );
        Assert.Equal("22012", failure.SqlState);

        await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.CommitAsync());
        Assert.Equal(0, txInterceptor.CommittingCalls);
        Assert.Equal(0, txInterceptor.CommittedCalls);

        await transaction.DisposeAsync();
        Assert.True(txInterceptor.RollbackCalls >= 1);

        await using var verify = fixture.CreateRuntimeContext();
        var currentAmount = await verify
            .InventoryItems.AsNoTracking()
            .Where(row => row.Id == graph.Item.Id)
            .Select(row => row.CurrentAmount)
            .SingleAsync();
        Assert.Equal(4_900m, currentAmount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Late_reader_database_failure_faults_the_same_unit_of_work(bool isAsync)
    {
        var graph = CreateInventoryGraph();
        await SeedInventoryGraphAsync(fixture, graph);

        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        await using (var seed = fixture.CreateRuntimeContext())
        {
            seed.CanonicalIngredients.AddRange(
                CreateCanonical(id1, $"late-db-1.{id1:N}"),
                CreateCanonical(id2, $"late-db-2.{id2:N}")
            );
            await seed.SaveChangesAsync();
        }

        var expectedFailure = new NpgsqlException("injected late reader database failure");
        var lateInterceptor = new LateReaderFailureInterceptor(
            expectedFailure,
            targetTag: "late-db-query"
        );
        var txInterceptor = new CountingTransactionInterceptor();

        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(fixture.Lease.RuntimeDataSource)
            .AddInterceptors(lateInterceptor, txInterceptor)
            .Options;

        await using var context = new BrewBotDbContext(options);
        await using var unitOfWork = new EfUnitOfWork(context, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();
        var item = await context.InventoryItems.SingleAsync(row => row.Id == graph.Item.Id);
        item.CurrentAmount = 4_000m;
        await unitOfWork.SaveChangesAsync();

        var query = context
            .CanonicalIngredients.TagWith("late-db-query")
            .Where(row => row.Id == id1 || row.Id == id2)
            .OrderBy(row => row.CanonicalKey)
            .Select(row => row.CanonicalKey);

        if (isAsync)
        {
            var actual = await Assert.ThrowsAsync<NpgsqlException>(() => query.ToListAsync());
            Assert.Same(expectedFailure, actual);
        }
        else
        {
            var actual = Assert.Throws<NpgsqlException>(() => query.ToList());
            Assert.Same(expectedFailure, actual);
        }

        Assert.True(lateInterceptor.FirstRowReadCount >= 1);
        Assert.True(lateInterceptor.InjectedCount >= 1);
        if (isAsync)
        {
            Assert.True(lateInterceptor.InjectedAsync);
        }
        else
        {
            Assert.True(lateInterceptor.InjectedSync);
        }

        Assert.True(context.QueryFaultState.IsFaulted);
        Assert.Same(expectedFailure, context.QueryFaultState.FirstFailure);

        await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.CommitAsync());
        Assert.Equal(0, txInterceptor.CommittingCalls);
        Assert.Equal(0, txInterceptor.CommittedCalls);

        await transaction.DisposeAsync();
        Assert.True(txInterceptor.RollbackCalls >= 1);

        await using var verify = fixture.CreateRuntimeContext();
        var currentAmount = await verify
            .InventoryItems.AsNoTracking()
            .Where(row => row.Id == graph.Item.Id)
            .Select(row => row.CurrentAmount)
            .SingleAsync();
        Assert.Equal(4_900m, currentAmount);
    }

    [Fact]
    public async Task Database_command_cancellation_faults_the_same_unit_of_work()
    {
        var graph = CreateInventoryGraph();
        await SeedInventoryGraphAsync(fixture, graph);

        var txInterceptor = new CountingTransactionInterceptor();
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(fixture.Lease.RuntimeDataSource)
            .AddInterceptors(txInterceptor)
            .Options;

        await using var context = new BrewBotDbContext(options);
        await using var unitOfWork = new EfUnitOfWork(context, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();
        var item = await context.InventoryItems.SingleAsync(row => row.Id == graph.Item.Id);
        item.CurrentAmount = 4_000m;
        await unitOfWork.SaveChangesAsync();

        var backendPid = await ReadBackendPidAsync(context, CancellationToken.None);

        using var cts = new CancellationTokenSource();
        var sleepQueryTask = context
            .Database.SqlQueryRaw<int>("SELECT 1 FROM pg_sleep(10)")
            .ToListAsync(cts.Token);

        Exception? observationFailure = null;
        Exception? queryException = null;
        try
        {
            var observedTargetState = false;
            await using (var observer = await fixture.Lease.RuntimeDataSource.OpenConnectionAsync())
            {
                var timer = Stopwatch.StartNew();
                while (timer.Elapsed < TimeSpan.FromSeconds(10))
                {
                    await using var checkCmd = new NpgsqlCommand(
                        "SELECT wait_event, state FROM pg_stat_activity WHERE pid = @pid AND datname = @datname",
                        observer
                    );
                    checkCmd.Parameters.AddWithValue("pid", backendPid);
                    checkCmd.Parameters.AddWithValue("datname", fixture.Lease.DatabaseName);
                    await using var reader = await checkCmd.ExecuteReaderAsync();
                    if (await reader.ReadAsync())
                    {
                        var waitEvent = reader.IsDBNull(0) ? null : reader.GetString(0);
                        var state = reader.IsDBNull(1) ? null : reader.GetString(1);
                        if (
                            string.Equals(waitEvent, "PgSleep", StringComparison.OrdinalIgnoreCase)
                            && string.Equals(state, "active", StringComparison.OrdinalIgnoreCase)
                        )
                        {
                            observedTargetState = true;
                            break;
                        }
                    }

                    await Task.Delay(50);
                }
            }

            try
            {
                Assert.True(
                    observedTargetState,
                    "Backend was not observed in active state and PgSleep before cancellation."
                );
            }
            catch (Exception ex)
            {
                observationFailure = ex;
            }

            cts.Cancel();
            try
            {
                await sleepQueryTask;
            }
            catch (Exception ex)
            {
                queryException = ex;
            }
        }
        finally
        {
            if (!sleepQueryTask.IsCompleted)
            {
                cts.Cancel();
            }

            try
            {
                await sleepQueryTask;
            }
            catch (Exception ex)
            {
                queryException ??= ex;
            }
        }

        if (observationFailure != null)
        {
            ExceptionDispatchInfo.Capture(observationFailure).Throw();
        }

        Assert.NotNull(queryException);
        var isCancellation =
            queryException is OperationCanceledException
            || (queryException is PostgresException pe && pe.SqlState == "57014")
            || (
                queryException.InnerException is PostgresException innerPe
                && innerPe.SqlState == "57014"
            );
        Assert.True(
            isCancellation,
            $"Expected cancellation, got: {queryException.GetType().Name}: {queryException.Message}"
        );

        // Assert UoW IsFaulted BEFORE the probe
        Assert.True(context.QueryFaultState.IsFaulted);

        // Prove server cancellation via 57014 in exception chain or bounded SELECT 1 on same connection asserting 25P02
        var postgresError = FindPostgresExceptionOrNull(queryException);
        var has57014 = postgresError?.SqlState == "57014";

        var has25P02 = false;
        try
        {
            await using var probeCmd = context.Database.GetDbConnection().CreateCommand();
            probeCmd.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
            probeCmd.CommandText = "SELECT 1";
            probeCmd.CommandTimeout = 5;
            await probeCmd.ExecuteScalarAsync();
        }
        catch (PostgresException probeEx) when (probeEx.SqlState == "25P02")
        {
            has25P02 = true;
        }

        Assert.True(
            has57014 || has25P02,
            "Server cancellation was not proven: neither 57014 in caught exception chain nor 25P02 on subsequent connection command was observed."
        );
        output.WriteLine(
            $"Owned backend {backendPid}: active/PgSleep observed; SQLSTATE57014={has57014}; SQLSTATE25P02={has25P02}."
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.CommitAsync());
        Assert.Equal(0, txInterceptor.CommittingCalls);
        Assert.Equal(0, txInterceptor.CommittedCalls);

        await transaction.DisposeAsync();
        Assert.True(txInterceptor.RollbackCalls >= 1);

        await using var verify = fixture.CreateRuntimeContext();
        var currentAmount = await verify
            .InventoryItems.AsNoTracking()
            .Where(row => row.Id == graph.Item.Id)
            .Select(row => row.CurrentAmount)
            .SingleAsync();
        Assert.Equal(4_900m, currentAmount);
    }

    [Fact]
    public async Task Pre_cancelled_query_does_not_fault_active_transaction()
    {
        var graph = CreateInventoryGraph();
        await SeedInventoryGraphAsync(fixture, graph);

        var txInterceptor = new CountingTransactionInterceptor();
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(fixture.Lease.RuntimeDataSource)
            .AddInterceptors(txInterceptor)
            .Options;

        await using var context = new BrewBotDbContext(options);
        await using var unitOfWork = new EfUnitOfWork(context, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();

        // Prior successful read
        var item = await context.InventoryItems.SingleAsync(row => row.Id == graph.Item.Id);
        item.CurrentAmount = 4_000m;
        await unitOfWork.SaveChangesAsync();

        // Pre-cancelled query
        using var preCancelledCts = new CancellationTokenSource();
        preCancelledCts.Cancel();

        var oce = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            context
                .InventoryItems.Where(row => row.Id == graph.Item.Id)
                .Select(row => row.CurrentAmount)
                .ToListAsync(preCancelledCts.Token)
        );
        Assert.NotNull(oce);

        Assert.False(context.QueryFaultState.IsFaulted);

        // Commit with fresh token
        await transaction.CommitAsync(CancellationToken.None);
        Assert.Equal(1, txInterceptor.CommittingCalls);
        Assert.Equal(1, txInterceptor.CommittedCalls);

        await using var verify = fixture.CreateRuntimeContext();
        var currentAmount = await verify
            .InventoryItems.AsNoTracking()
            .Where(row => row.Id == graph.Item.Id)
            .Select(row => row.CurrentAmount)
            .SingleAsync();
        Assert.Equal(4_000m, currentAmount);
    }

    public enum ClientQueryErrorMode
    {
        UntranslatablePredicate,
        SingleCardinality,
        ClientProjection,
    }

    [Theory]
    [InlineData(ClientQueryErrorMode.UntranslatablePredicate)]
    [InlineData(ClientQueryErrorMode.SingleCardinality)]
    [InlineData(ClientQueryErrorMode.ClientProjection)]
    public async Task Client_query_error_does_not_claim_server_transaction_abort(
        ClientQueryErrorMode mode
    )
    {
        var graph = CreateInventoryGraph();
        await SeedInventoryGraphAsync(fixture, graph);

        var cmdInterceptor = new CountingCommandInterceptor();
        var txInterceptor = new CountingTransactionInterceptor();
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(fixture.Lease.RuntimeDataSource)
            .AddInterceptors(cmdInterceptor, txInterceptor)
            .Options;

        await using var context = new BrewBotDbContext(options);
        await using var unitOfWork = new EfUnitOfWork(context, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();
        var item = await context.InventoryItems.SingleAsync(row => row.Id == graph.Item.Id);
        item.CurrentAmount = 4_000m;
        await unitOfWork.SaveChangesAsync();

        var baselineReaderCalls = cmdInterceptor.ReaderExecutedCalls;

        switch (mode)
        {
            case ClientQueryErrorMode.UntranslatablePredicate:
                Assert.Throws<InvalidOperationException>(() =>
                    context
                        .InventoryItems.Where(row => UntranslatablePredicate(row.Id))
                        .Select(row => row.CurrentAmount)
                        .ToList()
                );
                Assert.Equal(baselineReaderCalls, cmdInterceptor.ReaderExecutedCalls);
                break;

            case ClientQueryErrorMode.SingleCardinality:
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    context
                        .InventoryItems.Where(row => row.Id == Guid.NewGuid())
                        .Select(row => row.CurrentAmount)
                        .SingleAsync()
                );
                Assert.True(cmdInterceptor.ReaderExecutedCalls > baselineReaderCalls);
                break;

            case ClientQueryErrorMode.ClientProjection:
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    context
                        .InventoryItems.Where(row => row.Id == graph.Item.Id)
                        .Select(row => ThrowingProjection(row.CurrentAmount))
                        .ToListAsync()
                );
                Assert.True(cmdInterceptor.ReaderExecutedCalls > baselineReaderCalls);
                break;
        }

        Assert.False(context.QueryFaultState.IsFaulted);

        await transaction.CommitAsync(CancellationToken.None);
        Assert.Equal(1, txInterceptor.CommittingCalls);
        Assert.Equal(1, txInterceptor.CommittedCalls);

        await using var verify = fixture.CreateRuntimeContext();
        var currentAmount = await verify
            .InventoryItems.AsNoTracking()
            .Where(row => row.Id == graph.Item.Id)
            .Select(row => row.CurrentAmount)
            .SingleAsync();
        Assert.Equal(4_000m, currentAmount);
    }

    private static bool UntranslatablePredicate(Guid id) => true;

    private static decimal ThrowingProjection(decimal value) =>
        throw new InvalidOperationException("client projection fault");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Late_reader_cancellation_faults_the_same_unit_of_work(bool isAsync)
    {
        var graph = CreateInventoryGraph();
        await SeedInventoryGraphAsync(fixture, graph);

        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        await using (var seed = fixture.CreateRuntimeContext())
        {
            seed.CanonicalIngredients.AddRange(
                CreateCanonical(id1, $"late-cancel-1.{id1:N}"),
                CreateCanonical(id2, $"late-cancel-2.{id2:N}")
            );
            await seed.SaveChangesAsync();
        }

        using var expectedCts = new CancellationTokenSource();
        var expectedOce = new OperationCanceledException(
            "injected late reader cancellation",
            expectedCts.Token
        );
        var lateInterceptor = new LateReaderFailureInterceptor(
            expectedOce,
            targetTag: "late-cancel-query"
        );
        var txInterceptor = new CountingTransactionInterceptor();

        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(fixture.Lease.RuntimeDataSource)
            .AddInterceptors(lateInterceptor, txInterceptor)
            .Options;

        await using var context = new BrewBotDbContext(options);
        await using var unitOfWork = new EfUnitOfWork(context, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();
        var item = await context.InventoryItems.SingleAsync(row => row.Id == graph.Item.Id);
        item.CurrentAmount = 4_000m;
        await unitOfWork.SaveChangesAsync();

        var query = context
            .CanonicalIngredients.TagWith("late-cancel-query")
            .Where(row => row.Id == id1 || row.Id == id2)
            .OrderBy(row => row.CanonicalKey)
            .Select(row => row.CanonicalKey);

        if (isAsync)
        {
            var actual = await Assert.ThrowsAsync<OperationCanceledException>(() =>
                query.ToListAsync()
            );
            Assert.Same(expectedOce, actual);
        }
        else
        {
            var actual = Assert.Throws<OperationCanceledException>(() => query.ToList());
            Assert.Same(expectedOce, actual);
        }

        Assert.True(lateInterceptor.FirstRowReadCount >= 1);
        Assert.True(lateInterceptor.InjectedCount >= 1);
        if (isAsync)
        {
            Assert.True(lateInterceptor.InjectedAsync);
        }
        else
        {
            Assert.True(lateInterceptor.InjectedSync);
        }

        Assert.True(context.QueryFaultState.IsFaulted);

        await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.CommitAsync());
        Assert.Equal(0, txInterceptor.CommittingCalls);
        Assert.Equal(0, txInterceptor.CommittedCalls);

        await transaction.DisposeAsync();
        Assert.True(txInterceptor.RollbackCalls >= 1);

        await using var verify = fixture.CreateRuntimeContext();
        var currentAmount = await verify
            .InventoryItems.AsNoTracking()
            .Where(row => row.Id == graph.Item.Id)
            .Select(row => row.CurrentAmount)
            .SingleAsync();
        Assert.Equal(4_900m, currentAmount);
    }

    [Fact]
    public async Task Intermediate_flush_is_invisible_to_an_independent_runtime_connection_until_commit()
    {
        var graph = CreateInventoryGraph();
        var flushed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowCommit = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using var cancellation = new CancellationTokenSource();
        await using var context = fixture.CreateRuntimeContext();
        var workers = new PostgresWorkerGroup();

        await workers.RunAsync(async () =>
        {
            var writeTask = new EfUnitOfWork(context, TimeProvider.System).ExecuteAsync(
                async (scope, token) =>
                {
                    context.AppUsers.Add(graph.User);
                    context.Set<DomainOperationRow>().Add(graph.Operation);
                    context.Set<RecipeRow>().Add(graph.PlanGraph.Recipe);
                    context.Set<RecipeVersionRow>().Add(graph.PlanGraph.RecipeVersion);
                    context.Set<CanonicalIngredientRow>().Add(graph.Canonical);
                    context.BrewPlans.Add(graph.Plan);
                    await scope.FlushAsync(token);
                    graph.PlanGraph.Revision.BrewPlan = graph.Plan;
                    context.Set<BrewPlanRevisionRow>().Add(graph.PlanGraph.Revision);
                    await scope.FlushAsync(token);
                    context.Set<InventoryItemRow>().Add(graph.Item);
                    await scope.FlushAsync(token);
                    flushed.SetResult();
                    await allowCommit.Task.WaitAsync(token);
                    return graph.Item.Id;
                },
                cancellation.Token
            );
            workers.Track(writeTask, cancellation, () => allowCommit.TrySetResult());

            await flushed.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await using var independentRead = fixture.CreateRuntimeContext();
            var beforeCommit = await independentRead
                .InventoryItems.AsNoTracking()
                .SingleOrDefaultAsync(row => row.Id == graph.Item.Id);
            Assert.Null(beforeCommit);

            allowCommit.SetResult();
            Assert.Equal(graph.Item.Id, await writeTask.WaitAsync(TimeSpan.FromSeconds(20)));
            workers.MarkObserved(writeTask);

            await using var committedRead = fixture.CreateRuntimeContext();
            Assert.Equal(
                graph.Item.Id,
                (
                    await committedRead
                        .InventoryItems.AsNoTracking()
                        .SingleAsync(row => row.Id == graph.Item.Id)
                ).Id
            );
        });
        Assert.True(workers.AllWorkersJoinedBeforeReturn);
    }

    [Fact]
    public async Task Callback_failure_after_successful_sql_flush_rolls_back_every_module_row()
    {
        var graph = CreateInventoryGraph();
        var failure = new InvalidOperationException("injected after SQL flush");
        await using var context = fixture.CreateRuntimeContext();

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new EfUnitOfWork(context, TimeProvider.System).ExecuteAsync<object?>(
                async (scope, token) =>
                {
                    await AddInventoryGraphThroughFlushAsync(context, scope, graph, token);
                    await AssertSqlRowVisibleInsideTransactionAsync(context, graph.Item.Id, token);
                    throw failure;
                }
            )
        );

        Assert.Same(failure, actual);
        await AssertGraphAbsentAsync(graph);
    }

    [Fact]
    public async Task Injected_failure_after_worker_sql_flush_is_primary_and_worker_joins_before_context_disposal()
    {
        var graph = CreateInventoryGraph();
        var injectedFailure = new InvalidOperationException("injected after worker SQL flush");
        var releaseFailure = new IOException(
            "injected cleanup release failure after opening the worker gate"
        );
        var flushed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowCommit = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using var cancellation = new CancellationTokenSource();
        await using var context = fixture.CreateRuntimeContext();
        var workers = new PostgresWorkerGroup();

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            workers.RunAsync(async () =>
            {
                var writeTask = new EfUnitOfWork(context, TimeProvider.System).ExecuteAsync(
                    async (scope, token) =>
                    {
                        await AddInventoryGraphThroughFlushAsync(context, scope, graph, token);
                        await AssertSqlRowVisibleInsideTransactionAsync(
                            context,
                            graph.Item.Id,
                            token
                        );
                        flushed.SetResult();
                        await allowCommit.Task.WaitAsync(token);
                        return graph.Item.Id;
                    },
                    cancellation.Token
                );
                workers.Track(
                    writeTask,
                    cancellation,
                    () =>
                    {
                        allowCommit.TrySetResult();
                        throw releaseFailure;
                    }
                );

                await flushed.Task.WaitAsync(TimeSpan.FromSeconds(10));
                throw injectedFailure;
            })
        );

        Assert.Same(injectedFailure, actual);
        var cleanupFailures = Assert.IsType<List<Exception>>(
            actual.Data[PostgresWorkerGroup.CleanupFailuresDataKey]
        );
        Assert.Collection(cleanupFailures, failure => Assert.Same(releaseFailure, failure));
        Assert.True(workers.AllWorkersJoinedBeforeReturn);
        Assert.Equal(1, workers.JoinedWorkerCount);
        await AssertGraphAbsentAsync(graph);
    }

    [Fact]
    public async Task Cancellation_after_successful_sql_flush_rolls_back_every_module_row()
    {
        var graph = CreateInventoryGraph();
        using var cancellation = new CancellationTokenSource();
        await using var context = fixture.CreateRuntimeContext();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new EfUnitOfWork(context, TimeProvider.System).ExecuteAsync<object?>(
                async (scope, token) =>
                {
                    await AddInventoryGraphThroughFlushAsync(context, scope, graph, token);
                    await AssertSqlRowVisibleInsideTransactionAsync(context, graph.Item.Id, token);
                    cancellation.Cancel();
                    token.ThrowIfCancellationRequested();
                    return 0;
                },
                cancellation.Token
            )
        );

        await AssertGraphAbsentAsync(graph);
    }

    [Fact]
    public async Task Failed_multi_row_stock_and_ledger_flush_leaves_every_affected_row_unchanged()
    {
        var graph = CreateInventoryGraph();
        await SeedInventoryGraphAsync(fixture, graph);
        const decimal initialAmount = 4_900m;
        const decimal attemptedAmount = 4_750m;
        var attemptedTransactionId = Guid.NewGuid();
        var failure = new InvalidOperationException("injected after stock and ledger SQL flush");

        await using var context = fixture.CreateRuntimeContext();
        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new EfUnitOfWork(context, TimeProvider.System).ExecuteAsync<object?>(
                async (scope, token) =>
                {
                    var item = await context.InventoryItems.SingleAsync(
                        row => row.Id == graph.Item.Id,
                        token
                    );
                    item.CurrentAmount = attemptedAmount;
                    context
                        .Set<InventoryTransactionRow>()
                        .Add(
                            new InventoryTransactionRow
                            {
                                Id = attemptedTransactionId,
                                UserId = graph.User.Id,
                                InventoryItemId = graph.Item.Id,
                                OperationId = graph.Operation.Id,
                                LineNumber = 8,
                                Kind = "BrewUsage",
                                AmountDelta = -150m,
                                OccurredAt = DateTimeOffset.UtcNow,
                                Reason = "Atomic rollback proof",
                                CreatedAt = DateTimeOffset.UtcNow,
                            }
                        );
                    await scope.FlushAsync(token);
                    await AssertStockAndLedgerInsideTransactionAsync(
                        context,
                        graph.Item.Id,
                        attemptedTransactionId,
                        attemptedAmount,
                        token
                    );
                    throw failure;
                }
            )
        );

        Assert.Same(failure, actual);
        await using var verify = fixture.CreateRuntimeContext();
        var storedItem = await verify
            .InventoryItems.AsNoTracking()
            .SingleAsync(row => row.Id == graph.Item.Id);
        var transactions = await verify
            .Set<InventoryTransactionRow>()
            .AsNoTracking()
            .Where(row => row.InventoryItemId == graph.Item.Id)
            .ToListAsync();
        Assert.Equal(initialAmount, storedItem.CurrentAmount);
        Assert.DoesNotContain(transactions, row => row.Id == attemptedTransactionId);
        Assert.Single(transactions, row => row.Id == graph.Transaction.Id);
    }

    [Fact]
    public async Task Successful_stock_and_ledger_updates_commit_together_and_are_visible_from_fresh_contexts()
    {
        var graph = CreateInventoryGraph();
        await SeedInventoryGraphAsync(fixture, graph);
        var transactionId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await using var context = fixture.CreateRuntimeContext();
        await new EfUnitOfWork(context, TimeProvider.System).ExecuteAsync(
            async (scope, token) =>
            {
                var item = await context.InventoryItems.SingleAsync(
                    row => row.Id == graph.Item.Id,
                    token
                );
                item.CurrentAmount -= 150m;
                context
                    .Set<InventoryTransactionRow>()
                    .Add(
                        new InventoryTransactionRow
                        {
                            Id = transactionId,
                            UserId = graph.User.Id,
                            InventoryItemId = graph.Item.Id,
                            OperationId = graph.Operation.Id,
                            LineNumber = 8,
                            Kind = "BrewUsage",
                            AmountDelta = -150m,
                            OccurredAt = now,
                            Reason = "Atomic stock and ledger commit proof",
                            CreatedAt = now,
                        }
                    );
                await scope.FlushAsync(token);
                await AssertStockAndLedgerInsideTransactionAsync(
                    context,
                    graph.Item.Id,
                    transactionId,
                    4_750m,
                    token
                );
                return 0;
            }
        );

        await using var verify = fixture.CreateRuntimeContext();
        var stored = await verify
            .InventoryItems.AsNoTracking()
            .SingleAsync(row => row.Id == graph.Item.Id);
        var ledger = await verify
            .Set<InventoryTransactionRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == transactionId);
        Assert.Equal(4_750m, stored.CurrentAmount);
        Assert.Equal(-150m, ledger.AmountDelta);
    }

    [Fact]
    public async Task Caught_sql_flush_failure_poisons_scope_and_preserves_the_original_database_failure()
    {
        var graph = CreateInventoryGraph();
        await SeedInventoryGraphAsync(fixture, graph);
        await using var context = fixture.CreateRuntimeContext();
        var failure = await Assert.ThrowsAsync<DbUpdateException>(() =>
            new EfUnitOfWork(context, TimeProvider.System).ExecuteAsync(
                async (scope, token) =>
                {
                    var item = await context.InventoryItems.SingleAsync(
                        row => row.Id == graph.Item.Id,
                        token
                    );
                    item.CurrentAmount = -1m;
                    var firstFlushFailure = await Assert.ThrowsAsync<DbUpdateException>(() =>
                        scope.FlushAsync(token)
                    );
                    Assert.Equal("23514", FindPostgresException(firstFlushFailure).SqlState);
                    await Assert.ThrowsAsync<InvalidOperationException>(() =>
                        scope.FlushAsync(token)
                    );
                    return 0;
                }
            )
        );

        Assert.Equal(
            "ck_inventory_item_value_current_amount",
            FindPostgresException(failure).ConstraintName
        );
        await using var verify = fixture.CreateRuntimeContext();
        Assert.Equal(
            4_900m,
            (
                await verify
                    .InventoryItems.AsNoTracking()
                    .SingleAsync(row => row.Id == graph.Item.Id)
            ).CurrentAmount
        );
    }

    [Fact]
    public async Task Real_rollback_and_disposal_faults_do_not_mask_the_flushed_callback_failure()
    {
        var graph = CreateInventoryGraph();
        var callbackFailure = new InvalidOperationException(
            "primary callback failure after SQL flush"
        );
        await using var context = fixture.CreateRuntimeContext();
        var unitOfWork = new EfUnitOfWork(
            new CleanupFaultSession(new EfUnitOfWorkSession(context)),
            TimeProvider.System
        );

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            unitOfWork.ExecuteAsync<object?>(
                async (scope, token) =>
                {
                    await AddInventoryGraphThroughFlushAsync(context, scope, graph, token);
                    await AssertSqlRowVisibleInsideTransactionAsync(context, graph.Item.Id, token);
                    throw callbackFailure;
                }
            )
        );

        Assert.Same(callbackFailure, actual);
        var cleanupFailures = Assert.IsType<List<Exception>>(
            actual.Data["PersistenceCleanupFailure"]
        );
        Assert.Equal(2, cleanupFailures.Count);
        Assert.All(cleanupFailures, cleanup => Assert.IsType<IOException>(cleanup));
        await AssertGraphAbsentAsync(graph);
    }

    [Fact]
    public async Task Real_rollback_and_disposal_faults_do_not_mask_a_postgres_flush_failure()
    {
        var graph = CreateInventoryGraph();
        await SeedInventoryGraphAsync(fixture, graph);
        await using var context = fixture.CreateRuntimeContext();
        var unitOfWork = new EfUnitOfWork(
            new CleanupFaultSession(new EfUnitOfWorkSession(context)),
            TimeProvider.System
        );

        var actual = await Assert.ThrowsAsync<DbUpdateException>(() =>
            unitOfWork.ExecuteAsync(
                async (scope, token) =>
                {
                    var item = await context.InventoryItems.SingleAsync(
                        row => row.Id == graph.Item.Id,
                        token
                    );
                    item.CurrentAmount = -1m;
                    await scope.FlushAsync(token);
                    return 0;
                }
            )
        );

        Assert.Equal(
            "ck_inventory_item_value_current_amount",
            FindPostgresException(actual).ConstraintName
        );
        var cleanupFailures = Assert.IsType<List<Exception>>(
            actual.Data["PersistenceCleanupFailure"]
        );
        Assert.Equal(2, cleanupFailures.Count);
        Assert.All(cleanupFailures, cleanup => Assert.IsType<IOException>(cleanup));
        await using var verify = fixture.CreateRuntimeContext();
        Assert.Equal(
            4_900m,
            (
                await verify
                    .InventoryItems.AsNoTracking()
                    .SingleAsync(row => row.Id == graph.Item.Id)
            ).CurrentAmount
        );
    }

    [Fact]
    public async Task Lost_commit_response_after_real_commit_is_unknown_and_does_not_compensate_or_retry()
    {
        var id = Guid.NewGuid();
        var key = $"task4.commit-response.{Guid.NewGuid():N}";
        await using var context = fixture.CreateRuntimeContext();
        await using var unitOfWork = new EfUnitOfWork(
            new CommitResponseLossSession(new EfUnitOfWorkSession(context)),
            TimeProvider.System
        );
        var transaction = await unitOfWork.BeginTransactionAsync();
        context.CanonicalIngredients.Add(CreateCanonical(id, key));

        var failure = await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            transaction.CommitAsync()
        );

        Assert.IsType<InvalidOperationException>(failure.InnerException);
        await using var verify = fixture.CreateRuntimeContext();
        var stored = await verify
            .CanonicalIngredients.AsNoTracking()
            .Where(row => row.Id == id)
            .ToListAsync();
        Assert.Single(stored);
        Assert.Equal(key, stored[0].CanonicalKey);
    }

    [Fact]
    public async Task Confirmed_real_commit_result_survives_session_disposal_failure()
    {
        var id = Guid.NewGuid();
        var key = $"task4.confirmed-commit.{Guid.NewGuid():N}";
        await using var context = fixture.CreateRuntimeContext();
        var unitOfWork = new EfUnitOfWork(
            new ConfirmedCommitDisposeFaultSession(new EfUnitOfWorkSession(context)),
            TimeProvider.System
        );

        var result = await unitOfWork.ExecuteAsync(
            async (_, _) =>
            {
                context.CanonicalIngredients.Add(
                    new CanonicalIngredientRow
                    {
                        Id = id,
                        CanonicalKey = key,
                        Kind = "Malt",
                        Name = "Confirmed commit disposal proof",
                        Aliases = [],
                        DefaultStockMode = "Tracked",
                    }
                );
                return await Task.FromResult(id);
            }
        );

        Assert.Equal(id, result);
        await using var verify = fixture.CreateRuntimeContext();
        Assert.Equal(
            key,
            await verify
                .CanonicalIngredients.AsNoTracking()
                .Where(row => row.Id == id)
                .Select(row => row.CanonicalKey)
                .SingleAsync()
        );
    }

    [Fact]
    public async Task Missing_plan_revision_is_rejected_at_commit_by_the_deferred_physical_foreign_key()
    {
        var graph = RecipePlanGraph.Create();
        var missingRevisionId = Guid.NewGuid();
        graph.Plan.CurrentRevisionId = missingRevisionId;
        await using var context = fixture.CreateRuntimeContext();

        var outcome = await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            new EfUnitOfWork(context, TimeProvider.System).ExecuteAsync(
                async (scope, token) =>
                {
                    context.AppUsers.Add(graph.User);
                    context.Set<DomainOperationRow>().Add(graph.Operation);
                    context.Set<RecipeRow>().Add(graph.Recipe);
                    context.Set<RecipeVersionRow>().Add(graph.RecipeVersion);
                    context.BrewPlans.Add(graph.Plan);
                    await scope.FlushAsync(token);
                    await using var check = new NpgsqlCommand(
                        "SELECT 1 FROM brew.brew_plan WHERE id = @id",
                        (NpgsqlConnection)context.Database.GetDbConnection(),
                        (NpgsqlTransaction?)context.Database.CurrentTransaction?.GetDbTransaction()
                    );
                    check.Parameters.AddWithValue("id", graph.Plan.Id);
                    Assert.Equal(1, await check.ExecuteScalarAsync(token));
                    return graph.Plan.Id;
                }
            )
        );

        var postgres = FindPostgresException(outcome);
        Assert.Equal("23503", postgres.SqlState);
        Assert.Equal("fk_brew_plan_user_id_id_current_revision_id", postgres.ConstraintName);
        await using var verify = fixture.CreateRuntimeContext();
        Assert.False(await verify.BrewPlans.AnyAsync(row => row.Id == graph.Plan.Id));
    }

    [Fact]
    public async Task Runtime_role_has_domain_dml_but_no_ddl_migration_or_privileged_role_capabilities()
    {
        await using var connection = await fixture.Lease.RuntimeDataSource.OpenConnectionAsync();
        await using (
            var command = new NpgsqlCommand(
                """
                SELECT current_user,
                       has_schema_privilege(current_user, 'brew', 'USAGE'),
                       has_schema_privilege(current_user, 'brew', 'CREATE'),
                       has_schema_privilege(current_user, 'public', 'CREATE'),
                       has_database_privilege(current_user, current_database(), 'CREATE'),
                       has_table_privilege(current_user, 'public."__EFMigrationsHistory"', 'SELECT'),
                       r.rolsuper, r.rolcreatedb, r.rolcreaterole,
                       EXISTS (SELECT 1 FROM pg_auth_members m WHERE m.member = r.oid),
                       has_table_privilege(current_user, 'brew.inventory_item', 'SELECT'),
                       has_table_privilege(current_user, 'brew.inventory_item', 'INSERT'),
                       has_table_privilege(current_user, 'brew.inventory_item', 'UPDATE'),
                       has_table_privilege(current_user, 'brew.inventory_item', 'DELETE')
                FROM pg_roles r WHERE r.rolname = current_user
                """,
                connection
            )
        )
        {
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(fixture.Lease.RoleName, reader.GetString(0));
            Assert.True(reader.GetBoolean(1));
            Assert.False(reader.GetBoolean(2));
            Assert.False(reader.GetBoolean(3));
            Assert.False(reader.GetBoolean(4));
            Assert.False(reader.GetBoolean(5));
            Assert.False(reader.GetBoolean(6));
            Assert.False(reader.GetBoolean(7));
            Assert.False(reader.GetBoolean(8));
            Assert.False(reader.GetBoolean(9));
            Assert.True(reader.GetBoolean(10));
            Assert.True(reader.GetBoolean(11));
            Assert.True(reader.GetBoolean(12));
            Assert.True(reader.GetBoolean(13));
        }

        await AssertPermissionDeniedAsync(
            connection,
            "CREATE TABLE brew.inventory_item (id integer)"
        );
        await AssertPermissionDeniedAsync(
            connection,
            "CREATE TABLE public.\"__EFMigrationsHistory\" (id integer)"
        );
        await AssertPermissionDeniedAsync(
            connection,
            "CREATE ROLE " + OwnedDatabaseLease.QuoteIdentifier(fixture.Lease.RoleName)
        );
        await AssertPermissionDeniedAsync(
            connection,
            "CREATE DATABASE " + OwnedDatabaseLease.QuoteIdentifier(fixture.Lease.DatabaseName)
        );
        await AssertPermissionDeniedAsync(
            connection,
            "SELECT * FROM public.\"__EFMigrationsHistory\""
        );
    }

    [Fact]
    public async Task Nested_reused_failed_and_completed_database_scopes_are_rejected()
    {
        await using var context = fixture.CreateRuntimeContext();
        var unitOfWork = new EfUnitOfWork(context, TimeProvider.System);
        IUnitOfWorkScope? savedScope = null;
        await unitOfWork.ExecuteAsync(
            async (scope, token) =>
            {
                savedScope = scope;
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    unitOfWork.ExecuteAsync((_, _) => Task.FromResult(0), token)
                );
                return 0;
            }
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() => savedScope!.FlushAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            unitOfWork.ExecuteAsync((_, _) => Task.FromResult(1))
        );

        await using var failedContext = fixture.CreateRuntimeContext();
        var failedUnitOfWork = new EfUnitOfWork(failedContext, TimeProvider.System);
        IUnitOfWorkScope? failedScope = null;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            failedUnitOfWork.ExecuteAsync<int>(
                (scope, _) =>
                {
                    failedScope = scope;
                    throw new InvalidOperationException("fail callback");
                }
            )
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() => failedScope!.FlushAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Runtime_row_lock_blocks_second_context_until_first_transaction_finishes(
        bool firstRollsBack
    )
    {
        await RunRowLockScenarioAsync(firstRollsBack, injectedFailure: null);
    }

    [Fact]
    public async Task Injected_failure_after_second_worker_is_blocked_is_primary_and_workers_join_before_context_disposal()
    {
        var injectedFailure = new InvalidOperationException(
            "injected after PostgreSQL reported the second backend blocked"
        );
        var workers = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RunRowLockScenarioAsync(firstRollsBack: false, injectedFailure)
        );

        Assert.Same(injectedFailure, workers);
    }

    [Fact]
    public async Task First_lock_startup_failure_is_preserved_and_worker_is_joined_before_context_disposal()
    {
        var startupFailure = new InvalidOperationException(
            "injected before first SELECT FOR UPDATE"
        );
        var lockStartup = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using var cancellation = new CancellationTokenSource();
        await using var context = fixture.CreateRuntimeContext();
        var workers = new PostgresWorkerGroup();
        Task<int>? firstTask = null;

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            workers.RunAsync(async () =>
            {
                firstTask = new EfUnitOfWork(context, TimeProvider.System).ExecuteAsync<int>(
                    (_, _) =>
                    {
                        lockStartup.TrySetException(startupFailure);
                        throw startupFailure;
                    },
                    cancellation.Token
                );
                workers.Track(firstTask, cancellation, static () => { });

                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    lockStartup.Task.WaitAsync(TimeSpan.FromSeconds(10))
                );
                var workerFailure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    firstTask
                );
                Assert.Same(startupFailure, workerFailure);
                workers.MarkObserved(firstTask);
                throw startupFailure;
            })
        );

        Assert.Same(startupFailure, actual);
        Assert.NotNull(firstTask);
        Assert.True(firstTask.IsCompleted);
        Assert.True(workers.AllWorkersJoinedBeforeReturn);
        Assert.Equal(1, workers.JoinedWorkerCount);
    }

    private async Task RunRowLockScenarioAsync(
        bool firstRollsBack,
        InvalidOperationException? injectedFailure
    )
    {
        var graph = CreateInventoryGraph();
        await SeedInventoryGraphAsync(fixture, graph);
        var firstLockAcquired = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var secondUpdateStarted = new TaskCompletionSource<int>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var finishFirst = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var firstFailure = new InvalidOperationException("release row lock by rollback");
        using var firstCancellation = new CancellationTokenSource();
        using var secondCancellation = new CancellationTokenSource();
        await using var firstContext = fixture.CreateRuntimeContext();
        await using var secondContext = fixture.CreateRuntimeContext();
        var workers = new PostgresWorkerGroup();
        Task<int>? firstTask = null;
        Task<int>? secondTask = null;

        if (injectedFailure is null)
        {
            await workers.RunAsync(RunScenarioBodyAsync);
            Assert.True(workers.AllWorkersJoinedBeforeReturn);
            Assert.Equal(2, workers.JoinedWorkerCount);
            return;
        }

        var primary = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            workers.RunAsync(RunScenarioBodyAsync)
        );
        Assert.Same(injectedFailure, primary);
        Assert.True(workers.AllWorkersJoinedBeforeReturn);
        Assert.Equal(2, workers.JoinedWorkerCount);
        await using var afterFailure = fixture.CreateRuntimeContext();
        Assert.Equal(
            4_900m,
            await afterFailure
                .InventoryItems.AsNoTracking()
                .Where(row => row.Id == graph.Item.Id)
                .Select(row => row.CurrentAmount)
                .SingleAsync()
        );

        ExceptionDispatchInfo.Capture(primary).Throw();

        async Task RunScenarioBodyAsync()
        {
            firstTask = StartFirstRowLockWorker();
            workers.Track(firstTask, firstCancellation, () => finishFirst.TrySetResult());
            await firstLockAcquired.Task.WaitAsync(TimeSpan.FromSeconds(10));

            secondTask = Task.Run(async () =>
                await new EfUnitOfWork(secondContext, TimeProvider.System).ExecuteAsync(
                    async (scope, token) =>
                    {
                        var backendPid = await ReadBackendPidAsync(secondContext, token);
                        secondUpdateStarted.SetResult(backendPid);
                        var item = await secondContext.InventoryItems.SingleAsync(
                            row => row.Id == graph.Item.Id,
                            token
                        );
                        item.CurrentAmount += 1m;
                        await scope.FlushAsync(token);
                        return 0;
                    },
                    secondCancellation.Token
                )
            );
            workers.Track(secondTask, secondCancellation, static () => { });

            var secondPid = await secondUpdateStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var firstPid = await ReadBackendPidAsync(firstContext, CancellationToken.None);
            await WaitUntilBlockedByAsync(
                fixture.Lease.RuntimeDataSource,
                firstPid,
                secondPid,
                TimeSpan.FromSeconds(10)
            );
            Assert.False(secondTask.IsCompleted);
            if (injectedFailure is not null)
            {
                throw injectedFailure;
            }

            finishFirst.SetResult();
            if (firstRollsBack)
            {
                var rollback = await Assert.ThrowsAsync<InvalidOperationException>(() => firstTask);
                Assert.Same(firstFailure, rollback);
            }
            else
            {
                await firstTask.WaitAsync(TimeSpan.FromSeconds(20));
            }
            workers.MarkObserved(firstTask);

            await secondTask.WaitAsync(TimeSpan.FromSeconds(20));
            workers.MarkObserved(secondTask);

            await using var verify = fixture.CreateRuntimeContext();
            var stored = await verify
                .InventoryItems.AsNoTracking()
                .SingleAsync(row => row.Id == graph.Item.Id);
            Assert.Equal(4_901m, stored.CurrentAmount);
        }

        Task<int> StartFirstRowLockWorker() =>
            new EfUnitOfWork(firstContext, TimeProvider.System).ExecuteAsync(
                async (_, token) =>
                {
                    var lockedItem = await firstContext
                        .InventoryItems.FromSqlInterpolated(
                            $"SELECT * FROM brew.inventory_item WHERE id = {graph.Item.Id} FOR UPDATE"
                        )
                        .SingleAsync(token);
                    Assert.Equal(graph.Item.Id, lockedItem.Id);
                    var isolation = await ReadTransactionIsolationAsync(firstContext, token);
                    output.WriteLine(
                        $"UoW transaction isolation observed from PostgreSQL: {isolation}"
                    );
                    firstLockAcquired.SetResult();
                    await finishFirst.Task.WaitAsync(token);
                    if (firstRollsBack)
                    {
                        throw firstFailure;
                    }

                    return 0;
                },
                firstCancellation.Token
            );
    }

    internal static async Task SeedInventoryGraphAsync(
        OwnedPersistenceFixture fixture,
        InventoryGraph graph
    )
    {
        await using var seed = fixture.CreateRuntimeContext();
        await new EfUnitOfWork(seed, TimeProvider.System).ExecuteAsync(
            async (scope, token) =>
            {
                await AddInventoryGraphThroughFlushAsync(seed, scope, graph, token);
                return 0;
            }
        );
    }

    internal static InventoryGraph CreateInventoryGraph()
    {
        var graph = InventoryGraph.Create();
        graph.Canonical.CanonicalKey = $"task4.inventory.{Guid.NewGuid():N}";
        return graph;
    }

    private static CanonicalIngredientRow CreateCanonical(Guid id, string key)
    {
        var now = DateTimeOffset.UtcNow;
        return new CanonicalIngredientRow
        {
            Id = id,
            CanonicalKey = key,
            Kind = "Malt",
            Name = "Direct Unit of Work proof",
            Aliases = [],
            DefaultStockMode = "Tracked",
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    internal static async Task AddInventoryGraphThroughFlushAsync(
        BrewBotDbContext context,
        IUnitOfWorkScope scope,
        InventoryGraph graph,
        CancellationToken token
    )
    {
        context.AppUsers.Add(graph.User);
        context.Set<DomainOperationRow>().Add(graph.Operation);
        context.Set<RecipeRow>().Add(graph.PlanGraph.Recipe);
        context.Set<RecipeVersionRow>().Add(graph.PlanGraph.RecipeVersion);
        context.Set<CanonicalIngredientRow>().Add(graph.Canonical);
        context.BrewPlans.Add(graph.Plan);
        await scope.FlushAsync(token);

        graph.PlanGraph.Recipe.CurrentVersionId = graph.PlanGraph.RecipeVersion.Id;
        graph.PlanGraph.Revision.BrewPlan = graph.Plan;
        context.Set<BrewPlanRevisionRow>().Add(graph.PlanGraph.Revision);
        await scope.FlushAsync(token);

        context.Set<BrewPlanIngredientRow>().Add(graph.PlanIngredient);
        context.Set<InventoryItemRow>().Add(graph.Item);
        context.Set<InventoryValuationRow>().Add(graph.Valuation);
        context.Set<InventoryTransactionRow>().Add(graph.Transaction);
        context.Set<InventoryReservationRow>().Add(graph.Reservation);
        context.Set<ReservationEventRow>().Add(graph.ReservationEvent);
        context.Set<InventoryMappingEventRow>().Add(graph.Mapping);
        context.Set<IngredientStockPolicyRow>().Add(graph.StockPolicy);
        context.Set<OperationStockLineRow>().Add(graph.OperationLine);
        context.Set<OperationPlanImpactRow>().Add(graph.PlanImpact);
        context.Set<DomainAuditRow>().Add(graph.Audit);
        context.Set<OperationExpectationRow>().Add(graph.Expectation);
        await scope.FlushAsync(token);
        graph.Item.CurrentValuationId = graph.Valuation.Id;
        await scope.FlushAsync(token);
    }

    private async Task AssertGraphAbsentAsync(InventoryGraph graph)
    {
        await using var verify = fixture.CreateRuntimeContext();
        Assert.False(await verify.AppUsers.AnyAsync(row => row.Id == graph.User.Id));
        Assert.False(await verify.BrewPlans.AnyAsync(row => row.Id == graph.Plan.Id));
        Assert.False(await verify.InventoryItems.AnyAsync(row => row.Id == graph.Item.Id));
        Assert.False(
            await verify
                .Set<InventoryTransactionRow>()
                .AnyAsync(row => row.Id == graph.Transaction.Id)
        );
    }

    private static async Task AssertSqlRowVisibleInsideTransactionAsync(
        BrewBotDbContext context,
        Guid itemId,
        CancellationToken token
    )
    {
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM brew.inventory_item WHERE id = @id",
            (NpgsqlConnection)context.Database.GetDbConnection(),
            (NpgsqlTransaction?)context.Database.CurrentTransaction?.GetDbTransaction()
        );
        command.Parameters.AddWithValue("id", itemId);
        Assert.Equal(1L, (long)(await command.ExecuteScalarAsync(token))!);
    }

    private static async Task AssertStockAndLedgerInsideTransactionAsync(
        BrewBotDbContext context,
        Guid itemId,
        Guid transactionId,
        decimal expectedAmount,
        CancellationToken token
    )
    {
        await using var command = new NpgsqlCommand(
            "SELECT current_amount, EXISTS (SELECT 1 FROM brew.inventory_transaction WHERE id = @transaction_id) FROM brew.inventory_item WHERE id = @item_id",
            (NpgsqlConnection)context.Database.GetDbConnection(),
            (NpgsqlTransaction?)context.Database.CurrentTransaction?.GetDbTransaction()
        );
        command.Parameters.AddWithValue("item_id", itemId);
        command.Parameters.AddWithValue("transaction_id", transactionId);
        await using var reader = await command.ExecuteReaderAsync(token);
        Assert.True(await reader.ReadAsync(token));
        Assert.Equal(expectedAmount, reader.GetDecimal(0));
        Assert.True(reader.GetBoolean(1));
    }

    private static async Task<string> ReadTransactionIsolationAsync(
        BrewBotDbContext context,
        CancellationToken token
    )
    {
        await using var command = new NpgsqlCommand(
            "SHOW transaction_isolation",
            (NpgsqlConnection)context.Database.GetDbConnection()
        );
        return (string)(await command.ExecuteScalarAsync(token))!;
    }

    private static async Task<int> ReadBackendPidAsync(
        BrewBotDbContext context,
        CancellationToken token
    )
    {
        await using var command = new NpgsqlCommand(
            "SELECT pg_backend_pid()",
            (NpgsqlConnection)context.Database.GetDbConnection()
        );
        return (int)(await command.ExecuteScalarAsync(token))!;
    }

    private static Npgsql.PostgresException FindPostgresException(Exception failure)
    {
        for (var current = failure; current is not null; current = current.InnerException)
        {
            if (current is Npgsql.PostgresException postgres)
            {
                return postgres;
            }
        }

        throw new Xunit.Sdk.XunitException(
            "The persistence exception did not retain the PostgreSQL error."
        );
    }

    private static Npgsql.PostgresException? FindPostgresExceptionOrNull(Exception? failure)
    {
        for (var current = failure; current is not null; current = current.InnerException)
        {
            if (current is Npgsql.PostgresException postgres)
            {
                return postgres;
            }
        }

        return null;
    }

    private static async Task AssertPermissionDeniedAsync(NpgsqlConnection connection, string sql)
    {
        var exception = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var command = new NpgsqlCommand(sql, connection);
            await command.ExecuteNonQueryAsync();
        });
        Assert.Equal("42501", exception.SqlState);
    }

    private static async Task WaitUntilBlockedByAsync(
        NpgsqlDataSource runtimeDataSource,
        int firstPid,
        int blockedPid,
        TimeSpan timeout
    )
    {
        var timer = Stopwatch.StartNew();
        await using var observer = await runtimeDataSource.OpenConnectionAsync();
        while (timer.Elapsed < timeout)
        {
            await using var command = new NpgsqlCommand(
                "SELECT @first_pid = ANY(pg_blocking_pids(@blocked_pid))",
                observer
            );
            command.Parameters.AddWithValue("first_pid", firstPid);
            command.Parameters.AddWithValue("blocked_pid", blockedPid);
            if ((bool)(await command.ExecuteScalarAsync())!)
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50));
        }

        throw new TimeoutException(
            $"PostgreSQL did not report backend {blockedPid} blocked by the first UoW within {timeout}."
        );
    }

    private sealed class FirstScopedConsumer(IUnitOfWork unitOfWork, BrewBotDbContext context)
    {
        public IUnitOfWork UnitOfWork { get; } = unitOfWork;
        public BrewBotDbContext Context { get; } = context;

        public void Stage(Guid id, string key) =>
            Context.CanonicalIngredients.Add(CreateCanonical(id, key));
    }

    private sealed class SecondScopedConsumer(IUnitOfWork unitOfWork, BrewBotDbContext context)
    {
        public IUnitOfWork UnitOfWork { get; } = unitOfWork;
        public BrewBotDbContext Context { get; } = context;

        public void Stage(Guid id, string key) =>
            Context.CanonicalIngredients.Add(CreateCanonical(id, key));
    }
}

internal sealed class PostgresWorkerGroup
{
    public const string CleanupFailuresDataKey = "PostgresWorkerCleanupFailures";
    private static readonly TimeSpan joinTimeout = TimeSpan.FromSeconds(20);
    private readonly List<Worker> workers = [];
    private readonly HashSet<Task> observedTasks = new(ReferenceEqualityComparer.Instance);

    public bool AllWorkersJoinedBeforeReturn { get; private set; }
    public int JoinedWorkerCount { get; private set; }

    public void Track(Task task, CancellationTokenSource cancellation, Action releaseSignal) =>
        this.workers.Add(new Worker(task, cancellation, releaseSignal));

    public void MarkObserved(Task task) => this.observedTasks.Add(task);

    public async Task RunAsync(Func<Task> action)
    {
        Exception? primaryFailure = null;
        try
        {
            await action();
        }
        catch (Exception failure)
        {
            primaryFailure = failure;
        }

        var cleanupFailures = await StopAndJoinAsync(primaryFailure is not null);
        if (primaryFailure is not null)
        {
            if (cleanupFailures.Count > 0)
            {
                if (
                    primaryFailure.Data[CleanupFailuresDataKey]
                    is not List<Exception> retainedFailures
                )
                {
                    retainedFailures = [];
                    primaryFailure.Data[CleanupFailuresDataKey] = retainedFailures;
                }

                retainedFailures.AddRange(cleanupFailures);
            }

            ExceptionDispatchInfo.Capture(primaryFailure).Throw();
        }

        if (cleanupFailures.Count > 0)
        {
            throw new AggregateException(
                "One or more PostgreSQL test workers failed during cleanup.",
                cleanupFailures
            );
        }
    }

    private async Task<List<Exception>> StopAndJoinAsync(bool cancelWorkers)
    {
        List<Exception> cleanupFailures = [];
        if (cancelWorkers)
        {
            foreach (var worker in this.workers)
            {
                try
                {
                    worker.Cancellation.Cancel();
                }
                catch (Exception failure)
                {
                    cleanupFailures.Add(failure);
                }
            }
        }

        foreach (var worker in this.workers)
        {
            try
            {
                worker.ReleaseSignal();
            }
            catch (Exception failure)
            {
                cleanupFailures.Add(failure);
            }
        }

        foreach (var worker in this.workers)
        {
            try
            {
                await worker.Task.WaitAsync(joinTimeout);
            }
            catch (TimeoutException timeout)
            {
                cleanupFailures.Add(
                    new TimeoutException(
                        $"PostgreSQL worker did not join within {joinTimeout}.",
                        timeout
                    )
                );
                try
                {
                    // Do not dispose a DbContext that may still be in use; the timeout remains a reported test failure.
                    await worker.Task;
                }
                catch (Exception failure)
                    when (!WasObserved(worker.Task)
                        && !IsExpectedCancellation(worker.Task, cancelWorkers)
                    )
                {
                    cleanupFailures.Add(failure);
                }
                catch (Exception)
                    when (WasObserved(worker.Task)
                        || IsExpectedCancellation(worker.Task, cancelWorkers)
                    ) { }
            }
            catch (Exception failure)
                when (!WasObserved(worker.Task)
                    && !IsExpectedCancellation(worker.Task, cancelWorkers)
                )
            {
                cleanupFailures.Add(failure);
            }
            catch (Exception)
                when (WasObserved(worker.Task) || IsExpectedCancellation(worker.Task, cancelWorkers)
                ) { }

            if (worker.Task.IsCompleted)
            {
                JoinedWorkerCount++;
            }
        }

        AllWorkersJoinedBeforeReturn = JoinedWorkerCount == this.workers.Count;
        if (!AllWorkersJoinedBeforeReturn)
        {
            cleanupFailures.Add(
                new InvalidOperationException(
                    "A PostgreSQL worker remained active before its DbContext disposal."
                )
            );
        }

        return cleanupFailures;
    }

    private bool WasObserved(Task task) => this.observedTasks.Contains(task);

    private static bool IsExpectedCancellation(Task task, bool cancelWorkers) =>
        cancelWorkers && task.IsCanceled;

    private sealed record Worker(
        Task Task,
        CancellationTokenSource Cancellation,
        Action ReleaseSignal
    );
}

internal sealed class CommitResponseLossSession(IUnitOfWorkSession inner) : IUnitOfWorkSession
{
    public bool HasQueryFault => inner.HasQueryFault;

    public IQueryable<T> GetTable<T>()
        where T : class => inner.GetTable<T>();

    public void Add<T>(T entity)
        where T : class => inner.Add(entity);

    public void AddRange<T>(IReadOnlyCollection<T> entities)
        where T : class => inner.AddRange(entities);

    public void Remove<T>(T entity)
        where T : class => inner.Remove(entity);

    public void RemoveRange<T>(IReadOnlyCollection<T> entities)
        where T : class => inner.RemoveRange(entities);

    public Task BeginAsync(CancellationToken cancellationToken) =>
        inner.BeginAsync(cancellationToken);

    public Task FlushAsync(CancellationToken cancellationToken) =>
        inner.FlushAsync(cancellationToken);

    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        await inner.CommitAsync(cancellationToken);
        throw new InvalidOperationException("Injected loss after PostgreSQL confirmed COMMIT.");
    }

    public Task RollbackAsync(CancellationToken cancellationToken) =>
        inner.RollbackAsync(cancellationToken);

    public Task DisposeTransactionAsync(CancellationToken cancellationToken) =>
        inner.DisposeTransactionAsync(cancellationToken);

    public ValueTask DisposeAsync() => inner.DisposeAsync();
}

internal sealed class CleanupFaultSession(IUnitOfWorkSession inner) : IUnitOfWorkSession
{
    public bool HasQueryFault => inner.HasQueryFault;

    public IQueryable<T> GetTable<T>()
        where T : class => inner.GetTable<T>();

    public void Add<T>(T entity)
        where T : class => inner.Add(entity);

    public void AddRange<T>(IReadOnlyCollection<T> entities)
        where T : class => inner.AddRange(entities);

    public void Remove<T>(T entity)
        where T : class => inner.Remove(entity);

    public void RemoveRange<T>(IReadOnlyCollection<T> entities)
        where T : class => inner.RemoveRange(entities);

    public Task BeginAsync(CancellationToken cancellationToken) =>
        inner.BeginAsync(cancellationToken);

    public Task FlushAsync(CancellationToken cancellationToken) =>
        inner.FlushAsync(cancellationToken);

    public Task CommitAsync(CancellationToken cancellationToken) =>
        inner.CommitAsync(cancellationToken);

    public async Task RollbackAsync(CancellationToken cancellationToken)
    {
        await inner.RollbackAsync(cancellationToken);
        throw new IOException("Injected failure after the real PostgreSQL rollback.");
    }

    public Task DisposeTransactionAsync(CancellationToken cancellationToken) =>
        inner.DisposeTransactionAsync(cancellationToken);

    public async ValueTask DisposeAsync()
    {
        await inner.DisposeAsync();
        throw new IOException("Injected failure after real session disposal.");
    }
}

internal sealed class ConfirmedCommitDisposeFaultSession(IUnitOfWorkSession inner)
    : IUnitOfWorkSession
{
    public bool HasQueryFault => inner.HasQueryFault;

    public IQueryable<T> GetTable<T>()
        where T : class => inner.GetTable<T>();

    public void Add<T>(T entity)
        where T : class => inner.Add(entity);

    public void AddRange<T>(IReadOnlyCollection<T> entities)
        where T : class => inner.AddRange(entities);

    public void Remove<T>(T entity)
        where T : class => inner.Remove(entity);

    public void RemoveRange<T>(IReadOnlyCollection<T> entities)
        where T : class => inner.RemoveRange(entities);

    public Task BeginAsync(CancellationToken cancellationToken) =>
        inner.BeginAsync(cancellationToken);

    public Task FlushAsync(CancellationToken cancellationToken) =>
        inner.FlushAsync(cancellationToken);

    public Task CommitAsync(CancellationToken cancellationToken) =>
        inner.CommitAsync(cancellationToken);

    public Task RollbackAsync(CancellationToken cancellationToken) =>
        inner.RollbackAsync(cancellationToken);

    public Task DisposeTransactionAsync(CancellationToken cancellationToken) =>
        inner.DisposeTransactionAsync(cancellationToken);

    public async ValueTask DisposeAsync()
    {
        await inner.DisposeAsync();
        throw new IOException(
            "Injected failure after confirmed PostgreSQL commit and session disposal."
        );
    }
}

internal sealed class CountingTransactionInterceptor : DbTransactionInterceptor
{
    public int CommittingCalls { get; private set; }
    public int CommittedCalls { get; private set; }
    public int RollbackCalls { get; private set; }

    public override InterceptionResult TransactionCommitting(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result
    )
    {
        CommittingCalls++;
        return base.TransactionCommitting(transaction, eventData, result);
    }

    public override ValueTask<InterceptionResult> TransactionCommittingAsync(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result,
        CancellationToken cancellationToken = default
    )
    {
        CommittingCalls++;
        return base.TransactionCommittingAsync(transaction, eventData, result, cancellationToken);
    }

    public override void TransactionCommitted(
        DbTransaction transaction,
        TransactionEndEventData eventData
    )
    {
        CommittedCalls++;
        base.TransactionCommitted(transaction, eventData);
    }

    public override Task TransactionCommittedAsync(
        DbTransaction transaction,
        TransactionEndEventData eventData,
        CancellationToken cancellationToken = default
    )
    {
        CommittedCalls++;
        return base.TransactionCommittedAsync(transaction, eventData, cancellationToken);
    }

    public override void TransactionRolledBack(
        DbTransaction transaction,
        TransactionEndEventData eventData
    )
    {
        RollbackCalls++;
        base.TransactionRolledBack(transaction, eventData);
    }

    public override Task TransactionRolledBackAsync(
        DbTransaction transaction,
        TransactionEndEventData eventData,
        CancellationToken cancellationToken = default
    )
    {
        RollbackCalls++;
        return base.TransactionRolledBackAsync(transaction, eventData, cancellationToken);
    }
}

internal sealed class CountingCommandInterceptor : DbCommandInterceptor
{
    public int ReaderExecutedCalls { get; private set; }

    public override DbDataReader ReaderExecuted(
        DbCommand command,
        CommandExecutedEventData eventData,
        DbDataReader result
    )
    {
        ReaderExecutedCalls++;
        return base.ReaderExecuted(command, eventData, result);
    }

    public override ValueTask<DbDataReader> ReaderExecutedAsync(
        DbCommand command,
        CommandExecutedEventData eventData,
        DbDataReader result,
        CancellationToken cancellationToken = default
    )
    {
        ReaderExecutedCalls++;
        return base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
    }
}

public sealed class OwnedPersistenceFixture : IAsyncLifetime
{
    public OwnedDatabaseLease Lease { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        var settings = TestDatabaseSettings.Load();
        var runId = Environment.GetEnvironmentVariable("BREWBOT_TEST_RUN_ID");
        if (!Guid.TryParseExact(runId, "N", out _))
        {
            throw new InvalidOperationException(
                "BREWBOT_TEST_RUN_ID must be set by the owned-database runner."
            );
        }

        Lease = await OwnedDatabaseLease.CreateAsync(settings, runId!);
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(
                Lease.MigrationDataSource,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")
            )
            .Options;
        await using (await OwnedDatabaseMaintenanceGate.AcquireAsync(Lease.ServerIdentity))
        {
            await using var migration = new BrewBotDbContext(options);
            await migration.Database.MigrateAsync();
            await using var connection = await Lease.MigrationDataSource.OpenConnectionAsync();
            await using var command = new NpgsqlCommand(
                "GRANT USAGE ON SCHEMA brew TO "
                    + OwnedDatabaseLease.QuoteIdentifier(Lease.RoleName)
                    + "; GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA brew TO "
                    + OwnedDatabaseLease.QuoteIdentifier(Lease.RoleName)
                    + ";",
                connection
            );
            await command.ExecuteNonQueryAsync();
        }
    }

    public BrewBotDbContext CreateRuntimeContext()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(Lease.RuntimeDataSource)
            .Options;
        return new BrewBotDbContext(options);
    }

    public async Task DisposeAsync()
    {
        if (Lease is not null)
        {
            await Lease.DisposeAsync();
        }
    }
}
