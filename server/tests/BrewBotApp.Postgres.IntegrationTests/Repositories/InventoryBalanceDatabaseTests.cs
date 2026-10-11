using System.Data.Common;
using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Queries;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace BrewBotApp.Postgres.IntegrationTests.Repositories;

public sealed class InventoryBalanceDatabaseTests(
    OwnedPersistenceFixture fixture,
    ITestOutputHelper output
) : IClassFixture<OwnedPersistenceFixture>
{
    private sealed class CommandRecorder : DbCommandInterceptor
    {
        private readonly List<string> commands = [];
        private int writeCount;
        public IReadOnlyList<string> Commands => this.commands;
        public int WriteCount => this.writeCount;

        public void Reset()
        {
            this.commands.Clear();
            this.writeCount = 0;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            this.commands.Add(command.CommandText);
            if (
                !command
                    .CommandText.TrimStart()
                    .StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
            )
            {
                Interlocked.Increment(ref this.writeCount);
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            Interlocked.Increment(ref this.writeCount);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class TestActor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool HasPermission(ApplicationPermission permission) =>
            permission == ApplicationPermission.InventoryRead;
    }

    [Fact]
    public async Task Aggregate_and_application_common_queries_translate_on_postgresql()
    {
        output.WriteLine($"DOTNET_WORKER_PROCESSOR_COUNT={Environment.ProcessorCount}");
        var graph = UnitOfWorkDatabaseTests.CreateInventoryGraph();
        await UnitOfWorkDatabaseTests.SeedInventoryGraphAsync(fixture, graph);
        var foreignGraph = UnitOfWorkDatabaseTests.CreateInventoryGraph();
        await UnitOfWorkDatabaseTests.SeedInventoryGraphAsync(fixture, foreignGraph);
        var root = Node("Malt", "Base Malt", null);
        var middle = Node("Malt", "Pilsner group", root.Id);
        middle.IsActive = false;
        var leaf = Node("Malt", "Pilsner variety", middle.Id);
        var packages = Enumerable
            .Range(0, 61)
            .Select(_ => Package(graph.User.Id, graph.Canonical.Id, 10m, "Adjunct"))
            .ToArray();
        packages = packages.Append(Package(graph.User.Id, leaf.Id, 10m, "Malt")).ToArray();
        packages = packages
            .Concat([
                Package(graph.User.Id, null, 3m, "Yeast", "Same unmapped label"),
                Package(graph.User.Id, null, 4m, "Yeast", "Same unmapped label"),
                Package(graph.User.Id, null, 6m, "Yeast", "Liquid yeast", "ml"),
                Package(graph.User.Id, null, 1m, "Yeast", "Dry yeast", "each"),
                Package(graph.User.Id, null, 0m, "Yeast", "Empty yeast", "each"),
                Package(
                    graph.User.Id,
                    null,
                    5m,
                    "Yeast",
                    "Archived yeast",
                    archivedAt: DateTimeOffset.UtcNow
                ),
                Package(foreignGraph.User.Id, foreignGraph.Canonical.Id, 9_999m, "Malt"),
            ])
            .ToArray();
        await using (var seed = fixture.CreateRuntimeContext())
        {
            seed.CanonicalIngredients.AddRange(root, middle, leaf);
            seed.InventoryItems.AddRange(packages);
            await seed.SaveChangesAsync();
        }

        var recorder = new CommandRecorder();
        await using (var context = CreateContext(recorder))
        {
            using var provider = CreateRepositoryProvider(context);
            await using var scope = provider.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IInventoryRepository>();
            var result = await repository.ListIngredientBalancesAsync(
                graph.User.Id,
                new InventoryBalanceFilter("Malt")
            );

            var canonical = Assert.Single(
                result,
                x => x.CanonicalIngredientId == graph.Canonical.Id
            );
            Assert.Equal(5_510m, canonical.Amount);
            Assert.Equal(62L, canonical.PackageCount);
            Assert.Contains(result, x => x.CanonicalIngredientId == leaf.Id && x.Amount == 10m);
            Assert.Single(recorder.Commands);
            Assert.Contains("GROUP BY", recorder.Commands[0], StringComparison.OrdinalIgnoreCase);
            Assert.Contains("SUM", recorder.Commands[0], StringComparison.OrdinalIgnoreCase);
            Assert.Contains("COUNT", recorder.Commands[0], StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, recorder.WriteCount);

            recorder.Reset();
            var canonicalAndKind = await repository.ListIngredientBalancesAsync(
                graph.User.Id,
                new InventoryBalanceFilter("Malt", graph.Canonical.Id)
            );
            Assert.Equal(graph.Canonical.Id, Assert.Single(canonicalAndKind).CanonicalIngredientId);
            Assert.Single(recorder.Commands);

            recorder.Reset();
            var mismatchedKind = await repository.ListIngredientBalancesAsync(
                graph.User.Id,
                new InventoryBalanceFilter("Hop", graph.Canonical.Id)
            );
            Assert.Empty(mismatchedKind);
            Assert.Single(recorder.Commands);

            recorder.Reset();
            var otherOwnerCanonical = await repository.ListIngredientBalancesAsync(
                graph.User.Id,
                new InventoryBalanceFilter("Malt", foreignGraph.Canonical.Id)
            );
            Assert.Empty(otherOwnerCanonical);
            Assert.Single(recorder.Commands);

            recorder.Reset();
            var rawKindFilter = await repository.ListIngredientBalancesAsync(
                graph.User.Id,
                new InventoryBalanceFilter("Adjunct")
            );
            Assert.Empty(rawKindFilter);
            Assert.Single(recorder.Commands);
        }

        var unmappedGraph = UnitOfWorkDatabaseTests.CreateInventoryGraph();
        await UnitOfWorkDatabaseTests.SeedInventoryGraphAsync(fixture, unmappedGraph);
        await using (var seed = fixture.CreateRuntimeContext())
        {
            var item = await seed.InventoryItems.SingleAsync(x =>
                x.UserId == unmappedGraph.User.Id
            );
            item.CanonicalIngredientId = null;
            item.IngredientKind = "Other";
            await seed.SaveChangesAsync();
        }

        recorder.Reset();
        await using (var context = CreateContext(recorder))
        {
            using var provider = CreateRepositoryProvider(context);
            await using var scope = provider.CreateAsyncScope();
            var queries = new InventoryQueries(
                scope.ServiceProvider.GetRequiredService<IInventoryRepository>(),
                scope.ServiceProvider.GetRequiredService<ICanonicalHierarchyRepository>(),
                new TestActor(Guid.NewGuid())
            );
            var noStock = await queries.GetCommonAsync(new());
            Assert.True(noStock.IsSuccess);
            Assert.Empty(noStock.Value!.Items);
            Assert.Single(recorder.Commands);
            Assert.Empty(context.ChangeTracker.Entries());
            Assert.Equal(0, recorder.WriteCount);

            recorder.Reset();
            var onlyUnmapped = await new InventoryQueries(
                scope.ServiceProvider.GetRequiredService<IInventoryRepository>(),
                scope.ServiceProvider.GetRequiredService<ICanonicalHierarchyRepository>(),
                new TestActor(unmappedGraph.User.Id)
            ).GetCommonAsync(new());
            Assert.True(onlyUnmapped.IsSuccess);
            var unmapped = Assert.Single(onlyUnmapped.Value!.Items);
            Assert.Equal("Other", unmapped.IngredientKind);
            Assert.Null(unmapped.RootIngredientId);
            Assert.Null(unmapped.RootName);
            Assert.Equal("g", unmapped.Unit);
            Assert.Equal(unmappedGraph.Item.CurrentAmount, unmapped.Amount);
            Assert.Equal(1L, unmapped.PackageCount);
            Assert.True(unmapped.IsUnmapped);
            Assert.Single(recorder.Commands);
            Assert.Empty(context.ChangeTracker.Entries());
            Assert.Equal(0, recorder.WriteCount);
        }

        recorder.Reset();
        await using (var context = CreateContext(recorder))
        {
            using var provider = CreateRepositoryProvider(context);
            await using var scope = provider.CreateAsyncScope();
            var stock = scope.ServiceProvider.GetRequiredService<IInventoryRepository>();
            var hierarchy =
                scope.ServiceProvider.GetRequiredService<ICanonicalHierarchyRepository>();
            var queries = new InventoryQueries(stock, hierarchy, new TestActor(graph.User.Id));
            var detailed = await queries.GetDetailedAsync(new(IngredientKind: "Malt"));
            Assert.True(detailed.IsSuccess);
            Assert.Equal(2, detailed.Value!.TotalRows);
            Assert.Single(recorder.Commands);
            Assert.Empty(context.ChangeTracker.Entries());
            Assert.Equal(0, recorder.WriteCount);

            recorder.Reset();
            var allDetailed = await queries.GetDetailedAsync(new());
            Assert.True(allDetailed.IsSuccess);
            Assert.Equal(6, allDetailed.Value!.TotalRows);
            Assert.Equal(2, allDetailed.Value.Items.Count(x => x.Name == "Same unmapped label"));
            Assert.Equal(
                new[] { "each", "g", "g", "ml" },
                allDetailed
                    .Value.Items.Where(x => x.IngredientKind == "Yeast")
                    .Select(x => x.Unit)
                    .Order(StringComparer.Ordinal)
                    .ToArray()
            );
            Assert.Single(recorder.Commands);
            Assert.Equal(0, recorder.WriteCount);
        }

        recorder.Reset();
        await using (var context = CreateContext(recorder))
        {
            using var provider = CreateRepositoryProvider(context);
            await using var scope = provider.CreateAsyncScope();
            var queries = new InventoryQueries(
                scope.ServiceProvider.GetRequiredService<IInventoryRepository>(),
                scope.ServiceProvider.GetRequiredService<ICanonicalHierarchyRepository>(),
                new TestActor(graph.User.Id)
            );
            var common = await queries.GetCommonAsync(new());

            Assert.True(common.IsSuccess);
            var rootBalance = Assert.Single(
                common.Value!.Items,
                x => x.RootIngredientId == graph.Canonical.Id
            );
            Assert.Equal(5_510m, rootBalance.Amount);
            Assert.Equal(62L, rootBalance.PackageCount);
            var deepBalance = Assert.Single(common.Value.Items, x => x.RootIngredientId == root.Id);
            Assert.Equal(10m, deepBalance.Amount);
            Assert.Equal(1L, deepBalance.PackageCount);
            var unmappedG = Assert.Single(
                common.Value.Items,
                x => x.IngredientKind == "Yeast" && x.Unit == "g"
            );
            Assert.True(unmappedG.IsUnmapped);
            Assert.Equal(7m, unmappedG.Amount);
            Assert.Equal(2L, unmappedG.PackageCount);
            Assert.Equal(2, recorder.Commands.Count);
            Assert.Empty(context.ChangeTracker.Entries());
            Assert.Equal(0, recorder.WriteCount);
        }

        recorder.Reset();
        await using (var context = CreateContext(recorder))
        {
            using var provider = CreateRepositoryProvider(context);
            await using var scope = provider.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IInventoryRepository>();
            var expanded = await repository.ListIngredientBalancesAsync(
                graph.User.Id,
                new InventoryBalanceFilter("Yeast", IncludeArchived: true, IncludeEmpty: true)
            );
            Assert.Equal(6, expanded.Count);
            Assert.Contains(expanded, x => x.Unit == "each" && x.Amount == 0m);
            Assert.Contains(expanded, x => x.Name == "Archived yeast" && x.Amount == 5m);
            Assert.Equal(0, recorder.WriteCount);
        }
    }

    private BrewBotDbContext CreateContext(CommandRecorder recorder) =>
        new(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql(fixture.Lease.RuntimeDataSource)
                .AddInterceptors(recorder)
                .Options
        );

    private static ServiceProvider CreateRepositoryProvider(BrewBotDbContext context)
    {
        var services = new ServiceCollection();
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddScoped<IUnitOfWork>(provider => new EfUnitOfWork(
            context,
            TimeProvider.System,
            provider
        ));
        services.AddScoped<IInventoryRepository, InventoryRepository>();
        services.AddScoped<ICanonicalHierarchyRepository, CanonicalHierarchyRepository>();
        return services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
    }

    private static CanonicalIngredientRow Node(string kind, string name, Guid? parentId) =>
        new()
        {
            Id = Guid.NewGuid(),
            ParentId = parentId,
            Kind = kind,
            Name = name,
            CanonicalKey = $"inventory.balance.{Guid.NewGuid():N}",
            Aliases = [],
            DefaultStockMode = "Tracked",
        };

    private static InventoryItemRow Package(
        Guid ownerId,
        Guid? canonicalId,
        decimal amount,
        string? rawKind,
        string name = "Package label",
        string unit = "g",
        DateTimeOffset? archivedAt = null
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            CanonicalIngredientId = canonicalId,
            OriginalName = name,
            InitialAmount = amount > 0m ? amount : 1m,
            InitialUnit = unit,
            CurrentAmount = amount,
            IngredientKind = rawKind,
            PackageState = "Sealed",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            ConcurrencyVersion = 1,
            ArchivedAt = archivedAt,
        };
}
