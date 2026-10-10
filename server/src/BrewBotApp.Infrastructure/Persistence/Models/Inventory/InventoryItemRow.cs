using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Persistence.Models.Inventory;

public sealed class InventoryItemRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid? CanonicalIngredientId { get; set; }
    public string OriginalName { get; set; } = null!;
    public decimal InitialAmount { get; set; }
    public string InitialUnit { get; set; } = null!;
    public decimal CurrentAmount { get; set; }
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
    public string PackageState { get; set; } = null!;
    public DateOnly? PurchasedOn { get; set; }
    public DateOnly? OpenedOn { get; set; }
    public DateOnly? BestBefore { get; set; }
    public DateOnly? MilledOn { get; set; }
    public string? StorageLocation { get; set; }
    public Guid? ShoppingListItemId { get; set; }
    public Guid? CurrentValuationId { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public ICollection<OperationStockLineRow> OperationStockLineItems { get; set; } =
        new List<OperationStockLineRow>();
    public ICollection<BrewPlanIngredientRow> BrewPlanIngredientItems { get; set; } =
        new List<BrewPlanIngredientRow>();
    public AppUserRow AppUser { get; set; } = null!;
    public CanonicalIngredientRow? CanonicalIngredient { get; set; }
    public ShoppingListItemRow? ShoppingListItem { get; set; }
    public InventoryValuationRow? InventoryValuation { get; set; }
    public ICollection<InventoryValuationRow> InventoryValuationItems { get; set; } =
        new List<InventoryValuationRow>();
    public ICollection<InventoryTransactionRow> InventoryTransactionItems { get; set; } =
        new List<InventoryTransactionRow>();
    public ICollection<InventoryReservationRow> InventoryReservationItems { get; set; } =
        new List<InventoryReservationRow>();
    public ICollection<InventoryMappingEventRow> InventoryMappingEventItems { get; set; } =
        new List<InventoryMappingEventRow>();
    public ICollection<BrewIngredientUsageRow> BrewIngredientUsageItems { get; set; } =
        new List<BrewIngredientUsageRow>();
}
