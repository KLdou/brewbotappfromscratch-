using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Persistence.Models.Dictionary;

public sealed class CalculationPolicyRow
{
    public Guid Id { get; set; }
    public string Key { get; set; } = null!;
    public int RevisionNumber { get; set; }
    public decimal InitialEfficiencyPercent { get; set; }
    public string EfficiencyBasis { get; set; } = null!;
    public decimal? MaltAbsorptionMlPerG { get; set; }
    public Guid SourceDocumentVersionId { get; set; }
    public string Description { get; set; } = null!;
    public DateTimeOffset CreatedAt { get; set; }
    public KnowledgeDocumentVersionRow KnowledgeDocumentVersion { get; set; } = null!;
    public ICollection<RecipeVersionRow> RecipeVersionItems { get; set; } =
        new List<RecipeVersionRow>();
    public ICollection<BrewCalculationRow> BrewCalculationItems { get; set; } =
        new List<BrewCalculationRow>();
    public ICollection<BrewPlanRevisionRow> BrewPlanRevisionItems { get; set; } =
        new List<BrewPlanRevisionRow>();
}
