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

public sealed class BrewPlanIngredientRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid BrewPlanId { get; set; }
    public Guid SourceRecipeVersionId { get; set; }
    public Guid? SourceIngredientId { get; set; }
    public Guid? CanonicalIngredientId { get; set; }
    public Guid? UnmappedPackageId { get; set; }
    public string OriginalName { get; set; } = null!;
    public decimal Amount { get; set; }
    public string Unit { get; set; } = null!;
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
    public Guid? IngredientReferenceId { get; set; }
    public string PropertyBasis { get; set; } = null!;
    public string StockMode { get; set; } = null!;
    public int Position { get; set; }
    public string Stage { get; set; } = null!;
    public DateTimeOffset CreatedAt { get; set; }
    public Guid PlanRevisionId { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public CanonicalIngredientRow? CanonicalIngredient { get; set; }
    public InventoryItemRow? InventoryItem { get; set; }
    public IngredientReferenceRow? IngredientReference { get; set; }
    public BrewPlanRevisionRow BrewPlanRevision { get; set; } = null!;
    public RecipeIngredientRow? RecipeIngredient { get; set; }
    public ICollection<BrewPlanStepRow> BrewPlanStepItems { get; set; } =
        new List<BrewPlanStepRow>();
    public BrewPlanWaterAdditionRow? BrewPlanWaterAdditionItem { get; set; }
    public ICollection<InventoryReservationRow> InventoryReservationItems { get; set; } =
        new List<InventoryReservationRow>();
    public ICollection<BrewIngredientUsageRow> BrewIngredientUsageItems { get; set; } =
        new List<BrewIngredientUsageRow>();
}
