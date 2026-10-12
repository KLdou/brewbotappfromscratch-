using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class InventoryReservationReadTests : IClassFixture<PersistentGetFixture>
{
    private readonly PersistentGetFixture fixture;
    private readonly Xunit.Abstractions.ITestOutputHelper output;

    public InventoryReservationReadTests(
        PersistentGetFixture fixture,
        Xunit.Abstractions.ITestOutputHelper output
    )
    {
        this.fixture = fixture;
        this.output = output;
        this.output.WriteLine($"DOTNET_WORKER_PROCESSOR_COUNT={Environment.ProcessorCount}");
    }

    [Fact]
    [Trait("GetScenario", "inventory.reservations")]
    public async Task Reservation_list_is_scoped_to_trusted_owner()
    {
        var queriesA = this.fixture.ReservationQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorderA,
            out var contextA
        );
        var resultA = await queriesA.ListActiveReservationsAsync(new InventoryReservationFilter());

        Assert.True(resultA.IsSuccess);
        var pageA = resultA.Value!;
        // Four active reservations include the planned-kind/null-canonical fallback case.
        Assert.Equal(4, pageA.Items.Count);

        var bound = Assert.Single(
            pageA.Items,
            x => x.Id == ReadFixtureIds.OwnerABoundActiveReservation
        );
        Assert.Equal(1000m, bound.RequiredAmount);
        Assert.Equal(1000m, bound.ReservedAmount);
        Assert.Equal(0m, bound.FulfilledAmount);
        Assert.Equal("g", bound.RequiredUnit);
        Assert.Equal(ReadFixtureIds.OwnerAPilsnerPackage1, bound.InventoryItemId);

        var unbound = Assert.Single(
            pageA.Items,
            x => x.Id == ReadFixtureIds.OwnerAUnboundActiveReservation
        );
        Assert.Equal(100m, unbound.RequiredAmount);
        Assert.Equal(80m, unbound.ReservedAmount);
        Assert.Equal(20m, unbound.FulfilledAmount);
        Assert.Null(unbound.InventoryItemId);

        var expired = Assert.Single(
            pageA.Items,
            x => x.Id == ReadFixtureIds.OwnerAExpiredActiveReservation
        );
        Assert.Equal(500m, expired.RequiredAmount);
        Assert.Equal(500m, expired.ReservedAmount);
        Assert.Equal(ReadFixtureIds.OwnerAPilsnerPackage2, expired.InventoryItemId);

        // Fulfilled reservation must be excluded from active reservations
        Assert.DoesNotContain(pageA.Items, x => x.Id == ReadFixtureIds.OwnerAFulfilledReservation);

        // Owner B's reservation must not be visible to Owner A
        Assert.DoesNotContain(pageA.Items, x => x.Id == ReadFixtureIds.OwnerBReservation);
        Assert.Contains(pageA.Items, x => x.Id == ReadFixtureIds.OwnerAPlannedKindReservation);

        Assert.Equal(2, recorderA.Commands.Count);
        recorderA.AssertZeroMutations();
        Assert.Empty(contextA.ChangeTracker.Entries());

        // Check Owner B's reservation list
        var queriesB = this.fixture.ReservationQueriesFor(
            ReadFixtureIds.OwnerB,
            out var recorderB,
            out var contextB
        );
        var resultB = await queriesB.ListActiveReservationsAsync(new InventoryReservationFilter());

        Assert.True(resultB.IsSuccess);
        var pageB = resultB.Value!;
        var singleB = Assert.Single(pageB.Items);
        Assert.Equal(ReadFixtureIds.OwnerBReservation, singleB.Id);

        Assert.Equal(2, recorderB.Commands.Count);
        recorderB.AssertZeroMutations();
        Assert.Empty(contextB.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "inventory.reservations")]
    public async Task Reservation_list_filters_by_inventory_item()
    {
        var queries = this.fixture.ReservationQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        var result = await queries.ListActiveReservationsAsync(
            new InventoryReservationFilter(InventoryItemId: ReadFixtureIds.OwnerAPilsnerPackage1)
        );

        Assert.True(result.IsSuccess);
        var page = result.Value!;
        var res = Assert.Single(page.Items);
        Assert.Equal(ReadFixtureIds.OwnerABoundActiveReservation, res.Id);
        Assert.Equal(1000m, res.RequiredAmount);
        Assert.Equal(1000m, res.ReservedAmount);
        Assert.Equal(0m, res.FulfilledAmount);
        Assert.Equal(ReadFixtureIds.OwnerAPilsnerPackage1, res.InventoryItemId);

        Assert.Equal(2, recorder.Commands.Count);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "inventory.reservations")]
    public async Task Reservation_list_filters_by_canonical_ingredient()
    {
        var queries = this.fixture.ReservationQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        var result = await queries.ListActiveReservationsAsync(
            new InventoryReservationFilter(
                Ingredients: [new IngredientIdentity("Hop", ReadFixtureIds.SaazHop)]
            )
        );

        Assert.True(result.IsSuccess);
        var page = result.Value!;
        var res = Assert.Single(page.Items);
        Assert.Equal(ReadFixtureIds.OwnerAUnboundActiveReservation, res.Id);
        Assert.Null(res.InventoryItemId);
        Assert.Equal(100m, res.RequiredAmount);
        Assert.Equal(80m, res.ReservedAmount);
        Assert.Equal(20m, res.FulfilledAmount);

        Assert.Equal(2, recorder.Commands.Count);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "inventory.reservations")]
    public async Task Reservation_list_uses_planned_kind_when_canonical_identity_is_null()
    {
        var queries = this.fixture.ReservationQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        var result = await queries.ListActiveReservationsAsync(
            new InventoryReservationFilter(Ingredients: [new IngredientIdentity("Hop", null)])
        );

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Items.Count);
        Assert.Contains(
            result.Value.Items,
            item => item.Id == ReadFixtureIds.OwnerAUnboundActiveReservation
        );
        var planned = Assert.Single(
            result.Value.Items,
            item => item.Id == ReadFixtureIds.OwnerAPlannedKindReservation
        );
        Assert.Null(planned.Ingredient.CanonicalIngredientId);
        Assert.Equal("Hop", planned.Ingredient.IngredientKind);
        Assert.Equal(2, recorder.Commands.Count);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "inventory.reservations")]
    public async Task Reservation_list_supports_paging()
    {
        var queries = this.fixture.ReservationQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var page1 = await queries.ListActiveReservationsAsync(
            new InventoryReservationFilter(Limit: 1, Offset: 0)
        );
        Assert.True(page1.IsSuccess);
        Assert.Single(page1.Value!.Items);
        Assert.True(page1.Value.HasMore);

        recorder.Reset();
        var pageBeyond = await queries.ListActiveReservationsAsync(
            new InventoryReservationFilter(Limit: 1, Offset: 1000)
        );
        Assert.True(pageBeyond.IsSuccess);
        Assert.Empty(pageBeyond.Value!.Items);
        Assert.False(pageBeyond.Value.HasMore);

        Assert.Equal(2, recorder.Commands.Count);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }
}
