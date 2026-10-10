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

public sealed class CanonicalIngredientRow
{
    public Guid Id { get; set; }
    public string CanonicalKey { get; set; } = null!;
    public string Kind { get; set; } = null!;
    public Guid? ParentId { get; set; }
    public string Name { get; set; } = null!;
    public string[] Aliases { get; set; } = null!;
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public string DefaultStockMode { get; set; } = null!;
    public CanonicalIngredientRow? CanonicalIngredient { get; set; }
    public ICollection<CanonicalIngredientRow> CanonicalIngredientItems { get; set; } =
        new List<CanonicalIngredientRow>();
    public ICollection<CanonicalIngredientTagRow> CanonicalIngredientTagItems { get; set; } =
        new List<CanonicalIngredientTagRow>();
    public ICollection<IngredientReferenceRow> IngredientReferenceItems { get; set; } =
        new List<IngredientReferenceRow>();
    public ICollection<RecipeIngredientRow> RecipeIngredientItems { get; set; } =
        new List<RecipeIngredientRow>();
    public ICollection<BrewPlanIngredientRow> BrewPlanIngredientItems { get; set; } =
        new List<BrewPlanIngredientRow>();
    public ICollection<InventoryItemRow> InventoryItemItems { get; set; } =
        new List<InventoryItemRow>();
    public ICollection<InventoryReservationRow> InventoryReservationItems { get; set; } =
        new List<InventoryReservationRow>();
    public ICollection<InventoryMappingEventRow> InventoryMappingEventByOldCanonicalIdItems { get; set; } =
        new List<InventoryMappingEventRow>();
    public ICollection<InventoryMappingEventRow> InventoryMappingEventByNewCanonicalIdItems { get; set; } =
        new List<InventoryMappingEventRow>();
    public ICollection<IngredientStockPolicyRow> IngredientStockPolicyItems { get; set; } =
        new List<IngredientStockPolicyRow>();
    public ICollection<BrewIngredientUsageRow> BrewIngredientUsageItems { get; set; } =
        new List<BrewIngredientUsageRow>();
    public ICollection<BrewUsageRevisionRow> BrewUsageRevisionItems { get; set; } =
        new List<BrewUsageRevisionRow>();
    public ICollection<CalculationUsageInputRow> CalculationUsageInputItems { get; set; } =
        new List<CalculationUsageInputRow>();
    public ICollection<StoreOfferRow> StoreOfferItems { get; set; } = new List<StoreOfferRow>();
    public ICollection<ShoppingListItemRow> ShoppingListItemItems { get; set; } =
        new List<ShoppingListItemRow>();
}
