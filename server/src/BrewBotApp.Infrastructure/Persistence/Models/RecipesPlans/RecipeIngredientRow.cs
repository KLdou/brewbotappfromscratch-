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

public sealed class RecipeIngredientRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid RecipeVersionId { get; set; }
    public Guid? CanonicalIngredientId { get; set; }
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
    public int Position { get; set; }
    public string Stage { get; set; } = null!;
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public RecipeVersionRow RecipeVersion { get; set; } = null!;
    public CanonicalIngredientRow? CanonicalIngredient { get; set; }
    public ICollection<RecipeStepRow> RecipeStepItems { get; set; } = new List<RecipeStepRow>();
    public ICollection<BrewPlanIngredientRow> BrewPlanIngredientItems { get; set; } =
        new List<BrewPlanIngredientRow>();
}
