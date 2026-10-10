using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Persistence.Models.Brewing;

public sealed class BrewIngredientUsageRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid BrewSessionId { get; set; }
    public Guid BrewPlanId { get; set; }
    public Guid? PlanIngredientId { get; set; }
    public Guid? InventoryItemId { get; set; }
    public Guid? CanonicalIngredientId { get; set; }
    public string StockMode { get; set; } = null!;
    public Guid? CurrentRevisionId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public Guid PlanRevisionId { get; set; }
    public ICollection<OperationStockLineRow> OperationStockLineItems { get; set; } =
        new List<OperationStockLineRow>();
    public AppUserRow AppUser { get; set; } = null!;
    public InventoryItemRow? InventoryItem { get; set; }
    public CanonicalIngredientRow? CanonicalIngredient { get; set; }
    public BrewSessionRow BrewSession { get; set; } = null!;
    public BrewPlanIngredientRow? BrewPlanIngredient { get; set; }
    public BrewUsageRevisionRow? BrewUsageRevision { get; set; }
    public ICollection<BrewUsageRevisionRow> BrewUsageRevisionItems { get; set; } =
        new List<BrewUsageRevisionRow>();
    public ICollection<UsageLedgerAllocationRow> UsageLedgerAllocationItems { get; set; } =
        new List<UsageLedgerAllocationRow>();
    public ICollection<BrewEventRow> BrewEventItems { get; set; } = new List<BrewEventRow>();
}
