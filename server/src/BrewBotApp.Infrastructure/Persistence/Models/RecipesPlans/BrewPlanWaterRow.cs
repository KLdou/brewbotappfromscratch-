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

public sealed class BrewPlanWaterRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid BrewPlanId { get; set; }
    public string Kind { get; set; } = null!;
    public Guid? WaterProfileId { get; set; }
    public string? SourceName { get; set; }
    public decimal? VolumeMl { get; set; }
    public decimal? SourceCaPpm { get; set; }
    public decimal? SourceMgPpm { get; set; }
    public decimal? SourceNaPpm { get; set; }
    public decimal? SourceClPpm { get; set; }
    public decimal? SourceSo4Ppm { get; set; }
    public decimal? SourceHco3Ppm { get; set; }
    public decimal? SourcePh { get; set; }
    public decimal? TargetCaMinPpm { get; set; }
    public decimal? TargetCaMaxPpm { get; set; }
    public decimal? TargetMgMinPpm { get; set; }
    public decimal? TargetMgMaxPpm { get; set; }
    public decimal? TargetNaMinPpm { get; set; }
    public decimal? TargetNaMaxPpm { get; set; }
    public decimal? TargetClMinPpm { get; set; }
    public decimal? TargetClMaxPpm { get; set; }
    public decimal? TargetSo4MinPpm { get; set; }
    public decimal? TargetSo4MaxPpm { get; set; }
    public decimal? TargetHco3MinPpm { get; set; }
    public decimal? TargetHco3MaxPpm { get; set; }
    public decimal? PredictedCaPpm { get; set; }
    public decimal? PredictedMgPpm { get; set; }
    public decimal? PredictedNaPpm { get; set; }
    public decimal? PredictedClPpm { get; set; }
    public decimal? PredictedSo4Ppm { get; set; }
    public decimal? PredictedHco3Ppm { get; set; }
    public string TreatmentState { get; set; } = null!;
    public string? CalculationMethod { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid PlanRevisionId { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public BrewPlanRow BrewPlan { get; set; } = null!;
    public WaterProfileRow? WaterProfile { get; set; }
    public BrewPlanRevisionRow BrewPlanRevision { get; set; } = null!;
    public ICollection<BrewPlanWaterAdditionRow> BrewPlanWaterAdditionItems { get; set; } =
        new List<BrewPlanWaterAdditionRow>();
}
