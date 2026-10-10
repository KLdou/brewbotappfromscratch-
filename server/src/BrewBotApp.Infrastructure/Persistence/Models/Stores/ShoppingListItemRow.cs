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

public sealed class ShoppingListItemRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid ShoppingListId { get; set; }
    public Guid? CanonicalIngredientId { get; set; }
    public string OriginalName { get; set; } = null!;
    public decimal RequiredAmount { get; set; }
    public string RequiredUnit { get; set; } = null!;
    public Guid? StoreOfferId { get; set; }
    public int? PlannedPackageCount { get; set; }
    public string? GrainState { get; set; }
    public string Status { get; set; } = null!;
    public decimal? SelectedPackageAmount { get; set; }
    public string? SelectedPackageUnit { get; set; }
    public decimal? SelectedPackagePrice { get; set; }
    public string? SelectedCurrency { get; set; }
    public DateTimeOffset? PurchasedAt { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public ICollection<InventoryItemRow> InventoryItemItems { get; set; } =
        new List<InventoryItemRow>();
    public AppUserRow AppUser { get; set; } = null!;
    public ShoppingListRow ShoppingList { get; set; } = null!;
    public CanonicalIngredientRow? CanonicalIngredient { get; set; }
    public StoreOfferRow? StoreOffer { get; set; }
}
