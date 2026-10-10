using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Persistence.Models.Identity;

public sealed class UserIdentityRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Provider { get; set; } = null!;
    public string ExternalUserId { get; set; } = null!;
    public long? TelegramChatId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public ICollection<ConversationRow> ConversationItems { get; set; } =
        new List<ConversationRow>();
    public ICollection<NotificationDeliveryRow> NotificationDeliveryItems { get; set; } =
        new List<NotificationDeliveryRow>();
}
