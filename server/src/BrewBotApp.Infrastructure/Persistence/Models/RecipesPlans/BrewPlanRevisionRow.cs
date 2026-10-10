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

public sealed class BrewPlanRevisionRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid BrewPlanId { get; set; }
    public Guid SourceRecipeVersionId { get; set; }
    public int RevisionNumber { get; set; }
    public string NameSnapshot { get; set; } = null!;
    public decimal? TargetVolumeMl { get; set; }
    public string? TargetVolumeBasis { get; set; }
    public decimal? TargetOgBrix { get; set; }
    public decimal? TargetFgBrix { get; set; }
    public decimal? TargetAbvPercent { get; set; }
    public decimal? TargetIbu { get; set; }
    public decimal? TargetColorEbc { get; set; }
    public decimal? EfficiencyPercent { get; set; }
    public string? EfficiencyBasis { get; set; }
    public Guid? BeerStyleId { get; set; }
    public Guid? CalculationPolicyId { get; set; }
    public Guid OperationId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public ICollection<BrewPlanRow> BrewPlanByUserIdIdCurrentRevisionIdItems { get; set; } =
        new List<BrewPlanRow>();
    public BrewPlanRow? BrewPlanByUserIdIdFrozenRevisionIdItem { get; set; }
    public ICollection<BrewPlanIngredientRow> BrewPlanIngredientItems { get; set; } =
        new List<BrewPlanIngredientRow>();
    public ICollection<BrewPlanStepRow> BrewPlanStepItems { get; set; } =
        new List<BrewPlanStepRow>();
    public ICollection<BrewPlanEquipmentRow> BrewPlanEquipmentItems { get; set; } =
        new List<BrewPlanEquipmentRow>();
    public ICollection<BrewPlanWaterRow> BrewPlanWaterItems { get; set; } =
        new List<BrewPlanWaterRow>();
    public ICollection<BrewPlanWaterAdditionRow> BrewPlanWaterAdditionItems { get; set; } =
        new List<BrewPlanWaterAdditionRow>();
    public ICollection<InventoryReservationRow> InventoryReservationItems { get; set; } =
        new List<InventoryReservationRow>();
    public ICollection<BrewCalculationRow> BrewCalculationItems { get; set; } =
        new List<BrewCalculationRow>();
    public AppUserRow AppUser { get; set; } = null!;
    public BeerStyleRow? BeerStyle { get; set; }
    public CalculationPolicyRow? CalculationPolicy { get; set; }
    public DomainOperationRow DomainOperation { get; set; } = null!;
    public BrewPlanRow BrewPlan { get; set; } = null!;
}
