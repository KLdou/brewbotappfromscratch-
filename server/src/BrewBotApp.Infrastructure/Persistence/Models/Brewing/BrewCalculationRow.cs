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

public sealed class BrewCalculationRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid BrewPlanId { get; set; }
    public Guid? BrewSessionId { get; set; }
    public string Scope { get; set; } = null!;
    public long PlanVersion { get; set; }
    public long? SessionVersion { get; set; }
    public Guid? CalculationPolicyId { get; set; }
    public string EngineVersion { get; set; } = null!;
    public string? IbuMethod { get; set; }
    public string? IbuFormulaVersion { get; set; }
    public string? AbvMethod { get; set; }
    public string? AbvFormulaVersion { get; set; }
    public decimal? EffectiveEfficiencyPercent { get; set; }
    public string? EffectiveEfficiencyBasis { get; set; }
    public string EfficiencySource { get; set; } = null!;
    public decimal? PreBoilMl { get; set; }
    public decimal? PostBoilMl { get; set; }
    public decimal? IntoFermenterMl { get; set; }
    public decimal? PackagedMl { get; set; }
    public decimal? PredictedIntoFermenterMl { get; set; }
    public decimal? Ibu { get; set; }
    public decimal? ColorEbc { get; set; }
    public decimal? OgBrix { get; set; }
    public decimal? FgBrix { get; set; }
    public decimal? AbvPercent { get; set; }
    public string[] MissingInputCodes { get; set; } = null!;
    public DateTimeOffset CreatedAt { get; set; }
    public Guid PlanRevisionId { get; set; }
    public Guid? BoilStepId { get; set; }
    public long? BoilStepVersion { get; set; }
    public string? BoilStepStatus { get; set; }
    public DateTimeOffset? BoilStartedAt { get; set; }
    public DateTimeOffset? BoilEndedAt { get; set; }
    public ICollection<BrewPlanRow> BrewPlanItems { get; set; } = new List<BrewPlanRow>();
    public ICollection<BrewSessionRow> BrewSessionItems { get; set; } = new List<BrewSessionRow>();
    public AppUserRow AppUser { get; set; } = null!;
    public BrewPlanRow BrewPlan { get; set; } = null!;
    public CalculationPolicyRow? CalculationPolicy { get; set; }
    public BrewPlanRevisionRow BrewPlanRevision { get; set; } = null!;
    public BrewSessionRow? BrewSession { get; set; }
    public BrewSessionStepRow? BrewSessionStep { get; set; }
    public ICollection<CalculationUsageInputRow> CalculationUsageInputItems { get; set; } =
        new List<CalculationUsageInputRow>();
    public ICollection<CalculationMeasurementInputRow> CalculationMeasurementInputItems { get; set; } =
        new List<CalculationMeasurementInputRow>();
}
