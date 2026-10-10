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

public sealed class WaterProfileRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Name { get; set; } = null!;
    public decimal? CaPpm { get; set; }
    public decimal? MgPpm { get; set; }
    public decimal? NaPpm { get; set; }
    public decimal? ClPpm { get; set; }
    public decimal? So4Ppm { get; set; }
    public decimal? Hco3Ppm { get; set; }
    public decimal? Ph { get; set; }
    public Guid? SourceDocumentVersionId { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public KnowledgeDocumentVersionRow? KnowledgeDocumentVersion { get; set; }
    public ICollection<BrewPlanWaterRow> BrewPlanWaterItems { get; set; } =
        new List<BrewPlanWaterRow>();
}
