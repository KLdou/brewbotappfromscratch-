using System.Text.Json;
using NpgsqlTypes;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;

namespace BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;

public sealed class BrewPlanWaterAdditionRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid BrewPlanId { get; set; }
    public Guid WaterGroupId { get; set; }
    public Guid IngredientId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid PlanRevisionId { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public BrewPlanRevisionRow BrewPlanRevision { get; set; } = null!;
    public BrewPlanWaterRow BrewPlanWater { get; set; } = null!;
    public BrewPlanIngredientRow BrewPlanIngredient { get; set; } = null!;
}
