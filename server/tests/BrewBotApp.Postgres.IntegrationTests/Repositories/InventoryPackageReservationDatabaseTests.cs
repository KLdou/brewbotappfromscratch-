using System.Data.Common;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Packages;
using BrewBotApp.Application.Inventory.Reservations;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Xunit.Abstractions;

namespace BrewBotApp.Postgres.IntegrationTests.Repositories;

public sealed class InventoryPackageReservationDatabaseTests(
    OwnedPersistenceFixture fixture,
    ITestOutputHelper output
) : IClassFixture<OwnedPersistenceFixture>
{
    private readonly OwnedPersistenceFixture fixture = fixture;
    private readonly ITestOutputHelper output = output;

    private sealed class CommandRecorder : DbCommandInterceptor
    {
        private int totalCommandsCount;
        private int selectCount;
        private int writeCount;
        private readonly List<string> commands = [];

        public int TotalCommandsCount => this.totalCommandsCount;
        public int SelectCount => this.selectCount;
        public int WriteCount => this.writeCount;
        public IReadOnlyList<string> Commands => this.commands;

        public void Reset()
        {
            this.totalCommandsCount = 0;
            this.selectCount = 0;
            this.writeCount = 0;
            this.commands.Clear();
        }

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result
        )
        {
            this.Record(command);
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            this.Record(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override InterceptionResult<object> ScalarExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result
        )
        {
            this.Record(command);
            return base.ScalarExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default
        )
        {
            this.Record(command);
            return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result
        )
        {
            this.Record(command);
            return base.NonQueryExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            this.Record(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void Record(DbCommand command)
        {
            var text = command.CommandText.TrimStart();
            this.commands.Add(text);
            Interlocked.Increment(ref this.totalCommandsCount);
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

    private static void AssertListMetrics(CommandRecorder recorder, BrewBotDbContext context)
    {
        Assert.Equal(2, recorder.TotalCommandsCount);
        Assert.Equal(2, recorder.SelectCount);
        Assert.Equal(0, recorder.WriteCount);
        Assert.Empty(context.ChangeTracker.Entries());
    }

    private static void AssertCardMetrics(CommandRecorder recorder, BrewBotDbContext context)
    {
        Assert.Equal(1, recorder.TotalCommandsCount);
        Assert.Equal(1, recorder.SelectCount);
        Assert.Equal(0, recorder.WriteCount);
        Assert.Empty(context.ChangeTracker.Entries());
    }

    private sealed class TestActor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool HasPermission(ApplicationPermission permission) =>
            permission == ApplicationPermission.InventoryRead;
    }

    [Fact]
    public async Task End_to_end_package_and_reservation_queries_execute_on_real_postgresql()
    {
        this.output.WriteLine($"DOTNET_WORKER_PROCESSOR_COUNT={Environment.ProcessorCount}");

        var graphA = UnitOfWorkDatabaseTests.CreateInventoryGraph();
        // graphA reservation: Active, bound to graphA.Item, 100 fulfilled, 500 reserved, past expiry
        var pastExpiry = new DateTimeOffset(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);
        graphA.Reservation.FulfilledAmount = 100m;
        graphA.Reservation.ReservedAmount = 500m;
        graphA.Reservation.RequiredAmount = 1000m;
        graphA.Reservation.Status = "Active";
        graphA.Reservation.ExpiresAt = pastExpiry;
        await UnitOfWorkDatabaseTests.SeedInventoryGraphAsync(this.fixture, graphA);

        var graphB = UnitOfWorkDatabaseTests.CreateInventoryGraph();
        await UnitOfWorkDatabaseTests.SeedInventoryGraphAsync(this.fixture, graphB);

        var ownerA = graphA.User.Id;
        var ownerB = graphB.User.Id;

        var canonicalMalt = graphA.Canonical;
        var canonicalHop = new CanonicalIngredientRow
        {
            Id = Guid.NewGuid(),
            Kind = "Hop",
            Name = "Saaz",
            CanonicalKey = $"inventory.saaz.{Guid.NewGuid():N}",
            Aliases = [],
            DefaultStockMode = "Tracked",
        };

        // Packages for Owner A (graphA.Item already exists as Pilsner Malt)
        var pkg2 = CreateItem(
            Guid.NewGuid(),
            ownerA,
            "Pilsner Malt Batch 2",
            2500m,
            canonicalMalt.Id,
            "Malt",
            cropYear: 2024,
            manufacturerName: "Weyermann",
            storageLocation: "Warehouse 1"
        );
        var pkgHop = CreateItem(
            Guid.NewGuid(),
            ownerA,
            "Saaz Pellet",
            100m,
            canonicalHop.Id,
            "Hop",
            alphaAcid: 4.5m
        );
        var pkgUnmapped = CreateItem(
            Guid.NewGuid(),
            ownerA,
            "Mystery Additive",
            50m,
            null,
            "Other"
        );
        var pkgEmpty = CreateItem(
            Guid.NewGuid(),
            ownerA,
            "Empty Pilsner",
            0m,
            canonicalMalt.Id,
            "Malt"
        );
        var pkgArchived = CreateItem(
            Guid.NewGuid(),
            ownerA,
            "Archived Malt",
            1000m,
            canonicalMalt.Id,
            "Malt",
            archivedAt: DateTimeOffset.UtcNow
        );
        // Stored kind "Adjunct" differing from canonicalMalt's kind "Malt"
        var pkgKindMismatch = CreateItem(
            Guid.NewGuid(),
            ownerA,
            "Wheat Malt used as Adjunct",
            300m,
            canonicalMalt.Id,
            "Adjunct"
        );

        // Additional plan ingredients for Owner A distinct reservations
        var planIngCanonical = CreatePlanIngredient(
            Guid.NewGuid(),
            ownerA,
            graphA.Plan.Id,
            graphA.PlanGraph.RecipeVersion.Id,
            graphA.PlanGraph.Revision.Id,
            canonicalMalt.Id,
            "Malt",
            2
        );
        var planIngHop = CreatePlanIngredient(
            Guid.NewGuid(),
            ownerA,
            graphA.Plan.Id,
            graphA.PlanGraph.RecipeVersion.Id,
            graphA.PlanGraph.Revision.Id,
            canonicalHop.Id,
            "Hop",
            3
        );
        var planIngFulfilled = CreatePlanIngredient(
            Guid.NewGuid(),
            ownerA,
            graphA.Plan.Id,
            graphA.PlanGraph.RecipeVersion.Id,
            graphA.PlanGraph.Revision.Id,
            canonicalMalt.Id,
            "Malt",
            4
        );
        var planIngCancelled = CreatePlanIngredient(
            Guid.NewGuid(),
            ownerA,
            graphA.Plan.Id,
            graphA.PlanGraph.RecipeVersion.Id,
            graphA.PlanGraph.Revision.Id,
            canonicalMalt.Id,
            "Malt",
            5
        );

        // Additional reservations for Owner A (graphA.Reservation already exists as Active bound to graphA.Item)
        var resActiveCanonical = CreateReservation(
            Guid.NewGuid(),
            ownerA,
            graphA.Plan.Id,
            graphA.PlanGraph.Revision.Id,
            planIngCanonical.Id,
            "Active",
            null,
            canonicalMalt.Id,
            500m,
            500m
        );
        var resActiveHop = CreateReservation(
            Guid.NewGuid(),
            ownerA,
            graphA.Plan.Id,
            graphA.PlanGraph.Revision.Id,
            planIngHop.Id,
            "Active",
            pkgHop.Id,
            canonicalHop.Id,
            50m,
            50m
        );
        var resFulfilled = CreateReservation(
            Guid.NewGuid(),
            ownerA,
            graphA.Plan.Id,
            graphA.PlanGraph.Revision.Id,
            planIngFulfilled.Id,
            "Fulfilled",
            graphA.Item.Id,
            canonicalMalt.Id,
            500m,
            0m,
            fulfilledAmount: 500m
        );
        var resCancelled = CreateReservation(
            Guid.NewGuid(),
            ownerA,
            graphA.Plan.Id,
            graphA.PlanGraph.Revision.Id,
            planIngCancelled.Id,
            "Cancelled",
            graphA.Item.Id,
            canonicalMalt.Id,
            200m,
            0m
        );

        await using (var seed = this.fixture.CreateRuntimeContext())
        {
            seed.CanonicalIngredients.Add(canonicalHop);
            seed.InventoryItems.AddRange(
                pkg2,
                pkgHop,
                pkgUnmapped,
                pkgEmpty,
                pkgArchived,
                pkgKindMismatch
            );
            seed.Set<BrewPlanIngredientRow>()
                .AddRange(planIngCanonical, planIngHop, planIngFulfilled, planIngCancelled);
            seed.Set<InventoryReservationRow>()
                .AddRange(resActiveCanonical, resActiveHop, resFulfilled, resCancelled);
            await seed.SaveChangesAsync();
        }

        var recorder = new CommandRecorder();
        await using var context = this.CreateContext(recorder);
        using var provider = CreateRepositoryProvider(context);
        await using var scope = provider.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IInventoryRepository>();

        var packageQueries = new InventoryPackageQueries(repo, new TestActor(ownerA));
        var reservationQueries = new InventoryReservationQueries(repo, new TestActor(ownerA));

        // 1. ListPackagesAsync: Baseline
        recorder.Reset();
        var allPackages = await packageQueries.ListPackagesAsync(new InventoryPackageFilter());
        Assert.True(allPackages.IsSuccess);
        AssertListMetrics(recorder, context);
        var pkgPage = allPackages.Value!;
        // Expected non-archived Owner A packages: graphA.Item, pkg2, pkgHop, pkgUnmapped, pkgEmpty, pkgKindMismatch (6 items)
        Assert.Equal(6, pkgPage.TotalRows);
        Assert.Equal(6, pkgPage.Items.Count);
        Assert.False(pkgPage.HasMore);
        Assert.Contains(pkgPage.Items, x => x.Id == graphA.Item.Id);
        Assert.Contains(pkgPage.Items, x => x.Id == pkg2.Id);
        Assert.Contains(pkgPage.Items, x => x.Id == pkgHop.Id);
        Assert.Contains(pkgPage.Items, x => x.Id == pkgUnmapped.Id);
        Assert.Contains(pkgPage.Items, x => x.Id == pkgEmpty.Id);
        Assert.Contains(pkgPage.Items, x => x.Id == pkgKindMismatch.Id);
        Assert.DoesNotContain(pkgPage.Items, x => x.Id == pkgArchived.Id);
        Assert.DoesNotContain(pkgPage.Items, x => x.Id == graphB.Item.Id);

        // 2. ListPackagesAsync: Positive AND filter (CanonicalId AND Kind)
        recorder.Reset();
        var positiveCombined = await packageQueries.ListPackagesAsync(
            new InventoryPackageFilter(
                CanonicalIngredientId: canonicalMalt.Id,
                IngredientKind: "Malt"
            )
        );
        Assert.True(positiveCombined.IsSuccess);
        AssertListMetrics(recorder, context);
        Assert.Equal(3, positiveCombined.Value!.TotalRows); // graphA.Item, pkg2, pkgEmpty
        Assert.Equal(3, positiveCombined.Value.Items.Count);
        Assert.DoesNotContain(positiveCombined.Value.Items, x => x.Id == pkgKindMismatch.Id);

        // Conflicting AND filter (CanonicalId=canonicalMalt AND Kind=Hop) -> TotalRows=0 and empty Items
        recorder.Reset();
        var conflictingCombined = await packageQueries.ListPackagesAsync(
            new InventoryPackageFilter(
                CanonicalIngredientId: canonicalMalt.Id,
                IngredientKind: "Hop"
            )
        );
        Assert.True(conflictingCombined.IsSuccess);
        AssertListMetrics(recorder, context);
        Assert.Equal(0, conflictingCombined.Value!.TotalRows);
        Assert.Empty(conflictingCombined.Value.Items);
        Assert.False(conflictingCombined.Value.HasMore);

        // 3. Stored package Kind when linked canonical Kind differs
        recorder.Reset();
        var kindMismatchResult = await packageQueries.ListPackagesAsync(
            new InventoryPackageFilter(IngredientKind: "Adjunct")
        );
        Assert.True(kindMismatchResult.IsSuccess);
        AssertListMetrics(recorder, context);
        Assert.Equal(1, kindMismatchResult.Value!.TotalRows);
        var mismatchItem = Assert.Single(kindMismatchResult.Value.Items);
        Assert.Equal(pkgKindMismatch.Id, mismatchItem.Id);
        Assert.Equal("Adjunct", mismatchItem.IngredientKind);
        Assert.Equal(canonicalMalt.Id, mismatchItem.CanonicalIngredientId);
        Assert.Equal(canonicalMalt.Name, mismatchItem.CanonicalName);

        // Positive AND with mismatch kind
        recorder.Reset();
        var mismatchCombined = await packageQueries.ListPackagesAsync(
            new InventoryPackageFilter(
                CanonicalIngredientId: canonicalMalt.Id,
                IngredientKind: "Adjunct"
            )
        );
        Assert.True(mismatchCombined.IsSuccess);
        AssertListMetrics(recorder, context);
        Assert.Equal(1, mismatchCombined.Value!.TotalRows);
        Assert.Equal(pkgKindMismatch.Id, Assert.Single(mismatchCombined.Value.Items).Id);

        // 4. ListPackagesAsync: Pagination and beyond-end
        recorder.Reset();
        var maltPage1 = await packageQueries.ListPackagesAsync(
            new InventoryPackageFilter(
                CanonicalIngredientId: canonicalMalt.Id,
                IngredientKind: "Malt",
                Offset: 0,
                Limit: 2
            )
        );
        Assert.True(maltPage1.IsSuccess);
        AssertListMetrics(recorder, context);
        Assert.Equal(3, maltPage1.Value!.TotalRows);
        Assert.Equal(2, maltPage1.Value.Items.Count);
        Assert.True(maltPage1.Value.HasMore);

        recorder.Reset();
        var maltPage2 = await packageQueries.ListPackagesAsync(
            new InventoryPackageFilter(
                CanonicalIngredientId: canonicalMalt.Id,
                IngredientKind: "Malt",
                Offset: 2,
                Limit: 2
            )
        );
        Assert.True(maltPage2.IsSuccess);
        AssertListMetrics(recorder, context);
        Assert.Equal(3, maltPage2.Value!.TotalRows);
        Assert.Single(maltPage2.Value.Items);
        Assert.False(maltPage2.Value.HasMore);

        // Beyond end pagination
        recorder.Reset();
        var maltBeyond = await packageQueries.ListPackagesAsync(
            new InventoryPackageFilter(
                CanonicalIngredientId: canonicalMalt.Id,
                IngredientKind: "Malt",
                Offset: 100,
                Limit: 50
            )
        );
        Assert.True(maltBeyond.IsSuccess);
        AssertListMetrics(recorder, context);
        Assert.Equal(3, maltBeyond.Value!.TotalRows);
        Assert.Empty(maltBeyond.Value.Items);
        Assert.False(maltBeyond.Value.HasMore);

        // IncludeArchived = true
        recorder.Reset();
        var withArchived = await packageQueries.ListPackagesAsync(
            new InventoryPackageFilter(IncludeArchived: true)
        );
        Assert.True(withArchived.IsSuccess);
        AssertListMetrics(recorder, context);
        Assert.Equal(7, withArchived.Value!.TotalRows);
        Assert.Contains(withArchived.Value.Items, x => x.Id == pkgArchived.Id);

        // 5. GetPackageAsync: Card queries and NotFound parity
        recorder.Reset();
        var card = await packageQueries.GetPackageAsync(new InventoryPackageQuery(graphA.Item.Id));
        Assert.True(card.IsSuccess);
        AssertCardMetrics(recorder, context);
        var details = card.Value!;
        Assert.Equal(graphA.Item.Id, details.Package.Id);
        Assert.Equal(graphA.Item.InitialAmount, details.InitialAmount);
        Assert.Equal(canonicalMalt.Id, details.Package.CanonicalIngredientId);
        Assert.Equal(canonicalMalt.Name, details.Package.CanonicalName);

        // Distinct properties for two packages of the same canonical ingredient
        recorder.Reset();
        var cardPkg2 = await packageQueries.GetPackageAsync(new InventoryPackageQuery(pkg2.Id));
        Assert.True(cardPkg2.IsSuccess);
        AssertCardMetrics(recorder, context);
        Assert.Equal(2024, cardPkg2.Value!.CropYear);
        Assert.Equal("Weyermann", cardPkg2.Value.ManufacturerName);
        Assert.Equal("Warehouse 1", cardPkg2.Value.StorageLocation);

        recorder.Reset();
        var cardEmpty = await packageQueries.GetPackageAsync(
            new InventoryPackageQuery(pkgEmpty.Id)
        );
        Assert.True(cardEmpty.IsSuccess);
        AssertCardMetrics(recorder, context);
        Assert.Null(cardEmpty.Value!.CropYear);
        Assert.Null(cardEmpty.Value.ManufacturerName);
        Assert.Null(cardEmpty.Value.StorageLocation);
        Assert.NotEqual(cardPkg2.Value.CropYear, cardEmpty.Value.CropYear);
        Assert.NotEqual(cardPkg2.Value.ManufacturerName, cardEmpty.Value.ManufacturerName);

        // Random missing package card -> NotFound with null Field
        recorder.Reset();
        var randomMissing = await packageQueries.GetPackageAsync(
            new InventoryPackageQuery(Guid.NewGuid())
        );
        Assert.False(randomMissing.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, randomMissing.Error!.Kind);
        Assert.Null(randomMissing.Error.Field);
        Assert.Null(randomMissing.Value);
        AssertCardMetrics(recorder, context);

        // Foreign package card -> NotFound with null Field parity
        recorder.Reset();
        var foreignCard = await packageQueries.GetPackageAsync(
            new InventoryPackageQuery(graphB.Item.Id)
        );
        Assert.False(foreignCard.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, foreignCard.Error!.Kind);
        Assert.Null(foreignCard.Error.Field);
        Assert.Null(foreignCard.Value);
        AssertCardMetrics(recorder, context);

        // Archived package card without flag -> NotFound with null Field parity
        recorder.Reset();
        var hiddenArchived = await packageQueries.GetPackageAsync(
            new InventoryPackageQuery(pkgArchived.Id, IncludeArchived: false)
        );
        Assert.False(hiddenArchived.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, hiddenArchived.Error!.Kind);
        Assert.Null(hiddenArchived.Error.Field);
        Assert.Null(hiddenArchived.Value);
        AssertCardMetrics(recorder, context);

        // Archived package card with flag -> Success
        recorder.Reset();
        var revealedArchived = await packageQueries.GetPackageAsync(
            new InventoryPackageQuery(pkgArchived.Id, IncludeArchived: true)
        );
        Assert.True(revealedArchived.IsSuccess);
        AssertCardMetrics(recorder, context);
        Assert.Equal(pkgArchived.Id, revealedArchived.Value!.Package.Id);

        // 6. ListActiveReservationsAsync: Baseline & graphA active reservation preservation
        recorder.Reset();
        var allRes = await reservationQueries.ListActiveReservationsAsync(
            new InventoryReservationFilter()
        );
        Assert.True(allRes.IsSuccess);
        AssertListMetrics(recorder, context);
        var resPage = allRes.Value!;
        // Expected Active reservations for Owner A: graphA.Reservation, resActiveCanonical, resActiveHop (3 items)
        Assert.Equal(3, resPage.TotalRows);
        Assert.Equal(3, resPage.Items.Count);
        Assert.False(resPage.HasMore);
        Assert.Contains(resPage.Items, x => x.Id == graphA.Reservation.Id);
        Assert.Contains(resPage.Items, x => x.Id == resActiveCanonical.Id);
        Assert.Contains(resPage.Items, x => x.Id == resActiveHop.Id);
        Assert.DoesNotContain(resPage.Items, x => x.Id == resFulfilled.Id);
        Assert.DoesNotContain(resPage.Items, x => x.Id == resCancelled.Id);
        Assert.DoesNotContain(resPage.Items, x => x.Id == graphB.Reservation.Id);

        // Verify graphA reservation values preserved unchanged (no second subtraction, no read-time expiry)
        var graphARes = resPage.Items.Single(x => x.Id == graphA.Reservation.Id);
        Assert.Equal(100m, graphARes.FulfilledAmount);
        Assert.Equal(500m, graphARes.ReservedAmount);
        Assert.Equal(1000m, graphARes.RequiredAmount);
        Assert.Equal(pastExpiry, graphARes.ExpiresAt);
        Assert.Equal(graphA.Item.Id, graphARes.InventoryItemId);
        Assert.Equal(canonicalMalt.Id, graphARes.CanonicalIngredientId);

        // 7. ListActiveReservationsAsync: Combined filters (positive AND, conflicting AND)
        recorder.Reset();
        var byItem = await reservationQueries.ListActiveReservationsAsync(
            new InventoryReservationFilter(InventoryItemId: graphA.Item.Id)
        );
        Assert.True(byItem.IsSuccess);
        AssertListMetrics(recorder, context);
        Assert.Equal(1, byItem.Value!.TotalRows);
        Assert.Equal(graphA.Reservation.Id, Assert.Single(byItem.Value.Items).Id);

        recorder.Reset();
        var byCanonical = await reservationQueries.ListActiveReservationsAsync(
            new InventoryReservationFilter(CanonicalIngredientId: canonicalMalt.Id)
        );
        Assert.True(byCanonical.IsSuccess);
        AssertListMetrics(recorder, context);
        Assert.Equal(2, byCanonical.Value!.TotalRows);
        Assert.Contains(byCanonical.Value.Items, x => x.InventoryItemId == graphA.Item.Id);
        Assert.Contains(byCanonical.Value.Items, x => x.InventoryItemId == null);

        // Positive combined AND
        recorder.Reset();
        var resPositiveCombined = await reservationQueries.ListActiveReservationsAsync(
            new InventoryReservationFilter(
                InventoryItemId: graphA.Item.Id,
                CanonicalIngredientId: canonicalMalt.Id
            )
        );
        Assert.True(resPositiveCombined.IsSuccess);
        AssertListMetrics(recorder, context);
        Assert.Equal(1, resPositiveCombined.Value!.TotalRows);
        Assert.Equal(graphA.Reservation.Id, Assert.Single(resPositiveCombined.Value.Items).Id);

        // Conflicting combined AND -> TotalRows=0 and empty Items
        recorder.Reset();
        var resConflictingCombined = await reservationQueries.ListActiveReservationsAsync(
            new InventoryReservationFilter(
                InventoryItemId: graphA.Item.Id,
                CanonicalIngredientId: canonicalHop.Id
            )
        );
        Assert.True(resConflictingCombined.IsSuccess);
        AssertListMetrics(recorder, context);
        Assert.Equal(0, resConflictingCombined.Value!.TotalRows);
        Assert.Empty(resConflictingCombined.Value.Items);
        Assert.False(resConflictingCombined.Value.HasMore);

        // 8. ListActiveReservationsAsync: Pagination, no overlap, beyond-end
        recorder.Reset();
        var resPage1 = await reservationQueries.ListActiveReservationsAsync(
            new InventoryReservationFilter(Offset: 0, Limit: 1)
        );
        Assert.True(resPage1.IsSuccess);
        AssertListMetrics(recorder, context);
        Assert.Equal(3, resPage1.Value!.TotalRows);
        Assert.Single(resPage1.Value.Items);
        Assert.True(resPage1.Value.HasMore);
        var resItem1 = resPage1.Value.Items[0];

        recorder.Reset();
        var resPage2 = await reservationQueries.ListActiveReservationsAsync(
            new InventoryReservationFilter(Offset: 1, Limit: 1)
        );
        Assert.True(resPage2.IsSuccess);
        AssertListMetrics(recorder, context);
        Assert.Equal(3, resPage2.Value!.TotalRows);
        Assert.Single(resPage2.Value.Items);
        Assert.True(resPage2.Value.HasMore);
        var resItem2 = resPage2.Value.Items[0];

        recorder.Reset();
        var resPage3 = await reservationQueries.ListActiveReservationsAsync(
            new InventoryReservationFilter(Offset: 2, Limit: 1)
        );
        Assert.True(resPage3.IsSuccess);
        AssertListMetrics(recorder, context);
        Assert.Equal(3, resPage3.Value!.TotalRows);
        Assert.Single(resPage3.Value.Items);
        Assert.False(resPage3.Value.HasMore);
        var resItem3 = resPage3.Value.Items[0];

        // Assert no overlap across pages
        Assert.NotEqual(resItem1.Id, resItem2.Id);
        Assert.NotEqual(resItem2.Id, resItem3.Id);
        Assert.NotEqual(resItem1.Id, resItem3.Id);

        // Beyond end pagination
        recorder.Reset();
        var resBeyond = await reservationQueries.ListActiveReservationsAsync(
            new InventoryReservationFilter(Offset: int.MaxValue, Limit: 50)
        );
        Assert.True(resBeyond.IsSuccess);
        AssertListMetrics(recorder, context);
        Assert.Equal(3, resBeyond.Value!.TotalRows);
        Assert.Empty(resBeyond.Value.Items);
        Assert.False(resBeyond.Value.HasMore);
    }

    private BrewBotDbContext CreateContext(CommandRecorder recorder)
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(this.fixture.Lease.RuntimeDataSource)
            .AddInterceptors(recorder)
            .Options;
        return new BrewBotDbContext(options);
    }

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
        return services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
    }

    private static InventoryItemRow CreateItem(
        Guid id,
        Guid ownerId,
        string name,
        decimal amount,
        Guid? canonicalId,
        string kind,
        int? cropYear = null,
        decimal? alphaAcid = null,
        string? manufacturerName = null,
        string? storageLocation = null,
        DateTimeOffset? archivedAt = null
    ) =>
        new()
        {
            Id = id,
            UserId = ownerId,
            CanonicalIngredientId = canonicalId,
            OriginalName = name,
            InitialAmount = amount > 0m ? amount : 1000m,
            InitialUnit = "g",
            CurrentAmount = amount,
            IngredientKind = kind,
            CropYear = cropYear,
            AlphaAcidPercent = alphaAcid,
            ManufacturerName = manufacturerName,
            StorageLocation = storageLocation,
            PackageState = "Sealed",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            ConcurrencyVersion = 1,
            ArchivedAt = archivedAt,
        };

    private static BrewPlanIngredientRow CreatePlanIngredient(
        Guid id,
        Guid ownerId,
        Guid planId,
        Guid recipeVersionId,
        Guid revisionId,
        Guid? canonicalId,
        string kind,
        int position
    ) =>
        new()
        {
            Id = id,
            UserId = ownerId,
            BrewPlanId = planId,
            SourceRecipeVersionId = recipeVersionId,
            CanonicalIngredientId = canonicalId,
            OriginalName = $"Plan Ing {position}",
            Amount = 1000m,
            Unit = "g",
            IngredientKind = kind,
            PropertyBasis = "Package",
            StockMode = "Tracked",
            Position = position,
            Stage = "Boil",
            CreatedAt = DateTimeOffset.UtcNow,
            PlanRevisionId = revisionId,
        };

    private static InventoryReservationRow CreateReservation(
        Guid id,
        Guid ownerId,
        Guid planId,
        Guid planRevisionId,
        Guid planIngredientId,
        string status,
        Guid? itemId,
        Guid? canonicalId,
        decimal requiredAmount,
        decimal reservedAmount,
        decimal fulfilledAmount = 0m
    ) =>
        new()
        {
            Id = id,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = planIngredientId,
            InventoryItemId = itemId,
            CanonicalIngredientId = canonicalId,
            Status = status,
            RequiredAmount = requiredAmount,
            RequiredUnit = "g",
            FulfilledAmount = fulfilledAmount,
            ReservedAmount = reservedAmount,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            ConcurrencyVersion = 1,
        };
}
