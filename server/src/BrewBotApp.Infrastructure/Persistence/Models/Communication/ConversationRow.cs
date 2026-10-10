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

public sealed class ConversationRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid IdentityId { get; set; }
    public string? Title { get; set; }
    public Guid? ActivePlanId { get; set; }
    public Guid? ActiveSessionId { get; set; }
    public string? Summary { get; set; }
    public DateTimeOffset? SummaryAsOf { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public UserIdentityRow UserIdentity { get; set; } = null!;
    public BrewPlanRow? BrewPlan { get; set; }
    public BrewSessionRow? BrewSession { get; set; }
    public ICollection<ConversationMessageRow> ConversationMessageItems { get; set; } =
        new List<ConversationMessageRow>();
    public ICollection<ToolExecutionRow> ToolExecutionItems { get; set; } =
        new List<ToolExecutionRow>();
}
