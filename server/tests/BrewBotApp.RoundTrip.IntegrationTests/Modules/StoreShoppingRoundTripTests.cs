using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using BrewBotApp.RoundTrip.IntegrationTests.Postgres;
using BrewBotApp.TestSupport.Fixtures;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BrewBotApp.RoundTrip.IntegrationTests.Modules;

public sealed class StoreShoppingRoundTripTests
{
    [Fact]
    public async Task Store_and_shopping_graph_round_trips()
    {
        await using var database = await OwnedRoundTripDatabase.CreateAsync();
        var graph = StoreShoppingGraph.Create();
        await using (var write = database.CreateContext())
        {
            await database.AssertRuntimeIdentityAsync(write);
            await new EfUnitOfWork(write, TimeProvider.System).ExecuteAsync<object?>(
                (_, _) =>
                {
                    write.AppUsers.Add(graph.User);
                    write.Set<StoreRow>().Add(graph.Store);
                    write.Set<StoreOfferRow>().Add(graph.Offer);
                    write.Set<StoreOfferHistoryRow>().Add(graph.History);
                    write.Set<StoreDeliveryRuleRow>().Add(graph.Delivery);
                    write.Set<ShoppingListRow>().Add(graph.List);
                    write.Set<ShoppingListItemRow>().Add(graph.Item);
                    return Task.FromResult<object?>(null);
                }
            );
        }

        await using var read = database.CreateContext();
        await database.AssertRuntimeIdentityAsync(read);
        var offer = await read.Set<StoreOfferRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.Store)
            .Include(row => row.StoreOfferHistoryItems)
            .SingleAsync(row => row.Id == graph.Offer.Id);
        Assert.Equal("Local brewing shop", offer.Store.Name);
        Assert.Equal("Unmapped", offer.MappingStatus);
        Assert.Null(offer.CanonicalIngredientId);
        Assert.Equal("Commercial Pilsner malt, unmapped", offer.OriginalName);
        Assert.Equal(3.9900m, offer.CurrentPrice);
        Assert.Equal(4.25m, offer.StoreOfferHistoryItems.Single().CurrentPrice);
        var delivery = await read.Set<StoreDeliveryRuleRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.Delivery.Id);
        Assert.False(delivery.IsActive);
        Assert.Equal(2.5m, delivery.DeliveryPrice);
        var item = await read.Set<ShoppingListItemRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.ShoppingList)
            .Include(row => row.StoreOffer)
            .SingleAsync(row => row.Id == graph.Item.Id);
        Assert.Equal(2_500.125m, item.RequiredAmount);
        Assert.Equal(graph.List.Id, item.ShoppingList.Id);
        Assert.Equal(graph.Offer.Id, item.StoreOffer!.Id);
        Assert.Null(item.CanonicalIngredientId);
        Assert.Equal(
            "Open",
            (
                await read.Set<ShoppingListRow>()
                    .AsNoTracking()
                    .SingleAsync(row => row.Id == graph.List.Id)
            ).Status
        );
        Assert.Equal(
            "roundtrip-store",
            (
                await read.Set<StoreRow>()
                    .AsNoTracking()
                    .SingleAsync(row => row.Id == graph.Store.Id)
            ).Key
        );
    }
}
