using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Persistence.Models.Stores;

public sealed class ShoppingListRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid? BrewPlanId { get; set; }
    public string Status { get; set; } = null!;
    public DateTimeOffset? CompletedAt { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public BrewPlanRow? BrewPlan { get; set; }
    public ICollection<ShoppingListItemRow> ShoppingListItemItems { get; set; } =
        new List<ShoppingListItemRow>();
}
