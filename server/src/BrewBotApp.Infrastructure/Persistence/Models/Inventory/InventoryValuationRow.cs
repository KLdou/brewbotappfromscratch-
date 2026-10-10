using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Persistence.Models.Inventory;

public sealed class InventoryValuationRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid InventoryItemId { get; set; }
    public decimal Price { get; set; }
    public string Currency { get; set; } = null!;
    public decimal BasisAmount { get; set; }
    public string BasisUnit { get; set; } = null!;
    public string Source { get; set; } = null!;
    public Guid OperationId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public ICollection<InventoryItemRow> InventoryItemItems { get; set; } =
        new List<InventoryItemRow>();
    public AppUserRow AppUser { get; set; } = null!;
    public InventoryItemRow InventoryItem { get; set; } = null!;
    public DomainOperationRow DomainOperation { get; set; } = null!;
    public ICollection<BrewUsageRevisionRow> BrewUsageRevisionItems { get; set; } =
        new List<BrewUsageRevisionRow>();
}
