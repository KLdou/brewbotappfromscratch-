using System.Text.Json;
using NpgsqlTypes;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;

namespace BrewBotApp.Infrastructure.Persistence.Models.Identity;

public sealed class OperationStockLineRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid OperationId { get; set; }
    public int Position { get; set; }
    public Guid InventoryItemId { get; set; }
    public decimal AmountDelta { get; set; }
    public Guid? ExistingUsageId { get; set; }
    public decimal? RequestedActualAmount { get; set; }
    public Guid? ExistingTransactionId { get; set; }
    public decimal? AssociateAmount { get; set; }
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
    public DateTimeOffset CreatedAt { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public DomainOperationRow DomainOperation { get; set; } = null!;
    public InventoryItemRow InventoryItem { get; set; } = null!;
    public BrewIngredientUsageRow? BrewIngredientUsage { get; set; }
    public InventoryTransactionRow? InventoryTransaction { get; set; }
}
