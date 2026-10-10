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

public sealed class IngredientReferenceRow
{
    public Guid Id { get; set; }
    public Guid CanonicalIngredientId { get; set; }
    public int RevisionNumber { get; set; }
    public string? IngredientKind { get; set; }
    public string? ManufacturerName { get; set; }
    public string? CountryOfOrigin { get; set; }
    public string? Form { get; set; }
    public int? CropYear { get; set; }
    public decimal? AlphaAcidPercent { get; set; }
    public decimal? ColorEbc { get; set; }
    public decimal? ExtractPercent { get; set; }
    public string? ExtractBasis { get; set; }
    public decimal? MoisturePercent { get; set; }
    public decimal? ConcentrationPercent { get; set; }
    public string? ConcentrationBasis { get; set; }
    public decimal? DensityGPerMl { get; set; }
    public string? GrainState { get; set; }
    public Guid SourceDocumentVersionId { get; set; }
    public string? SourceLocator { get; set; }
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public CanonicalIngredientRow CanonicalIngredient { get; set; } = null!;
    public KnowledgeDocumentVersionRow KnowledgeDocumentVersion { get; set; } = null!;
    public ICollection<BrewPlanIngredientRow> BrewPlanIngredientItems { get; set; } =
        new List<BrewPlanIngredientRow>();
    public ICollection<CalculationUsageInputRow> CalculationUsageInputItems { get; set; } =
        new List<CalculationUsageInputRow>();
}
