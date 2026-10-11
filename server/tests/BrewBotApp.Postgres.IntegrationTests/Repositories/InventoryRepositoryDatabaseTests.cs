using System.Data.Common;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Ingredients;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using BrewBotApp.TestSupport.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Postgres.IntegrationTests.Repositories;

public sealed class InventoryRepositoryDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private sealed class CommandCounterInterceptor : DbCommandInterceptor
    {
        private int selectCount;
        private int writeCount;

        public int SelectCount => this.selectCount;
        public int WriteCount => this.writeCount;

        public void Reset()
        {
            this.selectCount = 0;
            this.writeCount = 0;
        }

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result
        )
        {
            Record(command);
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            Record(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result
        )
        {
            Record(command);
            return base.NonQueryExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            Record(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void Record(DbCommand command)
        {
            var text = command.CommandText.TrimStart();
            if (text.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
            {
                Interlocked.Increment(ref this.selectCount);
            }
            else if (
                text.StartsWith("INSERT", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("UPDATE", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("DELETE", StringComparison.OrdinalIgnoreCase)
            )
            {
                Interlocked.Increment(ref this.writeCount);
            }
        }
    }

    private BrewBotDbContext CreateContextWithInterceptor(CommandCounterInterceptor interceptor)
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(fixture.Lease.RuntimeDataSource)
            .AddInterceptors(interceptor)
            .Options;
        return new BrewBotDbContext(options);
    }

    private static ServiceProvider CreateRepositoryProvider(BrewBotDbContext context)
    {
        var services = new ServiceCollection();
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddScoped<IUnitOfWork>(sp => new EfUnitOfWork(context, TimeProvider.System, sp));
        services.AddScoped<IInventoryRepository, InventoryRepository>();
        return services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
    }

    [Fact]
    public async Task ListPackagesAsync_translates_sql_single_select_no_tracking_and_enforces_owner_isolation_and_filters()
    {
        // 1. Seed graphs for two independent owners
        var graphA = UnitOfWorkDatabaseTests.CreateInventoryGraph();
        var graphB = UnitOfWorkDatabaseTests.CreateInventoryGraph();
        await UnitOfWorkDatabaseTests.SeedInventoryGraphAsync(fixture, graphA);
        await UnitOfWorkDatabaseTests.SeedInventoryGraphAsync(fixture, graphB);

        var ownerA = graphA.User.Id;
        var ownerB = graphB.User.Id;

        // Seed additional packages for ownerA: unmapped open hop package, and an archived package
        var unmappedId = Guid.NewGuid();
        var archivedId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var unmappedItem = new InventoryItemRow
        {
            Id = unmappedId,
            UserId = ownerA,
            CanonicalIngredientId = null,
            OriginalName = "Citra Cryo",
            InitialAmount = 100m,
            InitialUnit = "g",
            CurrentAmount = 80m,
            PackageState = "Open",
            IngredientKind = "Hop",
            CreatedAt = graphA.Item.CreatedAt,
            UpdatedAt = now.AddMinutes(5),
            ArchivedAt = null,
            ConcurrencyVersion = 1,
            AlphaAcidPercent = 24.5m,
        };

        var archivedItem = new InventoryItemRow
        {
            Id = archivedId,
            UserId = ownerA,
            CanonicalIngredientId = graphA.Canonical.Id,
            OriginalName = "Old Pilsner",
            InitialAmount = 5000m,
            InitialUnit = "g",
            CurrentAmount = 0m,
            PackageState = "Open",
            IngredientKind = "Malt",
            CreatedAt = now.AddMinutes(-10),
            UpdatedAt = now.AddMinutes(-5),
            ArchivedAt = now.AddMinutes(-5),
            ConcurrencyVersion = 1,
        };

        await using (var seedExtra = fixture.CreateRuntimeContext())
        {
            seedExtra.InventoryItems.AddRange(unmappedItem, archivedItem);
            await seedExtra.SaveChangesAsync();
        }

        // 2. Query with interceptor
        var interceptor = new CommandCounterInterceptor();
        await using var context = CreateContextWithInterceptor(interceptor);
        await using var provider = CreateRepositoryProvider(context);
        await using var scope = provider.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IInventoryRepository>();

        interceptor.Reset();

        // Query default (excludes archived): should return graphA.Item and unmappedItem (2 items)
        var packagesA = await repository.ListPackagesAsync(ownerA, new InventoryPackageFilter());

        // Verification: single SELECT, zero writes, zero tracked entities
        Assert.Equal(1, interceptor.SelectCount);
        Assert.Equal(0, interceptor.WriteCount);
        Assert.Empty(context.ChangeTracker.Entries());

        // Verification: owner isolation (does not contain ownerB items)
        Assert.Equal(2, packagesA.Count);
        Assert.DoesNotContain(packagesA, x => x.Id == graphB.Item.Id);
        Assert.DoesNotContain(packagesA, x => x.Id == archivedId);

        // Verification: ordering (CreatedAt descending, then Id ascending)
        var packageOrder = new[] { graphA.Item.Id, unmappedId }.OrderBy(id => id).ToArray();
        Assert.Equal(packageOrder, packagesA.Select(package => package.Id));
        for (var offset = 0; offset < packageOrder.Length; offset++)
        {
            interceptor.Reset();
            var page = await repository.ListPackagesAsync(
                ownerA,
                new InventoryPackageFilter(Offset: offset, Limit: 1)
            );
            Assert.Equal(packageOrder[offset], Assert.Single(page).Id);
            Assert.Equal(1, interceptor.SelectCount);
            Assert.Equal(0, interceptor.WriteCount);
            Assert.Empty(context.ChangeTracker.Entries());
        }

        // Verification: nullable left join for CanonicalName
        var unmappedSummary = packagesA.Single(x => x.Id == unmappedId);
        Assert.Null(unmappedSummary.Ingredient.CanonicalIngredientId);
        Assert.Null(unmappedSummary.CanonicalName);
        Assert.Equal("g", unmappedSummary.Unit); // InitialUnit
        Assert.Equal("Open", unmappedSummary.PackageState);
        Assert.Equal(24.5m, unmappedSummary.AlphaAcidPercent);

        var mappedSummary = packagesA.Single(x => x.Id == graphA.Item.Id);
        Assert.Equal(graphA.Canonical.Id, mappedSummary.Ingredient.CanonicalIngredientId);
        Assert.Equal(graphA.Canonical.Name, mappedSummary.CanonicalName);

        // IncludeArchived test
        interceptor.Reset();
        var withArchivedA = await repository.ListPackagesAsync(
            ownerA,
            new InventoryPackageFilter(IncludeArchived: true)
        );
        Assert.Equal(1, interceptor.SelectCount);
        Assert.Equal(3, withArchivedA.Count);
        Assert.Contains(withArchivedA, x => x.Id == archivedId);

        // Kind filter test
        interceptor.Reset();
        var hopPackages = await repository.ListPackagesAsync(
            ownerA,
            new InventoryPackageFilter(Ingredients: [new("Hop", null)])
        );
        Assert.Equal(1, interceptor.SelectCount);
        Assert.Single(hopPackages);
        Assert.Equal(unmappedId, hopPackages[0].Id);

        // Mixed OR filter test (Hop OR Malt)
        interceptor.Reset();
        var orPackages = await repository.ListPackagesAsync(
            ownerA,
            new InventoryPackageFilter(Ingredients: [new("Hop", null), new("Malt", null)])
        );
        Assert.Equal(1, interceptor.SelectCount);
        Assert.Equal(2, orPackages.Count);

        // Overlapping selection test (Malt OR canonicalId) -> mapped package returned once, not duplicated
        interceptor.Reset();
        var overlapPackages = await repository.ListPackagesAsync(
            ownerA,
            new InventoryPackageFilter(
                Ingredients: [new("Malt", null), new(null, graphA.Canonical.Id)]
            )
        );
        Assert.Equal(1, interceptor.SelectCount);
        Assert.Single(overlapPackages);
        Assert.Equal(graphA.Item.Id, overlapPackages[0].Id);

        // Within-pair mismatch (Hop kind with Malt canonical ID) -> 0 results
        interceptor.Reset();
        var mismatchPackages = await repository.ListPackagesAsync(
            ownerA,
            new InventoryPackageFilter(Ingredients: [new("Hop", graphA.Canonical.Id)])
        );
        Assert.Equal(1, interceptor.SelectCount);
        Assert.Empty(mismatchPackages);

        // Owner B query
        interceptor.Reset();
        var packagesB = await repository.ListPackagesAsync(ownerB, new InventoryPackageFilter());
        Assert.Equal(1, interceptor.SelectCount);
        Assert.Single(packagesB);
        Assert.Equal(graphB.Item.Id, packagesB[0].Id);
    }

    [Fact]
    public async Task GetPackageAsync_translates_sql_single_select_projects_details_and_isolates_owners()
    {
        var graphA = UnitOfWorkDatabaseTests.CreateInventoryGraph();
        var graphB = UnitOfWorkDatabaseTests.CreateInventoryGraph();
        await UnitOfWorkDatabaseTests.SeedInventoryGraphAsync(fixture, graphA);
        await UnitOfWorkDatabaseTests.SeedInventoryGraphAsync(fixture, graphB);

        var ownerA = graphA.User.Id;
        var ownerB = graphB.User.Id;

        var interceptor = new CommandCounterInterceptor();
        await using var context = CreateContextWithInterceptor(interceptor);
        await using var provider = CreateRepositoryProvider(context);
        await using var scope = provider.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IInventoryRepository>();

        interceptor.Reset();

        // 1. Get existing package for ownerA
        var detailsA = await repository.GetPackageAsync(ownerA, graphA.Item.Id);

        Assert.Equal(1, interceptor.SelectCount);
        Assert.Equal(0, interceptor.WriteCount);
        Assert.Empty(context.ChangeTracker.Entries());

        Assert.NotNull(detailsA);
        Assert.Equal(graphA.Item.Id, detailsA.Package.Id);
        Assert.Equal(graphA.Canonical.Name, detailsA.Package.CanonicalName);
        Assert.Equal(graphA.Item.InitialAmount, detailsA.InitialAmount);
        Assert.Equal(graphA.Item.InitialUnit, detailsA.Package.Unit);
        Assert.Equal(graphA.Item.ManufacturerName, detailsA.ManufacturerName);
        Assert.Equal(graphA.Item.CountryOfOrigin, detailsA.CountryOfOrigin);

        // 2. Owner isolation: OwnerB requesting OwnerA package returns null without error
        interceptor.Reset();
        var foreign = await repository.GetPackageAsync(ownerB, graphA.Item.Id);
        Assert.Equal(1, interceptor.SelectCount);
        Assert.Null(foreign);

        // 3. Nonexistent package returns null
        interceptor.Reset();
        var notFound = await repository.GetPackageAsync(ownerA, Guid.NewGuid());
        Assert.Equal(1, interceptor.SelectCount);
        Assert.Null(notFound);
    }

    [Fact]
    public async Task ListActiveReservationsAsync_translates_sql_single_select_filters_active_and_canonical_only()
    {
        var graphA = UnitOfWorkDatabaseTests.CreateInventoryGraph();
        var graphB = UnitOfWorkDatabaseTests.CreateInventoryGraph();
        await UnitOfWorkDatabaseTests.SeedInventoryGraphAsync(fixture, graphA);
        await UnitOfWorkDatabaseTests.SeedInventoryGraphAsync(fixture, graphB);

        var ownerA = graphA.User.Id;
        var ownerB = graphB.User.Id;

        // Seed additional reservations for ownerA:
        // 1. Canonical-only active reservation (InventoryItemId = null)
        var canonicalOnlyResId = Guid.NewGuid();
        var fulfilledResId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        // Seed additional reservations for ownerA:
        // 1. Additional plan ingredients for the distinct reservations under uq_inventory_reservation_ingredient
        var planIng2 = new BrewPlanIngredientRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerA,
            BrewPlanId = graphA.Plan.Id,
            SourceRecipeVersionId = graphA.PlanGraph.RecipeVersion.Id,
            CanonicalIngredientId = graphA.Canonical.Id,
            OriginalName = "Extra Malt",
            Amount = 500m,
            Unit = "g",
            IngredientKind = "Malt",
            PropertyBasis = "Package",
            StockMode = "Tracked",
            Position = 1,
            Stage = "Mash",
            CreatedAt = now,
            PlanRevisionId = graphA.PlanGraph.Revision.Id,
        };

        var planIng3 = new BrewPlanIngredientRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerA,
            BrewPlanId = graphA.Plan.Id,
            SourceRecipeVersionId = graphA.PlanGraph.RecipeVersion.Id,
            CanonicalIngredientId = graphA.Canonical.Id,
            OriginalName = "Hop Boil",
            Amount = 1000m,
            Unit = "g",
            IngredientKind = "Hop",
            PropertyBasis = "Package",
            StockMode = "Tracked",
            Position = 2,
            Stage = "Boil",
            CreatedAt = now,
            PlanRevisionId = graphA.PlanGraph.Revision.Id,
        };

        // 2. Canonical-only active reservation (InventoryItemId = null)
        var canonicalOnlyRes = new InventoryReservationRow
        {
            Id = canonicalOnlyResId,
            UserId = ownerA,
            BrewPlanId = graphA.Plan.Id,
            PlanRevisionId = graphA.PlanGraph.Revision.Id,
            PlanIngredientId = planIng2.Id,
            CanonicalIngredientId = graphA.Canonical.Id,
            InventoryItemId = null,
            RequiredAmount = 500m,
            RequiredUnit = "g",
            FulfilledAmount = 100m,
            ReservedAmount = 400m,
            Status = "Active",
            CreatedAt = graphA.Reservation.CreatedAt,
            UpdatedAt = now.AddMinutes(5),
            ConcurrencyVersion = 1,
        };

        // 3. Fulfilled reservation (Status = "Fulfilled", ReservedAmount = 0)
        var fulfilledRes = new InventoryReservationRow
        {
            Id = fulfilledResId,
            UserId = ownerA,
            BrewPlanId = graphA.Plan.Id,
            PlanRevisionId = graphA.PlanGraph.Revision.Id,
            PlanIngredientId = planIng3.Id,
            CanonicalIngredientId = graphA.Canonical.Id,
            InventoryItemId = graphA.Item.Id,
            RequiredAmount = 1000m,
            RequiredUnit = "g",
            FulfilledAmount = 1000m,
            ReservedAmount = 0m,
            Status = "Fulfilled",
            CreatedAt = now.AddMinutes(-5),
            UpdatedAt = now.AddMinutes(-5),
            ConcurrencyVersion = 1,
        };

        await using (var seedRes = fixture.CreateRuntimeContext())
        {
            seedRes.Set<BrewPlanIngredientRow>().AddRange(planIng2, planIng3);
            seedRes.Set<InventoryReservationRow>().AddRange(canonicalOnlyRes, fulfilledRes);
            await seedRes.SaveChangesAsync();
        }

        var interceptor = new CommandCounterInterceptor();
        await using var context = CreateContextWithInterceptor(interceptor);
        await using var provider = CreateRepositoryProvider(context);
        await using var scope = provider.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IInventoryRepository>();

        interceptor.Reset();

        // Query active reservations for ownerA
        var reservationsA = await repository.ListActiveReservationsAsync(
            ownerA,
            new InventoryReservationFilter()
        );

        Assert.Equal(1, interceptor.SelectCount);
        Assert.Equal(0, interceptor.WriteCount);
        Assert.Empty(context.ChangeTracker.Entries());

        // Should return graphA.Reservation and canonicalOnlyRes (2 items), excluding fulfilledRes and ownerB
        Assert.Equal(2, reservationsA.Count);
        Assert.DoesNotContain(reservationsA, x => x.Id == fulfilledResId);
        Assert.DoesNotContain(reservationsA, x => x.Id == graphB.Reservation.Id);

        var reservationOrder = new[] { graphA.Reservation.Id, canonicalOnlyResId }
            .OrderBy(id => id)
            .ToArray();
        Assert.Equal(reservationOrder, reservationsA.Select(reservation => reservation.Id));
        for (var offset = 0; offset < reservationOrder.Length; offset++)
        {
            interceptor.Reset();
            var page = await repository.ListActiveReservationsAsync(
                ownerA,
                new InventoryReservationFilter(Offset: offset, Limit: 1)
            );
            Assert.Equal(reservationOrder[offset], Assert.Single(page).Id);
            Assert.Equal(1, interceptor.SelectCount);
            Assert.Equal(0, interceptor.WriteCount);
            Assert.Empty(context.ChangeTracker.Entries());
        }

        // Verification: canonical-only row has InventoryItemId is null
        var canonicalOnly = reservationsA.Single(x => x.Id == canonicalOnlyResId);
        Assert.Null(canonicalOnly.InventoryItemId);
        Assert.Equal(graphA.Canonical.Id, canonicalOnly.Ingredient.CanonicalIngredientId);
        Assert.Equal(500m, canonicalOnly.RequiredAmount);
        Assert.Equal(100m, canonicalOnly.FulfilledAmount);
        Assert.Equal(400m, canonicalOnly.ReservedAmount);
        Assert.Equal("g", canonicalOnly.RequiredUnit);
        // Verification: bound row has InventoryItemId set
        var bound = reservationsA.Single(x => x.Id == graphA.Reservation.Id);
        Assert.Equal(graphA.Item.Id, bound.InventoryItemId);
        Assert.Equal(graphA.Canonical.Id, bound.Ingredient.CanonicalIngredientId);
        Assert.Equal(graphA.Reservation.ReservedAmount, bound.ReservedAmount);
        Assert.Equal(graphA.Reservation.FulfilledAmount, bound.FulfilledAmount);
        Assert.Equal(graphA.Reservation.RequiredAmount, bound.RequiredAmount);

        // Filter by InventoryItemId
        interceptor.Reset();
        var byPackage = await repository.ListActiveReservationsAsync(
            ownerA,
            new InventoryReservationFilter(InventoryItemId: graphA.Item.Id)
        );
        Assert.Equal(1, interceptor.SelectCount);
        Assert.Single(byPackage);
        Assert.Equal(graphA.Reservation.Id, byPackage[0].Id);

        // Owner B query returns only owner B reservation
        interceptor.Reset();
        var reservationsB = await repository.ListActiveReservationsAsync(
            ownerB,
            new InventoryReservationFilter()
        );
        Assert.Equal(1, interceptor.SelectCount);
        Assert.Single(reservationsB);
        Assert.Equal(graphB.Reservation.Id, reservationsB[0].Id);
    }

    [Fact]
    public async Task Scoped_DI_resolves_IInventoryRepository_and_executes_queries_using_runtime_credentials()
    {
        await using var connection = fixture.Lease.RuntimeDataSource.CreateConnection();
        var builder = new Npgsql.NpgsqlConnectionStringBuilder(connection.ConnectionString);
        Assert.Equal(fixture.Lease.RoleName, builder.Username);

        var services = new ServiceCollection();
        services.AddBrewBotPersistence(connection.ConnectionString);
        services.AddDbContext<BrewBotDbContext>(options =>
            options.UseNpgsql(fixture.Lease.RuntimeDataSource)
        );
        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );

        var graph = UnitOfWorkDatabaseTests.CreateInventoryGraph();
        await UnitOfWorkDatabaseTests.SeedInventoryGraphAsync(fixture, graph);

        await using (var scope = provider.CreateAsyncScope())
        {
            var inventoryRepo = scope.ServiceProvider.GetRequiredService<IInventoryRepository>();
            var itemRepo = scope.ServiceProvider.GetRequiredService<
                IRepository<InventoryItemRow>
            >();
            var resRepo = scope.ServiceProvider.GetRequiredService<
                IRepository<InventoryReservationRow>
            >();
            var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            // Assert repeated resolution within scope returns same instance
            Assert.Same(
                inventoryRepo,
                scope.ServiceProvider.GetRequiredService<IInventoryRepository>()
            );
            Assert.Same(
                itemRepo,
                scope.ServiceProvider.GetRequiredService<IRepository<InventoryItemRow>>()
            );
            Assert.Same(
                resRepo,
                scope.ServiceProvider.GetRequiredService<IRepository<InventoryReservationRow>>()
            );
            Assert.Same(uow, scope.ServiceProvider.GetRequiredService<IUnitOfWork>());

            // Assert GetRepository on UoW returns the identical scoped repository instances
            Assert.Same(itemRepo, uow.GetRepository<InventoryItemRow>());
            Assert.Same(resRepo, uow.GetRepository<InventoryReservationRow>());

            // Execute query through resolved repository
            var packages = await inventoryRepo.ListPackagesAsync(
                graph.User.Id,
                new InventoryPackageFilter()
            );
            Assert.NotEmpty(packages);
            Assert.Contains(packages, x => x.Id == graph.Item.Id);
        }
    }
}
