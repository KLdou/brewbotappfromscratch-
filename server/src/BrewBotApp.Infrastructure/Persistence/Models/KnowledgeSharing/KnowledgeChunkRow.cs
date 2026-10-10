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

public sealed class KnowledgeChunkRow
{
    public Guid Id { get; set; }
    public Guid DocumentVersionId { get; set; }
    public int Position { get; set; }
    public string Text { get; set; } = null!;
    public string? Locator { get; set; }
    public string ContentHash { get; set; } = null!;
    public NpgsqlTsVector SearchText { get; set; } = null!;
    public DateTimeOffset CreatedAt { get; set; }
    public KnowledgeDocumentVersionRow KnowledgeDocumentVersion { get; set; } = null!;
    public ICollection<AnswerSourceRow> AnswerSourceItems { get; set; } =
        new List<AnswerSourceRow>();
}
