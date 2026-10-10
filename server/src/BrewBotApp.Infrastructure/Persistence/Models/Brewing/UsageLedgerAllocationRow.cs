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

public sealed class UsageLedgerAllocationRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid UsageId { get; set; }
    public Guid InventoryItemId { get; set; }
    public Guid TransactionId { get; set; }
    public Guid OperationId { get; set; }
    public int LineNumber { get; set; }
    public decimal ConsumedDelta { get; set; }
    public string Kind { get; set; } = null!;
    public Guid? ReversesId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public DomainOperationRow DomainOperation { get; set; } = null!;
    public BrewIngredientUsageRow BrewIngredientUsage { get; set; } = null!;
    public InventoryTransactionRow InventoryTransaction { get; set; } = null!;
    public UsageLedgerAllocationRow? UsageLedgerAllocation { get; set; }
    public ICollection<UsageLedgerAllocationRow> UsageLedgerAllocationItems { get; set; } =
        new List<UsageLedgerAllocationRow>();
}
