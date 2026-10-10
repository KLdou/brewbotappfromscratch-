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

public sealed class AnswerSourceRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid MessageId { get; set; }
    public int Position { get; set; }
    public string Kind { get; set; } = null!;
    public Guid? DocumentVersionId { get; set; }
    public Guid? ChunkId { get; set; }
    public string? Locator { get; set; }
    public string? ClaimLabel { get; set; }
    public decimal? RetrievalScore { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public ConversationMessageRow ConversationMessage { get; set; } = null!;
    public KnowledgeDocumentVersionRow? KnowledgeDocumentVersion { get; set; }
    public KnowledgeChunkRow? KnowledgeChunk { get; set; }
}
