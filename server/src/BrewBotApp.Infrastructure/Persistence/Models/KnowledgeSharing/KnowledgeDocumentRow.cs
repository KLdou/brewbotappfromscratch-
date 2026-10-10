using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;

public sealed class KnowledgeDocumentRow
{
    public Guid Id { get; set; }
    public string Key { get; set; } = null!;
    public string Title { get; set; } = null!;
    public string Kind { get; set; } = null!;
    public Guid? CurrentVersionId { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public KnowledgeDocumentVersionRow? KnowledgeDocumentVersion { get; set; }
    public ICollection<KnowledgeDocumentVersionRow> KnowledgeDocumentVersionItems { get; set; } =
        new List<KnowledgeDocumentVersionRow>();
}
