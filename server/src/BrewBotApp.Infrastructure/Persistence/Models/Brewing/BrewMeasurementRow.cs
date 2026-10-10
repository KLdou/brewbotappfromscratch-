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

public sealed class BrewMeasurementRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid BrewSessionId { get; set; }
    public string Kind { get; set; } = null!;
    public Guid? CurrentRevisionId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public BrewSessionRow BrewSession { get; set; } = null!;
    public MeasurementRevisionRow? MeasurementRevision { get; set; }
    public ICollection<MeasurementRevisionRow> MeasurementRevisionItems { get; set; } =
        new List<MeasurementRevisionRow>();
    public ICollection<BrewMeasurementSelectionRow> BrewMeasurementSelectionItems { get; set; } =
        new List<BrewMeasurementSelectionRow>();
    public ICollection<BrewEventRow> BrewEventItems { get; set; } = new List<BrewEventRow>();
}
