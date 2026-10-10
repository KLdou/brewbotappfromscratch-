using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Persistence.Models.Communication;

public sealed class TelegramInboxRow
{
    public Guid Id { get; set; }
    public string BotKey { get; set; } = null!;
    public long UpdateId { get; set; }
    public long? TelegramUserId { get; set; }
    public Guid? VerifiedUserId { get; set; }
    public long? ChatId { get; set; }
    public string Status { get; set; } = null!;
    public JsonDocument? RawUpdate { get; set; }
    public DateTimeOffset? LeaseUntil { get; set; }
    public Guid? LeaseOwner { get; set; }
    public int Attempts { get; set; }
    public string? ErrorCode { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public AppUserRow? AppUser { get; set; }
    public ICollection<ConversationMessageRow> ConversationMessageItems { get; set; } =
        new List<ConversationMessageRow>();
}
