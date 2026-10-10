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

public sealed class EquipmentPowerRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid EquipmentId { get; set; }
    public int Watts { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public EquipmentRow Equipment { get; set; } = null!;
    public ICollection<EquipmentPerformanceRow> EquipmentPerformanceItems { get; set; } =
        new List<EquipmentPerformanceRow>();
    public ICollection<BrewPlanEquipmentRow> BrewPlanEquipmentItems { get; set; } =
        new List<BrewPlanEquipmentRow>();
}
