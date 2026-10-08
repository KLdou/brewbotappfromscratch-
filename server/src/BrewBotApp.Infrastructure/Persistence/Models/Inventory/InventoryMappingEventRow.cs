using System.Text.Json;
using NpgsqlTypes;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;

namespace BrewBotApp.Infrastructure.Persistence.Models.Inventory;

public sealed class InventoryMappingEventRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid InventoryItemId { get; set; }
    public Guid? OldCanonicalId { get; set; }
    public Guid? NewCanonicalId { get; set; }
    public Guid OperationId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public InventoryItemRow InventoryItem { get; set; } = null!;
    public CanonicalIngredientRow? CanonicalIngredientByOldCanonicalId { get; set; }
    public CanonicalIngredientRow? CanonicalIngredientByNewCanonicalId { get; set; }
    public DomainOperationRow DomainOperation { get; set; } = null!;
}
