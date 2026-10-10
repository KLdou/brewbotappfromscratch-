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

public sealed class MeasurementDeviceRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid EquipmentId { get; set; }
    public string Kind { get; set; } = null!;
    public decimal? RawOffset { get; set; }
    public string? OffsetUnit { get; set; }
    public decimal? CalibrationTemperatureC { get; set; }
    public decimal? WortCorrectionFactor { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public ICollection<UserSettingsRow> UserSettingsItems { get; set; } =
        new List<UserSettingsRow>();
    public AppUserRow AppUser { get; set; } = null!;
    public EquipmentRow Equipment { get; set; } = null!;
    public ICollection<MeasurementRevisionRow> MeasurementRevisionItems { get; set; } =
        new List<MeasurementRevisionRow>();
}
