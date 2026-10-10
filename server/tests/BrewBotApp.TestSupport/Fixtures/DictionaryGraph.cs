using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;

namespace BrewBotApp.TestSupport.Fixtures;

public sealed class DictionaryGraph
{
    private DictionaryGraph(
        CanonicalIngredientRow parent,
        CanonicalIngredientRow child,
        IngredientTagRow tag,
        CanonicalIngredientTagRow tagMap,
        BeerStyleRow style,
        IngredientReferenceRow reference,
        CalculationPolicyRow policy,
        KnowledgeDocumentRow document,
        KnowledgeDocumentVersionRow documentVersion
    )
    {
        Parent = parent;
        Child = child;
        Tag = tag;
        TagMap = tagMap;
        Style = style;
        Reference = reference;
        Policy = policy;
        Document = document;
        DocumentVersion = documentVersion;
    }

    public CanonicalIngredientRow Parent { get; }
    public CanonicalIngredientRow Child { get; }
    public IngredientTagRow Tag { get; }
    public CanonicalIngredientTagRow TagMap { get; }
    public BeerStyleRow Style { get; }
    public IngredientReferenceRow Reference { get; }
    public CalculationPolicyRow Policy { get; }
    public KnowledgeDocumentRow Document { get; }
    public KnowledgeDocumentVersionRow DocumentVersion { get; }

    public static DictionaryGraph Create()
    {
        var now = new DateTimeOffset(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);
        var parentId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        var tagId = Guid.NewGuid();
        var documentId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        var parent = new CanonicalIngredientRow
        {
            Id = parentId,
            CanonicalKey = "roundtrip.malt.base",
            Kind = "Malt",
            Name = "Base Malt",
            Aliases = ["Base", "Pale base"],
            DefaultStockMode = "Tracked",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var child = new CanonicalIngredientRow
        {
            Id = childId,
            CanonicalKey = "roundtrip.malt.pilsner",
            Kind = "Malt",
            ParentId = parentId,
            Name = "Pilsner malt",
            Aliases = ["Pils", "Pilsener"],
            Description = "typed alias and parent read",
            DefaultStockMode = "Tracked",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var tag = new IngredientTagRow
        {
            Id = tagId,
            Key = "roundtrip.base-malt",
            Name = "Base malt",
            Category = "Malt",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var tagMap = new CanonicalIngredientTagRow
        {
            CanonicalIngredientId = childId,
            TagId = tagId,
            CreatedAt = now,
        };
        var style = new BeerStyleRow
        {
            Id = Guid.NewGuid(),
            Standard = "Fixture Standard",
            StandardVersion = "2026",
            DatasetRevision = "fixture-1",
            Code = "RT-01",
            Name = "Round Trip Pale Ale",
            OgBrixMin = 10.000001m,
            OgBrixMax = 14m,
            CreatedAt = now,
        };
        var document = new KnowledgeDocumentRow
        {
            Id = documentId,
            Key = "roundtrip.dictionary-source",
            Title = "Dictionary source",
            Kind = "Other",
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var documentVersion = new KnowledgeDocumentVersionRow
        {
            Id = versionId,
            DocumentId = documentId,
            Edition = "1",
            ContentHash = new string('b', 64),
            Title = "Dictionary source v1",
            ContentText = "canonical Pilsner malt facts",
            VerifiedAt = now,
            CreatedAt = now,
        };
        var reference = new IngredientReferenceRow
        {
            Id = Guid.NewGuid(),
            CanonicalIngredientId = childId,
            RevisionNumber = 1,
            IngredientKind = "Malt",
            ManufacturerName = "Example Maltster",
            Form = "Whole kernel",
            ExtractPercent = 80.123456m,
            ExtractBasis = "AsIs",
            SourceDocumentVersionId = versionId,
            SourceLocator = "page-4",
            EffectiveFrom = now,
            CreatedAt = now,
        };
        var policy = new CalculationPolicyRow
        {
            Id = Guid.NewGuid(),
            Key = "roundtrip.default",
            RevisionNumber = 1,
            InitialEfficiencyPercent = 72.123456m,
            EfficiencyBasis = "MashExtraction",
            MaltAbsorptionMlPerG = 0.8m,
            SourceDocumentVersionId = versionId,
            Description = "A typed policy sourced from a versioned document",
            CreatedAt = now,
        };

        return new DictionaryGraph(
            parent,
            child,
            tag,
            tagMap,
            style,
            reference,
            policy,
            document,
            documentVersion
        );
    }
}
