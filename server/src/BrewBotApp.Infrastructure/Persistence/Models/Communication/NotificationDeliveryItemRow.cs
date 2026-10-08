using System.Text.Json;
using NpgsqlTypes;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;

namespace BrewBotApp.Infrastructure.Persistence.Models.Communication;

public sealed class NotificationDeliveryItemRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid DeliveryId { get; set; }
    public Guid NotificationId { get; set; }
    public int Position { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public NotificationDeliveryRow NotificationDelivery { get; set; } = null!;
    public NotificationRow Notification { get; set; } = null!;
}
