using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;

namespace BrewBotApp.TestSupport.Fixtures;

public sealed class KnowledgeSharingGraph
{
    private KnowledgeSharingGraph(
        AppUserRow user,
        KnowledgeDocumentRow document,
        KnowledgeDocumentVersionRow version,
        KnowledgeChunkRow chunk,
        AssetRow asset,
        RecipePlanGraph recipePlan,
        CommunicationGraph communication,
        BrewSessionRow session,
        AnswerSourceRow answerSource,
        RecipeShareRow recipeShare,
        BrewSessionShareRow sessionShare
    )
    {
        User = user;
        Document = document;
        Version = version;
        Chunk = chunk;
        Asset = asset;
        RecipePlan = recipePlan;
        Communication = communication;
        Session = session;
        AnswerSource = answerSource;
        RecipeShare = recipeShare;
        SessionShare = sessionShare;
    }

    public AppUserRow User { get; }
    public KnowledgeDocumentRow Document { get; }
    public KnowledgeDocumentVersionRow Version { get; }
    public KnowledgeChunkRow Chunk { get; }
    public AssetRow Asset { get; }
    public RecipePlanGraph RecipePlan { get; }
    public CommunicationGraph Communication { get; }
    public BrewSessionRow Session { get; }
    public AnswerSourceRow AnswerSource { get; }
    public RecipeShareRow RecipeShare { get; }
    public BrewSessionShareRow SessionShare { get; }

    public static KnowledgeSharingGraph Create()
    {
        var userId = Guid.NewGuid();
        var documentId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);
        var recipePlan = RecipePlanGraph.Create();
        var communication = CommunicationGraph.Create();
        var user = new AppUserRow
        {
            Id = userId,
            DisplayName = "Knowledge fixture",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var document = new KnowledgeDocumentRow
        {
            Id = documentId,
            Key = "roundtrip.knowledge",
            Title = "Brewing water notes",
            Kind = "MarkdownGuide",
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var version = new KnowledgeDocumentVersionRow
        {
            Id = versionId,
            DocumentId = documentId,
            Edition = "2026.10",
            ContentHash = new string('c', 64),
            Title = "Brewing water notes, revision 2026.10",
            Author = "Fixture author",
            Url = "https://example.invalid/water",
            ContentText = "Pilsner malt needs measured water chemistry.",
            VerifiedAt = now,
            CreatedAt = now,
        };
        var chunk = new KnowledgeChunkRow
        {
            Id = Guid.NewGuid(),
            DocumentVersionId = versionId,
            Position = 4,
            Text = "Pilsner malt needs measured water chemistry.",
            Locator = "section 4",
            ContentHash = new string('d', 64),
            CreatedAt = now,
        };
        var asset = new AssetRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            StorageKey = "users/fixture/assets/label.png",
            Kind = "Label",
            MimeType = "image/png",
            SizeBytes = 2048,
            ContentHash = new string('e', 64),
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var session = new BrewSessionRow
        {
            Id = Guid.NewGuid(),
            UserId = recipePlan.User.Id,
            BrewPlanId = recipePlan.Plan.Id,
            PlanRevisionId = recipePlan.Revision.Id,
            Name = "Shared brew session",
            Status = "Completed",
            StartedAt = now.AddDays(-1),
            CompletedAt = now,
            RemindersEnabled = true,
            CreatedAt = now.AddDays(-1),
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var answerSource = new AnswerSourceRow
        {
            Id = Guid.NewGuid(),
            UserId = communication.User.Id,
            MessageId = communication.Message.Id,
            Position = 0,
            Kind = "Rag",
            DocumentVersionId = versionId,
            ChunkId = chunk.Id,
            Locator = "section 4",
            ClaimLabel = "water chemistry",
            RetrievalScore = 0.987654m,
            ExpiresAt = now.AddDays(1),
            CreatedAt = now,
        };
        var recipeShare = new RecipeShareRow
        {
            Id = Guid.NewGuid(),
            UserId = recipePlan.User.Id,
            RecipeId = recipePlan.Recipe.Id,
            RecipeVersionId = recipePlan.RecipeVersion.Id,
            TokenDigest = Enumerable.Range(0, 32).Select(value => (byte)value).ToArray(),
            ExpiresAt = now.AddDays(30),
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var sessionShare = new BrewSessionShareRow
        {
            Id = Guid.NewGuid(),
            UserId = recipePlan.User.Id,
            BrewSessionId = session.Id,
            TokenDigest = Enumerable.Range(32, 32).Select(value => (byte)value).ToArray(),
            ExpiresAt = now.AddDays(30),
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };

        return new KnowledgeSharingGraph(
            user,
            document,
            version,
            chunk,
            asset,
            recipePlan,
            communication,
            session,
            answerSource,
            recipeShare,
            sessionShare
        );
    }
}
