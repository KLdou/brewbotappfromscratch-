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

public sealed class NotificationRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Kind { get; set; } = null!;
    public Guid? BrewPlanId { get; set; }
    public Guid? BrewSessionId { get; set; }
    public Guid? StepId { get; set; }
    public string DeduplicationKey { get; set; } = null!;
    public DateTimeOffset PlannedAt { get; set; }
    public DateTimeOffset? BasisActualStartAt { get; set; }
    public int? DelaySeconds { get; set; }
    public int ScheduleGeneration { get; set; }
    public int? RepeatSeconds { get; set; }
    public string Status { get; set; } = null!;
    public DateTimeOffset? AcknowledgedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public BrewPlanRow? BrewPlan { get; set; }
    public BrewSessionRow? BrewSessionByUserIdBrewSessionId { get; set; }
    public BrewSessionStepRow? BrewSessionStep { get; set; }
    public BrewSessionRow? BrewSessionByUserIdBrewPlanIdBrewSessionId { get; set; }
    public ICollection<NotificationDeliveryItemRow> NotificationDeliveryItemItems { get; set; } =
        new List<NotificationDeliveryItemRow>();
}
