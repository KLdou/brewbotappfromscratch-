using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Persistence.Models.Brewing;

public sealed class BrewUsageRevisionRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid UsageId { get; set; }
    public Guid BrewSessionId { get; set; }
    public int RevisionNumber { get; set; }
    public Guid OperationId { get; set; }
    public string OriginalName { get; set; } = null!;
    public Guid? CanonicalAtUseId { get; set; }
    public decimal Amount { get; set; }
    public string Unit { get; set; } = null!;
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
    public Guid? ValuationId { get; set; }
    public DateTimeOffset? OccurredAt { get; set; }
    public bool IsVoid { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public ICollection<DomainOperationRow> DomainOperationItems { get; set; } =
        new List<DomainOperationRow>();
    public ICollection<BrewIngredientUsageRow> BrewIngredientUsageItems { get; set; } =
        new List<BrewIngredientUsageRow>();
    public AppUserRow AppUser { get; set; } = null!;
    public DomainOperationRow DomainOperation { get; set; } = null!;
    public CanonicalIngredientRow? CanonicalIngredient { get; set; }
    public InventoryValuationRow? InventoryValuation { get; set; }
    public BrewIngredientUsageRow BrewIngredientUsage { get; set; } = null!;
    public ICollection<CalculationUsageInputRow> CalculationUsageInputItems { get; set; } =
        new List<CalculationUsageInputRow>();
}
