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

public sealed class ReservationEventRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid ReservationId { get; set; }
    public Guid OperationId { get; set; }
    public decimal ReservedDelta { get; set; }
    public decimal FulfilledDelta { get; set; }
    public string Reason { get; set; } = null!;
    public DateTimeOffset CreatedAt { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public InventoryReservationRow InventoryReservation { get; set; } = null!;
    public DomainOperationRow DomainOperation { get; set; } = null!;
}
