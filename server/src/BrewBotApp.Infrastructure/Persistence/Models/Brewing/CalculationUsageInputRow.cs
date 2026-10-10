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

public sealed class CalculationUsageInputRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid CalculationId { get; set; }
    public Guid BrewSessionId { get; set; }
    public Guid UsageRevisionId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? CanonicalAtCalculationId { get; set; }
    public Guid? IngredientReferenceId { get; set; }
    public decimal? EffectiveExtractAsIsPercent { get; set; }
    public string EffectiveExtractAsIsPercentSource { get; set; } = null!;
    public decimal? EffectiveAlphaAcidPercent { get; set; }
    public string EffectiveAlphaAcidPercentSource { get; set; } = null!;
    public decimal? EffectiveColorEbc { get; set; }
    public string EffectiveColorEbcSource { get; set; } = null!;
    public AppUserRow AppUser { get; set; } = null!;
    public CanonicalIngredientRow? CanonicalIngredient { get; set; }
    public IngredientReferenceRow? IngredientReference { get; set; }
    public BrewCalculationRow BrewCalculation { get; set; } = null!;
    public BrewUsageRevisionRow BrewUsageRevision { get; set; } = null!;
}
