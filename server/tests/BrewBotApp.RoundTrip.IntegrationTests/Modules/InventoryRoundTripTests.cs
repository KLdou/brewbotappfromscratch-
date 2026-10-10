using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.RoundTrip.IntegrationTests.Postgres;
using BrewBotApp.TestSupport.Fixtures;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BrewBotApp.RoundTrip.IntegrationTests.Modules;

public sealed class InventoryRoundTripTests
{
    [Fact]
    public async Task Inventory_ledger_graph_round_trips()
    {
        await using var database = await OwnedRoundTripDatabase.CreateAsync();
        var graph = InventoryGraph.Create();
        await using (var write = database.CreateContext())
        {
            await database.AssertRuntimeIdentityAsync(write);
            await new EfUnitOfWork(write, TimeProvider.System).ExecuteAsync<object?>(
                async (scope, token) =>
                {
                    write.AppUsers.Add(graph.User);
                    write.Set<DomainOperationRow>().Add(graph.Operation);
                    write.Set<RecipeRow>().Add(graph.PlanGraph.Recipe);
                    write.Set<RecipeVersionRow>().Add(graph.PlanGraph.RecipeVersion);
                    write.Set<CanonicalIngredientRow>().Add(graph.Canonical);
                    write.BrewPlans.Add(graph.Plan);
                    await scope.FlushAsync(token);

                    graph.PlanGraph.Recipe.CurrentVersionId = graph.PlanGraph.RecipeVersion.Id;
                    graph.PlanGraph.Revision.BrewPlan = graph.Plan;
                    write.Set<BrewPlanRevisionRow>().Add(graph.PlanGraph.Revision);
                    await scope.FlushAsync(token);

                    write.Set<BrewPlanIngredientRow>().Add(graph.PlanIngredient);
                    write.Set<InventoryItemRow>().Add(graph.Item);
                    write.Set<InventoryValuationRow>().Add(graph.Valuation);
                    write.Set<InventoryTransactionRow>().Add(graph.Transaction);
                    write.Set<InventoryReservationRow>().Add(graph.Reservation);
                    write.Set<ReservationEventRow>().Add(graph.ReservationEvent);
                    write.Set<InventoryMappingEventRow>().Add(graph.Mapping);
                    write.Set<IngredientStockPolicyRow>().Add(graph.StockPolicy);
                    write.Set<OperationStockLineRow>().Add(graph.OperationLine);
                    write.Set<OperationPlanImpactRow>().Add(graph.PlanImpact);
                    write.Set<DomainAuditRow>().Add(graph.Audit);
                    write.Set<OperationExpectationRow>().Add(graph.Expectation);
                    await scope.FlushAsync(token);

                    graph.Item.CurrentValuationId = graph.Valuation.Id;
                    await scope.FlushAsync(token);
                    return null;
                }
            );
        }

        await using var read = database.CreateContext();
        await database.AssertRuntimeIdentityAsync(read);
        var item = await read.Set<InventoryItemRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.CanonicalIngredient)
            .Include(row => row.InventoryValuation)
            .Include(row => row.InventoryTransactionItems)
            .Include(row => row.InventoryReservationItems)
            .Include(row => row.InventoryMappingEventItems)
                .ThenInclude(mapping => mapping.CanonicalIngredientByOldCanonicalId)
            .Include(row => row.InventoryMappingEventItems)
                .ThenInclude(mapping => mapping.CanonicalIngredientByNewCanonicalId)
            .SingleAsync(row => row.Id == graph.Item.Id);
        Assert.Equal(4_900m, item.CurrentAmount);
        Assert.Equal(new DateOnly(2026, 9, 1), item.PurchasedOn);
        Assert.Equal("Pilsner", item.CanonicalIngredient!.Name);
        Assert.Equal(graph.Valuation.Id, item.InventoryValuation!.Id);
        Assert.Equal(12.3456m, item.InventoryValuation.Price);
        Assert.Equal(5_000m, item.InventoryTransactionItems.Single().AmountDelta);
        Assert.Equal(graph.Reservation.Id, item.InventoryReservationItems.Single().Id);
        var mapped = item.InventoryMappingEventItems.Single();
        Assert.Equal("Pilsner", mapped.CanonicalIngredientByOldCanonicalId!.Name);
        Assert.Equal("Pilsner", mapped.CanonicalIngredientByNewCanonicalId!.Name);
        Assert.Same(
            mapped.CanonicalIngredientByOldCanonicalId,
            mapped.CanonicalIngredientByNewCanonicalId
        );

        var operation = await read.Set<DomainOperationRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.Operation.Id);
        Assert.Equal(graph.User.Id, operation.UserId);
        Assert.Equal("CreateRecipeAndPlanFixture", operation.Kind);
        Assert.Equal(graph.Operation.IdempotencyKey, operation.IdempotencyKey);
        Assert.Equal(new string('a', 64), operation.RequestHash);
        Assert.Equal("Committed", operation.Status);
        Assert.Null(operation.TargetPlanId);
        Assert.Null(operation.TargetSessionId);
        Assert.Null(operation.CandidateRecipeVersionId);
        Assert.Null(operation.CandidateMeasurementRevisionId);
        Assert.Null(operation.CandidateUsageRevisionId);
        Assert.Equal(graph.Operation.CommittedAt, operation.CommittedAt);
        Assert.Null(operation.ErrorCode);

        var reservation = await read.Set<InventoryReservationRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.BrewPlanRevision)
            .Include(row => row.BrewPlanIngredient)
            .Include(row => row.ReservationEventItems)
            .SingleAsync(row => row.Id == graph.Reservation.Id);
        Assert.Equal(1_000m, reservation.RequiredAmount);
        Assert.Equal(graph.PlanGraph.Revision.Id, reservation.BrewPlanRevision.Id);
        Assert.Equal(graph.PlanIngredient.Id, reservation.BrewPlanIngredient.Id);
        Assert.Equal(500m, reservation.ReservationEventItems.Single().ReservedDelta);
        Assert.Equal(
            "Tracked",
            (
                await read.Set<IngredientStockPolicyRow>()
                    .AsNoTracking()
                    .SingleAsync(row => row.Id == graph.StockPolicy.Id)
            ).Mode
        );
        Assert.Equal(
            "PurchaseRecorded",
            (
                await read.Set<DomainAuditRow>()
                    .AsNoTracking()
                    .SingleAsync(row => row.Id == graph.Audit.Id)
            ).Action
        );
        Assert.Equal(
            1,
            (
                await read.Set<OperationExpectationRow>()
                    .AsNoTracking()
                    .SingleAsync(row => row.Id == graph.Expectation.Id)
            ).ExpectedVersion
        );
        Assert.Equal(
            -100m,
            (
                await read.Set<OperationStockLineRow>()
                    .AsNoTracking()
                    .SingleAsync(row => row.Id == graph.OperationLine.Id)
            ).AmountDelta
        );
        Assert.Equal(
            25.5m,
            (
                await read.Set<OperationPlanImpactRow>()
                    .AsNoTracking()
                    .SingleAsync(row => row.Id == graph.PlanImpact.Id)
            ).ResultingDeficit
        );
        Assert.Equal(
            "Purchase",
            (
                await read.Set<InventoryTransactionRow>()
                    .AsNoTracking()
                    .SingleAsync(row => row.Id == graph.Transaction.Id)
            ).Kind
        );
        Assert.Equal(
            12.3456m,
            (
                await read.Set<InventoryValuationRow>()
                    .AsNoTracking()
                    .SingleAsync(row => row.Id == graph.Valuation.Id)
            ).Price
        );
        Assert.Equal(
            2_500.125m,
            (
                await read.Set<BrewPlanIngredientRow>()
                    .AsNoTracking()
                    .SingleAsync(row => row.Id == graph.PlanIngredient.Id)
            ).Amount
        );
    }
}
