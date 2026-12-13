using System.Data.Common;
using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Validation;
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
    private static InventoryQueries CreateQueries(
        IInventoryRepository repository,
        ICanonicalHierarchyRepository hierarchy,
        Guid userId
    )
    {
        return new InventoryQueries(
            repository,
            hierarchy,
            new QueryAccessService(new TestActor(userId)),
            new QueryRequestValidator()
        );
    }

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

        public bool CanMutateDomain => false;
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
                Package(graph.User.Id, null, 15m, "Hop", "Saaz Pellet"),
                Package(foreignGraph.User.Id, null, 8_888m, "Hop"),
                Package(foreignGraph.User.Id, null, 7_777m, "Yeast"),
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
                new InventoryBalanceFilter(Ingredients: [new("Malt", null)])
            );

            var canonical = Assert.Single(
                result,
                x => x.Ingredient.CanonicalIngredientId == graph.Canonical.Id
            );
            Assert.Equal(5_510m, canonical.Amount);
            Assert.Equal(62L, canonical.PackageCount);
            Assert.Contains(
                result,
                x => x.Ingredient.CanonicalIngredientId == leaf.Id && x.Amount == 10m
            );
            Assert.Single(recorder.Commands);
            Assert.Contains("GROUP BY", recorder.Commands[0], StringComparison.OrdinalIgnoreCase);
            Assert.Contains("SUM", recorder.Commands[0], StringComparison.OrdinalIgnoreCase);
            Assert.Contains("COUNT", recorder.Commands[0], StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, recorder.WriteCount);

            recorder.Reset();
            var canonicalAndKind = await repository.ListIngredientBalancesAsync(
                graph.User.Id,
                new InventoryBalanceFilter(Ingredients: [new("Malt", graph.Canonical.Id)])
            );
            Assert.Equal(
                graph.Canonical.Id,
                Assert.Single(canonicalAndKind).Ingredient.CanonicalIngredientId
            );
            Assert.Single(recorder.Commands);

            recorder.Reset();
            var mismatchedKind = await repository.ListIngredientBalancesAsync(
                graph.User.Id,
                new InventoryBalanceFilter(Ingredients: [new("Hop", graph.Canonical.Id)])
            );
            Assert.Empty(mismatchedKind);
            Assert.Single(recorder.Commands);

            recorder.Reset();
            var otherOwnerCanonical = await repository.ListIngredientBalancesAsync(
                graph.User.Id,
                new InventoryBalanceFilter(Ingredients: [new("Malt", foreignGraph.Canonical.Id)])
            );
            Assert.Empty(otherOwnerCanonical);
            Assert.Single(recorder.Commands);

            recorder.Reset();
            var rawKindFilter = await repository.ListIngredientBalancesAsync(
                graph.User.Id,
                new InventoryBalanceFilter(Ingredients: [new("Adjunct", null)])
            );
            Assert.Empty(rawKindFilter);
            Assert.Single(recorder.Commands);

            // Exact ID semantics: filtering for root.Id directly does not match leaf.Id
            recorder.Reset();
            var exactRootFilter = await repository.ListIngredientBalancesAsync(
                graph.User.Id,
                new InventoryBalanceFilter(Ingredients: [new(null, root.Id)])
            );
            Assert.Empty(exactRootFilter);
            Assert.Single(recorder.Commands);

            // Disjunctive OR with overlapping entries does not duplicate rows or inflate sums
            recorder.Reset();
            var overlapFilter = await repository.ListIngredientBalancesAsync(
                graph.User.Id,
                new InventoryBalanceFilter(
                    Ingredients: [new("Malt", null), new(null, graph.Canonical.Id)]
                )
            );
            var overlapCanonical = Assert.Single(
                overlapFilter,
                x => x.Ingredient.CanonicalIngredientId == graph.Canonical.Id
            );
            Assert.Equal(5_510m, overlapCanonical.Amount);
            Assert.Equal(62L, overlapCanonical.PackageCount);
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
            var queries = CreateQueries(
                scope.ServiceProvider.GetRequiredService<IInventoryRepository>(),
                scope.ServiceProvider.GetRequiredService<ICanonicalHierarchyRepository>(),
                Guid.NewGuid()
            );
            var noStock = await queries.GetCommonAsync(new());
            Assert.True(noStock.IsSuccess);
            Assert.Empty(noStock.Value!.Items);
            Assert.Single(recorder.Commands);
            Assert.Empty(context.ChangeTracker.Entries());
            Assert.Equal(0, recorder.WriteCount);

            recorder.Reset();
            var onlyUnmapped = await CreateQueries(
                    scope.ServiceProvider.GetRequiredService<IInventoryRepository>(),
                    scope.ServiceProvider.GetRequiredService<ICanonicalHierarchyRepository>(),
                    unmappedGraph.User.Id
                )
                .GetCommonAsync(new());
            Assert.True(onlyUnmapped.IsSuccess);
            var unmapped = Assert.Single(onlyUnmapped.Value!.Items);
            Assert.Equal("Other", unmapped.RootIngredient.IngredientKind);
            Assert.Null(unmapped.RootIngredient.CanonicalIngredientId);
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
            var queries = CreateQueries(stock, hierarchy, graph.User.Id);
            var detailed = await queries.GetDetailedAsync(new(Ingredients: [new("Malt", null)]));
            Assert.True(detailed.IsSuccess);
            Assert.Equal(2, detailed.Value!.TotalRows);
            Assert.Single(recorder.Commands);
            Assert.Empty(context.ChangeTracker.Entries());
            Assert.Equal(0, recorder.WriteCount);

            recorder.Reset();
            var allDetailed = await queries.GetDetailedAsync(new());
            Assert.True(allDetailed.IsSuccess);
            Assert.Equal(7, allDetailed.Value!.TotalRows);
            Assert.Equal(2, allDetailed.Value.Items.Count(x => x.Name == "Same unmapped label"));
            Assert.Equal(
                new[] { "each", "g", "g", "ml" },
                allDetailed
                    .Value.Items.Where(x => x.Ingredient.IngredientKind == "Yeast")
                    .Select(x => x.Unit)
                    .Order(StringComparer.Ordinal)
                    .ToArray()
            );
            Assert.Single(recorder.Commands);
            Assert.Empty(context.ChangeTracker.Entries());
            Assert.Equal(0, recorder.WriteCount);

            // Mixed kind-only plus exact other-kind ID
            recorder.Reset();
            var mixed = await queries.GetDetailedAsync(
                new(Ingredients: [new("Hop", null), new("Malt", leaf.Id)])
            );
            Assert.True(mixed.IsSuccess);
            Assert.Equal(2, mixed.Value!.TotalRows);
            Assert.Contains(
                mixed.Value.Items,
                x => x.Name == "Saaz Pellet" && x.Ingredient.IngredientKind == "Hop"
            );
            Assert.Contains(
                mixed.Value.Items,
                x => x.Ingredient.CanonicalIngredientId == leaf.Id && x.Amount == 10m
            );
            Assert.DoesNotContain(
                mixed.Value.Items,
                x => x.Ingredient.CanonicalIngredientId == graph.Canonical.Id
            );
            Assert.DoesNotContain(mixed.Value.Items, x => x.Amount == 8_888m); // Foreign Hop
            Assert.DoesNotContain(mixed.Value.Items, x => x.Amount == 9_999m); // Foreign Malt
            Assert.Single(recorder.Commands);
            Assert.Empty(context.ChangeTracker.Entries());
            Assert.Equal(0, recorder.WriteCount);

            // Overlap and duplicate selections
            recorder.Reset();
            var overlap = await queries.GetDetailedAsync(
                new(Ingredients: [new("Malt", null), new(null, leaf.Id), new("Malt", leaf.Id)])
            );
            Assert.True(overlap.IsSuccess);
            Assert.Equal(2, overlap.Value!.TotalRows);
            var leafItem = Assert.Single(
                overlap.Value.Items,
                x => x.Ingredient.CanonicalIngredientId == leaf.Id
            );
            Assert.Equal(10m, leafItem.Amount); // Amount not doubled!
            Assert.Single(recorder.Commands);
            Assert.Empty(context.ChangeTracker.Entries());
            Assert.Equal(0, recorder.WriteCount);

            // Within-pair mismatch plus valid alternative
            recorder.Reset();
            var mismatch = await queries.GetDetailedAsync(
                new(Ingredients: [new("Hop", leaf.Id), new("Malt", leaf.Id)])
            );
            Assert.True(mismatch.IsSuccess);
            Assert.Equal(1, mismatch.Value!.TotalRows);
            Assert.Equal(
                leaf.Id,
                Assert.Single(mismatch.Value.Items).Ingredient.CanonicalIngredientId
            );
            Assert.Single(recorder.Commands);
            Assert.Empty(context.ChangeTracker.Entries());
            Assert.Equal(0, recorder.WriteCount);

            // Exact-ID / no-descendant semantics (root has no direct packages; packages are on leaf)
            recorder.Reset();
            var parentOnly = await queries.GetDetailedAsync(new(Ingredients: [new(null, root.Id)]));
            Assert.True(parentOnly.IsSuccess);
            Assert.Equal(0, parentOnly.Value!.TotalRows);
            Assert.Empty(parentOnly.Value.Items);
            Assert.Single(recorder.Commands);
            Assert.Empty(context.ChangeTracker.Entries());
            Assert.Equal(0, recorder.WriteCount);

            // Filtered pagination, parity, and HasMore
            recorder.Reset();
            var page1 = await queries.GetDetailedAsync(
                new(Ingredients: [new("Yeast", null)], Offset: 0, Limit: 2)
            );
            Assert.True(page1.IsSuccess);
            Assert.Equal(4, page1.Value!.TotalRows);
            Assert.Equal(2, page1.Value.Items.Count);
            Assert.True(page1.Value.HasMore);
            Assert.Single(recorder.Commands);
            Assert.Empty(context.ChangeTracker.Entries());
            Assert.Equal(0, recorder.WriteCount);

            recorder.Reset();
            var page2 = await queries.GetDetailedAsync(
                new(Ingredients: [new("Yeast", null)], Offset: 2, Limit: 2)
            );
            Assert.True(page2.IsSuccess);
            Assert.Equal(4, page2.Value!.TotalRows);
            Assert.Equal(2, page2.Value.Items.Count);
            Assert.False(page2.Value.HasMore);
            Assert.Empty(
                page1
                    .Value.Items.Select(x => x.InventoryItemId)
                    .Intersect(page2.Value.Items.Select(x => x.InventoryItemId))
            );
            Assert.Single(recorder.Commands);
            Assert.Empty(context.ChangeTracker.Entries());
            Assert.Equal(0, recorder.WriteCount);

            recorder.Reset();
            var beyond = await queries.GetDetailedAsync(
                new(Ingredients: [new("Yeast", null)], Offset: 50, Limit: 50)
            );
            Assert.True(beyond.IsSuccess);
            Assert.Equal(4, beyond.Value!.TotalRows);
            Assert.Empty(beyond.Value.Items);
            Assert.False(beyond.Value.HasMore);
            Assert.Single(recorder.Commands);
            Assert.Empty(context.ChangeTracker.Entries());
            Assert.Equal(0, recorder.WriteCount);
        }

        recorder.Reset();
        await using (var context = CreateContext(recorder))
        {
            using var provider = CreateRepositoryProvider(context);
            await using var scope = provider.CreateAsyncScope();
            var queries = CreateQueries(
                scope.ServiceProvider.GetRequiredService<IInventoryRepository>(),
                scope.ServiceProvider.GetRequiredService<ICanonicalHierarchyRepository>(),
                graph.User.Id
            );
            var common = await queries.GetCommonAsync(new());

            Assert.True(common.IsSuccess);
            var rootBalance = Assert.Single(
                common.Value!.Items,
                x => x.RootIngredient.CanonicalIngredientId == graph.Canonical.Id
            );
            Assert.Equal(5_510m, rootBalance.Amount);
            Assert.Equal(62L, rootBalance.PackageCount);
            var deepBalance = Assert.Single(
                common.Value.Items,
                x => x.RootIngredient.CanonicalIngredientId == root.Id
            );
            Assert.Equal(10m, deepBalance.Amount);
            Assert.Equal(1L, deepBalance.PackageCount);
            var unmappedG = Assert.Single(
                common.Value.Items,
                x => x.RootIngredient.IngredientKind == "Yeast" && x.Unit == "g"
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
                new InventoryBalanceFilter(
                    Ingredients: [new("Yeast", null)],
                    IncludeArchived: true,
                    IncludeEmpty: true
                )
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
