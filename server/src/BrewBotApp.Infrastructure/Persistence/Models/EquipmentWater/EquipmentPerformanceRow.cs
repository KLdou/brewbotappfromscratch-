using System.Text.Json;
using NpgsqlTypes;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;

namespace BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;

public sealed class EquipmentPerformanceRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid EquipmentId { get; set; }
    public Guid? PowerId { get; set; }
    public decimal? HeatingCPerSecond { get; set; }
    public decimal? BoilOffMlPerHour { get; set; }
    public int SampleCount { get; set; }
    public DateTimeOffset SampleFrom { get; set; }
    public DateTimeOffset SampleTo { get; set; }
    public string State { get; set; } = null!;
    public Guid? DecisionOperationId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public EquipmentRow Equipment { get; set; } = null!;
    public DomainOperationRow? DomainOperation { get; set; }
    public EquipmentPowerRow? EquipmentPower { get; set; }
}
