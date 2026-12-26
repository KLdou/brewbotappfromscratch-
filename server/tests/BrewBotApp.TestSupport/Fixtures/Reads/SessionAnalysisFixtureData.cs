using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

public static class SessionAnalysisFixtureData
{
    private static readonly DateTimeOffset refBaseTime = new(2026, 10, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset sessionBaseTime = new(
        2026,
        10,
        13,
        9,
        0,
        0,
        TimeSpan.Zero
    );

    public static IReadOnlyList<KnowledgeDocumentRow> CreateKnowledgeDocuments() =>
        [
            new()
            {
                Id = SessionAnalysisFixtureIds.KnowledgeDoc,
                Key = "session-analysis-v1-pilsner-ref",
                Title = "Synthetic Pilsner Reference",
                Kind = "Manufacturer",
                CurrentVersionId = SessionAnalysisFixtureIds.KnowledgeDocVersion,
                IsActive = true,
                CreatedAt = refBaseTime,
                UpdatedAt = refBaseTime,
                ConcurrencyVersion = 1L,
            },
        ];

    public static IReadOnlyList<KnowledgeDocumentVersionRow> CreateKnowledgeDocumentVersions() =>
        [
            new()
            {
                Id = SessionAnalysisFixtureIds.KnowledgeDocVersion,
                DocumentId = SessionAnalysisFixtureIds.KnowledgeDoc,
                Edition = "1",
                ContentHash = Sha256("session-analysis-v1-pilsner-ref:v1"),
                Title = "Synthetic Pilsner Reference v1",
                Author = "Synthetic Fixture",
                Url = null,
                SourceLocator = "fixtures/session-analysis-v1/pilsner-ref",
                GitRevision = null,
                ContentText = "Synthetic reference facts for session-analysis-v1.",
                VerifiedAt = refBaseTime,
                CreatedAt = refBaseTime,
            },
        ];

    public static IReadOnlyList<IngredientReferenceRow> CreateIngredientReferences() =>
        [
            new()
            {
                Id = SessionAnalysisFixtureIds.RefPilsner1,
                CanonicalIngredientId = ReadFixtureIds.PilsnerMalt,
                RevisionNumber = 1,
                IngredientKind = "Malt",
                ManufacturerName = "Synthetic Maltster",
                CountryOfOrigin = "DE",
                Form = "Grain",
                CropYear = 2025,
                AlphaAcidPercent = null,
                ColorEbc = 4.200000m,
                ExtractPercent = 78.500000m,
                ExtractBasis = "AsIs",
                MoisturePercent = 4.000000m,
                ConcentrationPercent = null,
                ConcentrationBasis = null,
                DensityGPerMl = null,
                GrainState = "Whole",
                SourceDocumentVersionId = SessionAnalysisFixtureIds.KnowledgeDocVersion,
                SourceLocator = "rev-1",
                EffectiveFrom = refBaseTime,
                CreatedAt = refBaseTime,
            },
            new()
            {
                Id = SessionAnalysisFixtureIds.RefPilsner2,
                CanonicalIngredientId = ReadFixtureIds.PilsnerMalt,
                RevisionNumber = 2,
                IngredientKind = "Malt",
                ManufacturerName = "Synthetic Maltster",
                CountryOfOrigin = "DE",
                Form = "Grain",
                CropYear = 2026,
                AlphaAcidPercent = null,
                ColorEbc = 3.400000m,
                ExtractPercent = 81.250000m,
                ExtractBasis = "DryBasis",
                MoisturePercent = 4.500000m,
                ConcentrationPercent = null,
                ConcentrationBasis = null,
                DensityGPerMl = null,
                GrainState = "Milled",
                SourceDocumentVersionId = SessionAnalysisFixtureIds.KnowledgeDocVersion,
                SourceLocator = "rev-2",
                EffectiveFrom = refBaseTime.AddDays(1),
                CreatedAt = refBaseTime.AddDays(1),
            },
        ];

    public static IReadOnlyList<DomainOperationRow> CreateOperations() =>
        [
            CreateOperation(
                SessionAnalysisFixtureIds.OpNullCanonicalUsage,
                "FixtureRecordUsage",
                "fixture-session-analysis:usage:1",
                sessionBaseTime.AddMinutes(30)
            ),
            CreateOperation(
                SessionAnalysisFixtureIds.OpV1CorrectionEvent,
                "FixtureCorrectUsage",
                "fixture-session-analysis:event:v1-correct",
                sessionBaseTime.AddMinutes(31)
            ),
        ];

    public static IReadOnlyList<BrewIngredientUsageRow> CreateUsages() =>
        [
            new()
            {
                Id = SessionAnalysisFixtureIds.UsageNullCanonical,
                UserId = ReadFixtureIds.OwnerA,
                BrewSessionId = BrewPlanFixtureIds.Session1,
                BrewPlanId = BrewPlanFixtureIds.Plan3,
                PlanRevisionId = BrewPlanFixtureIds.Revision5,
                StockMode = "Tracked",
                PlanIngredientId = null,
                InventoryItemId = ReadFixtureIds.OwnerAPilsnerPackage1,
                CanonicalIngredientId = ReadFixtureIds.PilsnerMalt,
                CurrentRevisionId = SessionAnalysisFixtureIds.UsageRevNullCanonicalV2,
                CreatedAt = sessionBaseTime.AddMinutes(30),
                UpdatedAt = sessionBaseTime.AddMinutes(31),
                ConcurrencyVersion = 2L,
            },
        ];

    public static IReadOnlyList<BrewUsageRevisionRow> CreateUsageRevisions() =>
        [
            new()
            {
                Id = SessionAnalysisFixtureIds.UsageRevNullCanonical,
                UserId = ReadFixtureIds.OwnerA,
                UsageId = SessionAnalysisFixtureIds.UsageNullCanonical,
                BrewSessionId = BrewPlanFixtureIds.Session1,
                RevisionNumber = 1,
                OperationId = SessionAnalysisFixtureIds.OpNullCanonicalUsage,
                OriginalName = "Late-mapped Pilsner malt",
                CanonicalAtUseId = null,
                Amount = 50.000000m,
                Unit = "g",
                IngredientKind = "Malt",
                ManufacturerName = null,
                CountryOfOrigin = null,
                Form = null,
                CropYear = null,
                AlphaAcidPercent = null,
                ColorEbc = 0.000000m,
                ExtractPercent = null,
                ExtractBasis = null,
                MoisturePercent = null,
                ConcentrationPercent = null,
                ConcentrationBasis = null,
                DensityGPerMl = null,
                GrainState = "Milled",
                ValuationId = null,
                OccurredAt = sessionBaseTime.AddMinutes(28),
                IsVoid = false,
                Notes = "Historical snapshot without canonical mapping",
                CreatedAt = sessionBaseTime.AddMinutes(30),
            },
            new()
            {
                Id = SessionAnalysisFixtureIds.UsageRevNullCanonicalV2,
                UserId = ReadFixtureIds.OwnerA,
                UsageId = SessionAnalysisFixtureIds.UsageNullCanonical,
                BrewSessionId = BrewPlanFixtureIds.Session1,
                RevisionNumber = 2,
                OperationId = SessionAnalysisFixtureIds.OpV1CorrectionEvent,
                OriginalName = "Late-mapped Pilsner malt",
                CanonicalAtUseId = null,
                Amount = 50.000000m,
                Unit = "g",
                IngredientKind = "Malt",
                ManufacturerName = null,
                CountryOfOrigin = null,
                Form = null,
                CropYear = null,
                AlphaAcidPercent = null,
                ColorEbc = 0.000000m,
                ExtractPercent = null,
                ExtractBasis = null,
                MoisturePercent = null,
                ConcentrationPercent = null,
                ConcentrationBasis = null,
                DensityGPerMl = null,
                GrainState = "Milled",
                ValuationId = null,
                OccurredAt = sessionBaseTime.AddMinutes(28),
                IsVoid = false,
                Notes = "Historical snapshot without canonical mapping; clarified origin note",
                CreatedAt = sessionBaseTime.AddMinutes(31),
            },
        ];

    public static IReadOnlyList<BrewEventRow> CreateBrewEvents() =>
        [
            new()
            {
                Id = SessionAnalysisFixtureIds.EventLegacyCorrection,
                UserId = ReadFixtureIds.OwnerA,
                BrewSessionId = BrewPlanFixtureIds.Session1,
                OperationId = SessionAnalysisFixtureIds.ExistingCorrectUsageOperation,
                Kind = "IngredientUsageCorrected",
                OccurredAt = sessionBaseTime.AddMinutes(12),
                Description = "Legacy correction event without metadata",
                StepId = null,
                UsageId = SessionAnalysisFixtureIds.ExistingCorrectedUsage,
                MeasurementId = null,
                Metadata = null,
                CreatedAt = sessionBaseTime.AddMinutes(22),
            },
            new()
            {
                Id = SessionAnalysisFixtureIds.EventV1Correction,
                UserId = ReadFixtureIds.OwnerA,
                BrewSessionId = BrewPlanFixtureIds.Session1,
                OperationId = SessionAnalysisFixtureIds.OpV1CorrectionEvent,
                Kind = "IngredientUsageCorrected",
                OccurredAt = sessionBaseTime.AddMinutes(28),
                Description = "Updated properties (notes) of usage 'Late-mapped Pilsner malt'.",
                StepId = null,
                UsageId = SessionAnalysisFixtureIds.UsageNullCanonical,
                MeasurementId = null,
                Metadata = BuildV1CorrectionMetadata(),
                CreatedAt = sessionBaseTime.AddMinutes(31),
            },
        ];

    public static IReadOnlyList<UsageLedgerAllocationRow> CreateUsageLedgerAllocations() => [];

    private static JsonDocument BuildV1CorrectionMetadata()
    {
        var usageId = SessionAnalysisFixtureIds.UsageNullCanonical.ToString("D");
        var packageId = ReadFixtureIds.OwnerAPilsnerPackage1.ToString("D");
        var rev1Id = SessionAnalysisFixtureIds.UsageRevNullCanonical.ToString("D");
        var rev2Id = SessionAnalysisFixtureIds.UsageRevNullCanonicalV2.ToString("D");

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", 1);
            writer.WriteString("action", "Correct");
            writer.WriteString("reason", "Clarified historical mapping note");
            writer.WriteBoolean("explicitPlanLineDetach", false);

            writer.WritePropertyName("before");
            writer.WriteStartObject();
            writer.WriteString("usageId", usageId);
            writer.WriteString("revisionId", rev1Id);
            writer.WriteString("inventoryItemId", packageId);
            writer.WriteNull("planIngredientId");
            writer.WriteEndObject();

            writer.WritePropertyName("after");
            writer.WriteStartObject();
            writer.WriteString("usageId", usageId);
            writer.WriteString("revisionId", rev2Id);
            writer.WriteString("inventoryItemId", packageId);
            writer.WriteNull("planIngredientId");
            writer.WriteEndObject();

            writer.WriteNull("voidRevisionId");

            writer.WritePropertyName("changes");
            writer.WriteStartObject();
            writer.WritePropertyName("notes");
            writer.WriteStartObject();
            writer.WriteBoolean("changed", true);
            writer.WriteEndObject();
            writer.WriteEndObject();

            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    private static DomainOperationRow CreateOperation(
        Guid id,
        string kind,
        string key,
        DateTimeOffset timestamp
    ) =>
        new()
        {
            Id = id,
            UserId = ReadFixtureIds.OwnerA,
            Kind = kind,
            IdempotencyKey = key,
            RequestHash = Sha256(key),
            Status = "Committed",
            TargetPlanId = BrewPlanFixtureIds.Plan3,
            TargetSessionId = BrewPlanFixtureIds.Session1,
            CommittedAt = timestamp,
            CreatedAt = timestamp,
            UpdatedAt = timestamp,
            ConcurrencyVersion = 1L,
        };

    private static string Sha256(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
}
