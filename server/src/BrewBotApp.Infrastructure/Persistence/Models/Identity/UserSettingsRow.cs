using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Persistence.Models.Identity;

public sealed class UserSettingsRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string TimeZone { get; set; } = null!;
    public string Language { get; set; } = null!;
    public string UnitSystem { get; set; } = null!;
    public string DensityUnit { get; set; } = null!;
    public string? DensityMethod { get; set; }
    public Guid? DefaultDensityDeviceId { get; set; }
    public bool RemindersEnabled { get; set; } = true;
    public int RepeatSeconds { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public MeasurementDeviceRow? MeasurementDevice { get; set; }
}
