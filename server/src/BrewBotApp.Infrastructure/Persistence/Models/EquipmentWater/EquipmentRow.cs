using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;

public sealed class EquipmentRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Kind { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string OperationalStatus { get; set; } = null!;
    public string? StatusNote { get; set; }
    public decimal? CapacityMl { get; set; }
    public decimal? WorkingMinMl { get; set; }
    public decimal? WorkingRecommendedMl { get; set; }
    public decimal? WorkingMaxMl { get; set; }
    public decimal? FermentationMaxMl { get; set; }
    public decimal? BoilOffMlPerHour { get; set; }
    public string? Notes { get; set; }
    public JsonDocument? Metadata { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public ICollection<EquipmentPowerRow> EquipmentPowerItems { get; set; } =
        new List<EquipmentPowerRow>();
    public ICollection<EquipmentPerformanceRow> EquipmentPerformanceItems { get; set; } =
        new List<EquipmentPerformanceRow>();
    public MeasurementDeviceRow? MeasurementDeviceItem { get; set; }
    public ICollection<BrewPlanEquipmentRow> BrewPlanEquipmentItems { get; set; } =
        new List<BrewPlanEquipmentRow>();
    public ICollection<BrewEquipmentUseRow> BrewEquipmentUseItems { get; set; } =
        new List<BrewEquipmentUseRow>();
}
