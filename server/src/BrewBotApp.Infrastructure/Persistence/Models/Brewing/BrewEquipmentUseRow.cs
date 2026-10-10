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

public sealed class BrewEquipmentUseRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid BrewSessionId { get; set; }
    public Guid BrewPlanId { get; set; }
    public Guid? PlanEquipmentId { get; set; }
    public Guid EquipmentId { get; set; }
    public string Role { get; set; } = null!;
    public string NameSnapshot { get; set; } = null!;
    public decimal? CapacityMl { get; set; }
    public int? Watts { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public Guid? EndEventId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public Guid PlanRevisionId { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public EquipmentRow Equipment { get; set; } = null!;
    public BrewSessionRow BrewSession { get; set; } = null!;
    public BrewPlanEquipmentRow? BrewPlanEquipment { get; set; }
    public BrewEventRow? BrewEvent { get; set; }
}
