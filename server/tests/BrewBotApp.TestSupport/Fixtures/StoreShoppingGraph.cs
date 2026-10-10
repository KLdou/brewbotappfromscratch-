using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;

namespace BrewBotApp.TestSupport.Fixtures;

public sealed class StoreShoppingGraph
{
    private StoreShoppingGraph(
        AppUserRow user,
        StoreRow store,
        StoreOfferRow offer,
        StoreOfferHistoryRow history,
        StoreDeliveryRuleRow delivery,
        ShoppingListRow list,
        ShoppingListItemRow item
    )
    {
        User = user;
        Store = store;
        Offer = offer;
        History = history;
        Delivery = delivery;
        List = list;
        Item = item;
    }

    public AppUserRow User { get; }
    public StoreRow Store { get; }
    public StoreOfferRow Offer { get; }
    public StoreOfferHistoryRow History { get; }
    public StoreDeliveryRuleRow Delivery { get; }
    public ShoppingListRow List { get; }
    public ShoppingListItemRow Item { get; }

    public static StoreShoppingGraph Create()
    {
        var userId = Guid.NewGuid();
        var storeId = Guid.NewGuid();
        var offerId = Guid.NewGuid();
        var listId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);
        var user = new AppUserRow
        {
            Id = userId,
            DisplayName = "Store fixture",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var store = new StoreRow
        {
            Id = storeId,
            Key = "roundtrip-store",
            Name = "Local brewing shop",
            BaseUrl = "https://example.invalid",
            DefaultCurrency = "EUR",
            Region = "Minsk",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var offer = new StoreOfferRow
        {
            Id = offerId,
            StoreId = storeId,
            SourceKey = "catalog-unknown-pilsner",
            OriginalName = "Commercial Pilsner malt, unmapped",
            Url = "https://example.invalid/products/pilsner",
            PackageAmount = 1_000m,
            PackageUnit = "g",
            RegularPrice = 4.2500m,
            CurrentPrice = 3.9900m,
            Currency = "EUR",
            InStock = true,
            MappingStatus = "Unmapped",
            MappingConfirmed = false,
            LastSeenAt = now,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var history = new StoreOfferHistoryRow
        {
            Id = Guid.NewGuid(),
            StoreOfferId = offerId,
            ObservedAt = now.AddDays(-1),
            RegularPrice = 4.5m,
            CurrentPrice = 4.25m,
            Currency = "EUR",
            InStock = false,
            CreatedAt = now,
        };
        var delivery = new StoreDeliveryRuleRow
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            SubtotalFrom = 50m,
            SubtotalTo = 100m,
            DeliveryPrice = 2.5m,
            Currency = "EUR",
            IsActive = false,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var list = new ShoppingListRow
        {
            Id = listId,
            UserId = userId,
            Status = "Open",
            Notes = "Keep unknown commercial identity",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var item = new ShoppingListItemRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            ShoppingListId = listId,
            OriginalName = "Commercial Pilsner malt, unmapped",
            RequiredAmount = 2_500.125m,
            RequiredUnit = "g",
            StoreOfferId = offerId,
            PlannedPackageCount = 3,
            Status = "Planned",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };

        return new StoreShoppingGraph(user, store, offer, history, delivery, list, item);
    }
}
