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

public sealed class InventoryReservationRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid BrewPlanId { get; set; }
    public Guid PlanIngredientId { get; set; }
    public Guid? CanonicalIngredientId { get; set; }
    public Guid? InventoryItemId { get; set; }
    public decimal RequiredAmount { get; set; }
    public string RequiredUnit { get; set; } = null!;
    public decimal FulfilledAmount { get; set; }
    public decimal ReservedAmount { get; set; }
    public string Status { get; set; } = null!;
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public Guid PlanRevisionId { get; set; }
    public ICollection<OperationPlanImpactRow> OperationPlanImpactItems { get; set; } =
        new List<OperationPlanImpactRow>();
    public AppUserRow AppUser { get; set; } = null!;
    public CanonicalIngredientRow? CanonicalIngredient { get; set; }
    public InventoryItemRow? InventoryItem { get; set; }
    public BrewPlanRevisionRow BrewPlanRevision { get; set; } = null!;
    public BrewPlanIngredientRow BrewPlanIngredient { get; set; } = null!;
    public ICollection<ReservationEventRow> ReservationEventItems { get; set; } =
        new List<ReservationEventRow>();
}
