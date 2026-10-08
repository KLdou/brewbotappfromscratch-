using System.Text.Json;
using NpgsqlTypes;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;

namespace BrewBotApp.Infrastructure.Persistence.Models.Identity;

public sealed class OperationPlanImpactRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid OperationId { get; set; }
    public Guid ReservationId { get; set; }
    public decimal ReservedReduction { get; set; }
    public decimal ResultingDeficit { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public DomainOperationRow DomainOperation { get; set; } = null!;
    public InventoryReservationRow InventoryReservation { get; set; } = null!;
}
