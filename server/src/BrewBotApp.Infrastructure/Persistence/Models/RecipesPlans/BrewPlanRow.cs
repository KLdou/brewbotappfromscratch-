using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;

public sealed class BrewPlanRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid SourceRecipeVersionId { get; set; }
    public string SourceRecipeName { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string Status { get; set; } = null!;
    public DateOnly? ScheduledOn { get; set; }
    public DateTimeOffset? ScheduledAt { get; set; }
    public string? ScheduleTimeZone { get; set; }
    public string SchedulePrecision { get; set; } = null!;
    public DateTimeOffset? FrozenAt { get; set; }
    public Guid? CurrentCalculationId { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public Guid CurrentRevisionId { get; set; }
    public Guid? FrozenRevisionId { get; set; }
    public ICollection<DomainOperationRow> DomainOperationItems { get; set; } =
        new List<DomainOperationRow>();
    public AppUserRow AppUser { get; set; } = null!;
    public RecipeVersionRow RecipeVersion { get; set; } = null!;
    public BrewPlanRevisionRow BrewPlanRevisionByUserIdIdCurrentRevisionId { get; set; } = null!;
    public BrewPlanRevisionRow? BrewPlanRevisionByUserIdIdFrozenRevisionId { get; set; }
    public BrewCalculationRow? BrewCalculation { get; set; }
    public ICollection<BrewPlanEquipmentRow> BrewPlanEquipmentItems { get; set; } =
        new List<BrewPlanEquipmentRow>();
    public ICollection<BrewPlanWaterRow> BrewPlanWaterItems { get; set; } =
        new List<BrewPlanWaterRow>();
    public BrewSessionRow? BrewSessionItem { get; set; }
    public ICollection<BrewCalculationRow> BrewCalculationItems { get; set; } =
        new List<BrewCalculationRow>();
    public ICollection<ConversationRow> ConversationItems { get; set; } =
        new List<ConversationRow>();
    public ICollection<ConversationMessageRow> ConversationMessageItems { get; set; } =
        new List<ConversationMessageRow>();
    public ICollection<NotificationRow> NotificationItems { get; set; } =
        new List<NotificationRow>();
    public ICollection<ShoppingListRow> ShoppingListItems { get; set; } =
        new List<ShoppingListRow>();
    public ICollection<BrewPlanRevisionRow> BrewPlanRevisionItems { get; set; } =
        new List<BrewPlanRevisionRow>();
}
