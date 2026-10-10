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

public sealed class InventoryTransactionRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid InventoryItemId { get; set; }
    public Guid OperationId { get; set; }
    public int LineNumber { get; set; }
    public string Kind { get; set; } = null!;
    public decimal AmountDelta { get; set; }
    public Guid? CorrectionOfId { get; set; }
    public DateTimeOffset? OccurredAt { get; set; }
    public string Reason { get; set; } = null!;
    public DateTimeOffset CreatedAt { get; set; }
    public ICollection<OperationStockLineRow> OperationStockLineItems { get; set; } =
        new List<OperationStockLineRow>();
    public AppUserRow AppUser { get; set; } = null!;
    public InventoryItemRow InventoryItem { get; set; } = null!;
    public DomainOperationRow DomainOperation { get; set; } = null!;
    public InventoryTransactionRow? InventoryTransaction { get; set; }
    public ICollection<InventoryTransactionRow> InventoryTransactionItems { get; set; } =
        new List<InventoryTransactionRow>();
    public ICollection<UsageLedgerAllocationRow> UsageLedgerAllocationItems { get; set; } =
        new List<UsageLedgerAllocationRow>();
}
