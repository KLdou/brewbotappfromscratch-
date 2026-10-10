using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Persistence.Models.Stores;

public sealed class StoreOfferHistoryRow
{
    public Guid Id { get; set; }
    public Guid StoreOfferId { get; set; }
    public DateTimeOffset ObservedAt { get; set; }
    public decimal? RegularPrice { get; set; }
    public decimal? CurrentPrice { get; set; }
    public decimal? PriceWhole { get; set; }
    public decimal? PriceMilled { get; set; }
    public string Currency { get; set; } = null!;
    public bool InStock { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public StoreOfferRow StoreOffer { get; set; } = null!;
}
