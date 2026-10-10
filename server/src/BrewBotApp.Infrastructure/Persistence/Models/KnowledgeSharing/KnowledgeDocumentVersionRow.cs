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

public sealed class KnowledgeDocumentVersionRow
{
    public Guid Id { get; set; }
    public Guid DocumentId { get; set; }
    public string Edition { get; set; } = null!;
    public string ContentHash { get; set; } = null!;
    public string Title { get; set; } = null!;
    public string? Author { get; set; }
    public string? Url { get; set; }
    public string? SourceLocator { get; set; }
    public string? GitRevision { get; set; }
    public string? ContentText { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public ICollection<BeerStyleRow> BeerStyleItems { get; set; } = new List<BeerStyleRow>();
    public ICollection<IngredientReferenceRow> IngredientReferenceItems { get; set; } =
        new List<IngredientReferenceRow>();
    public ICollection<CalculationPolicyRow> CalculationPolicyItems { get; set; } =
        new List<CalculationPolicyRow>();
    public ICollection<WaterProfileRow> WaterProfileItems { get; set; } =
        new List<WaterProfileRow>();
    public ICollection<KnowledgeDocumentRow> KnowledgeDocumentItems { get; set; } =
        new List<KnowledgeDocumentRow>();
    public KnowledgeDocumentRow KnowledgeDocument { get; set; } = null!;
    public ICollection<KnowledgeChunkRow> KnowledgeChunkItems { get; set; } =
        new List<KnowledgeChunkRow>();
    public ICollection<AnswerSourceRow> AnswerSourceItems { get; set; } =
        new List<AnswerSourceRow>();
}
