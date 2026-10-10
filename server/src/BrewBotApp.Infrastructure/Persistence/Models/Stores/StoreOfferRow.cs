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

public sealed class StoreOfferRow
{
    public Guid Id { get; set; }
    public Guid StoreId { get; set; }
    public Guid? CanonicalIngredientId { get; set; }
    public string? SourceKey { get; set; }
    public string OriginalName { get; set; } = null!;
    public string Url { get; set; } = null!;
    public decimal PackageAmount { get; set; }
    public string PackageUnit { get; set; } = null!;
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
    public decimal? RegularPrice { get; set; }
    public decimal? CurrentPrice { get; set; }
    public decimal? PriceWhole { get; set; }
    public decimal? PriceMilled { get; set; }
    public string Currency { get; set; } = null!;
    public bool InStock { get; set; }
    public string MappingStatus { get; set; } = null!;
    public bool MappingConfirmed { get; set; }
    public DateTimeOffset? LastSeenAt { get; set; }
    public DateTimeOffset? LastSuccessfulUpdateAt { get; set; }
    public DateTimeOffset? MissingSince { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public StoreRow Store { get; set; } = null!;
    public CanonicalIngredientRow? CanonicalIngredient { get; set; }
    public ICollection<StoreOfferHistoryRow> StoreOfferHistoryItems { get; set; } =
        new List<StoreOfferHistoryRow>();
    public ICollection<ShoppingListItemRow> ShoppingListItemItems { get; set; } =
        new List<ShoppingListItemRow>();
}
