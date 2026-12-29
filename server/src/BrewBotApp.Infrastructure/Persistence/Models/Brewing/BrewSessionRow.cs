using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Persistence.Models.Brewing;

public sealed class BrewSessionRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid BrewPlanId { get; set; }
    public string? Name { get; set; }
    public string Status { get; set; } = null!;
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public bool RemindersEnabled { get; set; } = true;
    public Guid? CurrentCalculationId { get; set; }
    public string? InternalNotes { get; set; }
    public string? PublicNotes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public Guid PlanRevisionId { get; set; }
    public Guid? BoilStepId { get; set; }
    public Guid? MashInStepId { get; set; }
    public Guid? MashOutStepId { get; set; }
    public Guid? GravityCheckStepId { get; set; }
    public ICollection<DomainOperationRow> DomainOperationItems { get; set; } =
        new List<DomainOperationRow>();
    public AppUserRow AppUser { get; set; } = null!;
    public BrewPlanRow BrewPlan { get; set; } = null!;
    public BrewCalculationRow? BrewCalculation { get; set; }
    public BrewSessionStepRow? BrewSessionStepByUserIdIdBoilStepId { get; set; }
    public BrewSessionStepRow? BrewSessionStepByUserIdIdMashInStepId { get; set; }
    public BrewSessionStepRow? BrewSessionStepByUserIdIdMashOutStepId { get; set; }
    public BrewSessionStepRow? BrewSessionStepByUserIdIdGravityCheckStepId { get; set; }
    public ICollection<BrewSessionStepRow> BrewSessionStepItems { get; set; } =
        new List<BrewSessionStepRow>();
    public ICollection<BrewIngredientUsageRow> BrewIngredientUsageItems { get; set; } =
        new List<BrewIngredientUsageRow>();
    public ICollection<BrewMeasurementRow> BrewMeasurementItems { get; set; } =
        new List<BrewMeasurementRow>();
    public ICollection<BrewCalculationRow> BrewCalculationItems { get; set; } =
        new List<BrewCalculationRow>();
    public ICollection<BrewEventRow> BrewEventItems { get; set; } = new List<BrewEventRow>();
    public ICollection<BrewEquipmentUseRow> BrewEquipmentUseItems { get; set; } =
        new List<BrewEquipmentUseRow>();
    public ICollection<PackagingEntryRow> PackagingEntryItems { get; set; } =
        new List<PackagingEntryRow>();
    public ICollection<ConversationRow> ConversationItems { get; set; } =
        new List<ConversationRow>();
    public ICollection<ConversationMessageRow> ConversationMessageItems { get; set; } =
        new List<ConversationMessageRow>();
    public ICollection<NotificationRow> NotificationByUserIdBrewSessionIdItems { get; set; } =
        new List<NotificationRow>();
    public ICollection<NotificationRow> NotificationByUserIdBrewPlanIdBrewSessionIdItems { get; set; } =
        new List<NotificationRow>();
    public ICollection<BrewSessionShareRow> BrewSessionShareItems { get; set; } =
        new List<BrewSessionShareRow>();
    public ICollection<AssetRow> AssetItems { get; set; } = new List<AssetRow>();
}
