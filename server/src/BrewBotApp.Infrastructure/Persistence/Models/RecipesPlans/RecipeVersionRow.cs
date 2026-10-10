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

public sealed class RecipeVersionRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid RecipeId { get; set; }
    public int RevisionNumber { get; set; }
    public Guid? ParentVersionId { get; set; }
    public string NameSnapshot { get; set; } = null!;
    public Guid? BeerStyleId { get; set; }
    public decimal? TargetVolumeMl { get; set; }
    public string? TargetVolumeBasis { get; set; }
    public decimal? TargetOgBrix { get; set; }
    public decimal? TargetFgBrix { get; set; }
    public decimal? TargetAbvPercent { get; set; }
    public decimal? TargetIbu { get; set; }
    public decimal? TargetColorEbc { get; set; }
    public decimal? EfficiencyPercent { get; set; }
    public string? EfficiencyBasis { get; set; }
    public Guid? CalculationPolicyId { get; set; }
    public string SourceKind { get; set; } = null!;
    public string? SourceUrl { get; set; }
    public string? SourceName { get; set; }
    public string? SourceAuthor { get; set; }
    public string? SourceFormat { get; set; }
    public JsonDocument? SourceRaw { get; set; }
    public Guid ProposalOperationId { get; set; }
    public DateTimeOffset? AcceptedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public ICollection<DomainOperationRow> DomainOperationItems { get; set; } =
        new List<DomainOperationRow>();
    public ICollection<RecipeRow> RecipeItems { get; set; } = new List<RecipeRow>();
    public AppUserRow AppUser { get; set; } = null!;
    public RecipeRow Recipe { get; set; } = null!;
    public BeerStyleRow? BeerStyle { get; set; }
    public CalculationPolicyRow? CalculationPolicy { get; set; }
    public DomainOperationRow DomainOperation { get; set; } = null!;
    public RecipeVersionRow? RecipeVersion { get; set; }
    public ICollection<RecipeVersionRow> RecipeVersionItems { get; set; } =
        new List<RecipeVersionRow>();
    public ICollection<RecipeIngredientRow> RecipeIngredientItems { get; set; } =
        new List<RecipeIngredientRow>();
    public ICollection<RecipeStepRow> RecipeStepItems { get; set; } = new List<RecipeStepRow>();
    public ICollection<BrewPlanRow> BrewPlanItems { get; set; } = new List<BrewPlanRow>();
    public ICollection<RecipeShareRow> RecipeShareItems { get; set; } = new List<RecipeShareRow>();
}
