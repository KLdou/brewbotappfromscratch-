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

public sealed class BrewPlanStepRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid BrewPlanId { get; set; }
    public Guid SourceRecipeVersionId { get; set; }
    public Guid? SourceStepId { get; set; }
    public Guid? ParentStepId { get; set; }
    public Guid? IngredientId { get; set; }
    public string Kind { get; set; } = null!;
    public int Position { get; set; }
    public string Name { get; set; } = null!;
    public string? Description { get; set; }
    public int? DurationSeconds { get; set; }
    public int? RelativeOffsetSeconds { get; set; }
    public decimal? TemperatureMinC { get; set; }
    public decimal? TemperatureMaxC { get; set; }
    public decimal? PhMin { get; set; }
    public decimal? PhMax { get; set; }
    public string? ExpectedMeasurement { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid PlanRevisionId { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public BrewPlanRevisionRow BrewPlanRevision { get; set; } = null!;
    public RecipeStepRow? RecipeStep { get; set; }
    public BrewPlanStepRow? BrewPlanStep { get; set; }
    public ICollection<BrewPlanStepRow> BrewPlanStepItems { get; set; } =
        new List<BrewPlanStepRow>();
    public BrewPlanIngredientRow? BrewPlanIngredient { get; set; }
    public ICollection<BrewSessionStepRow> BrewSessionStepItems { get; set; } =
        new List<BrewSessionStepRow>();
}
