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

public sealed class ConversationMessageRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid ConversationId { get; set; }
    public Guid? InboxId { get; set; }
    public string Role { get; set; } = null!;
    public string Kind { get; set; } = null!;
    public string Text { get; set; } = null!;
    public string? RawTranscript { get; set; }
    public DateTimeOffset? RawTranscriptExpiresAt { get; set; }
    public string? BotKey { get; set; }
    public long? ChatId { get; set; }
    public long? TelegramMessageId { get; set; }
    public Guid? BrewPlanId { get; set; }
    public Guid? BrewSessionId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public ICollection<DomainOperationRow> DomainOperationByUserIdSourceMessageIdItems { get; set; } =
        new List<DomainOperationRow>();
    public ICollection<DomainOperationRow> DomainOperationByUserIdConfirmationSourceMessageIdItems { get; set; } =
        new List<DomainOperationRow>();
    public AppUserRow AppUser { get; set; } = null!;
    public ConversationRow Conversation { get; set; } = null!;
    public TelegramInboxRow? TelegramInbox { get; set; }
    public BrewPlanRow? BrewPlan { get; set; }
    public BrewSessionRow? BrewSession { get; set; }
    public ICollection<ToolExecutionRow> ToolExecutionItems { get; set; } =
        new List<ToolExecutionRow>();
    public ICollection<AnswerSourceRow> AnswerSourceItems { get; set; } =
        new List<AnswerSourceRow>();
    public ICollection<TelegramReplyOutboxRow> TelegramReplyOutboxItems { get; set; } =
        new List<TelegramReplyOutboxRow>();
}
