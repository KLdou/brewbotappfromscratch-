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

public sealed class ToolExecutionRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid? ConversationId { get; set; }
    public Guid? MessageId { get; set; }
    public Guid? OperationId { get; set; }
    public string ToolName { get; set; } = null!;
    public JsonDocument? Arguments { get; set; }
    public JsonDocument? Result { get; set; }
    public string Status { get; set; } = null!;
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public string? ErrorCode { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public ConversationRow? Conversation { get; set; }
    public ConversationMessageRow? ConversationMessage { get; set; }
    public DomainOperationRow? DomainOperation { get; set; }
}
