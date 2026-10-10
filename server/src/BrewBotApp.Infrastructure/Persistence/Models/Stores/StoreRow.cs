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

public sealed class StoreRow
{
    public Guid Id { get; set; }
    public string Key { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string BaseUrl { get; set; } = null!;
    public string DefaultCurrency { get; set; } = null!;
    public string? Region { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public ICollection<StoreOfferRow> StoreOfferItems { get; set; } = new List<StoreOfferRow>();
    public ICollection<StoreDeliveryRuleRow> StoreDeliveryRuleItems { get; set; } =
        new List<StoreDeliveryRuleRow>();
}
