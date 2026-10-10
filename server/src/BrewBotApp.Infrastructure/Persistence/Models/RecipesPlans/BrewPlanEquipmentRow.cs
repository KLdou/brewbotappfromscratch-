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

public sealed class BrewPlanEquipmentRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid BrewPlanId { get; set; }
    public Guid EquipmentId { get; set; }
    public Guid? PowerId { get; set; }
    public string Role { get; set; } = null!;
    public string NameSnapshot { get; set; } = null!;
    public decimal? CapacityMl { get; set; }
    public decimal? WorkingMinMl { get; set; }
    public decimal? WorkingMaxMl { get; set; }
    public decimal? FermentationMaxMl { get; set; }
    public int? Watts { get; set; }
    public decimal? HeatingCPerSecond { get; set; }
    public decimal? BoilOffMlPerHour { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid PlanRevisionId { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public BrewPlanRow BrewPlan { get; set; } = null!;
    public EquipmentRow Equipment { get; set; } = null!;
    public BrewPlanRevisionRow BrewPlanRevision { get; set; } = null!;
    public EquipmentPowerRow? EquipmentPower { get; set; }
    public ICollection<BrewEquipmentUseRow> BrewEquipmentUseItems { get; set; } =
        new List<BrewEquipmentUseRow>();
}
