using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class SessionAnalysisFixtureProfileDataTests
{
    [Fact]
    public void Synthetic_facts_contain_required_pilsner_references_late_mapped_usage_and_legacy_plus_v1_events()
    {
        var refs = SessionAnalysisFixtureData.CreateIngredientReferences();
        Assert.Equal(2, refs.Count);
        Assert.All(refs, r => Assert.Equal(ReadFixtureIds.PilsnerMalt, r.CanonicalIngredientId));
        var r1 = Assert.Single(refs, r => r.RevisionNumber == 1);
        var r2 = Assert.Single(refs, r => r.RevisionNumber == 2);
        Assert.NotEqual(r1.ExtractPercent, r2.ExtractPercent);
        Assert.NotEqual(r1.ExtractBasis, r2.ExtractBasis);
        Assert.NotEqual(r1.ColorEbc, r2.ColorEbc);

        // Late-mapped OwnerA tracked usage with null CanonicalAtUseId, null extract, explicit color 0
        var usages = SessionAnalysisFixtureData.CreateUsages();
        var lateUsage = Assert.Single(usages);
        Assert.Equal(ReadFixtureIds.OwnerA, lateUsage.UserId);
        Assert.Equal("Tracked", lateUsage.StockMode);
        Assert.Equal(ReadFixtureIds.PilsnerMalt, lateUsage.CanonicalIngredientId);
        Assert.Equal(ReadFixtureIds.OwnerAPilsnerPackage1, lateUsage.InventoryItemId);
        Assert.Equal(BrewPlanFixtureIds.Session1, lateUsage.BrewSessionId);
        Assert.Equal(BrewPlanFixtureIds.Plan3, lateUsage.BrewPlanId);
        Assert.Equal(BrewPlanFixtureIds.Revision5, lateUsage.PlanRevisionId);
        Assert.Null(lateUsage.PlanIngredientId);
        Assert.Equal(2L, lateUsage.ConcurrencyVersion);

        var newRevs = SessionAnalysisFixtureData
            .CreateUsageRevisions()
            .OrderBy(r => r.RevisionNumber)
            .ToArray();
        Assert.Equal(2, newRevs.Length);
        var lateRev1 = newRevs[0];
        var lateRev2 = newRevs[1];
        Assert.Equal(1, lateRev1.RevisionNumber);
        Assert.Equal(2, lateRev2.RevisionNumber);
        Assert.All(
            newRevs,
            r =>
            {
                Assert.Equal(lateUsage.Id, r.UsageId);
                Assert.Equal(lateUsage.UserId, r.UserId);
                Assert.Equal(lateUsage.BrewSessionId, r.BrewSessionId);
                Assert.Null(r.CanonicalAtUseId);
                Assert.Null(r.ExtractPercent);
                Assert.Null(r.ExtractBasis);
                Assert.Equal(0m, r.ColorEbc);
                Assert.Equal(50m, r.Amount);
                Assert.Equal("g", r.Unit);
                Assert.False(r.IsVoid);
                Assert.Null(r.ValuationId);
            }
        );
        Assert.Equal(lateRev2.Id, lateUsage.CurrentRevisionId);
        Assert.Equal(lateRev1.CreatedAt, lateUsage.CreatedAt);
        Assert.Equal(lateRev2.CreatedAt, lateUsage.UpdatedAt);
        Assert.True(lateRev2.CreatedAt > lateRev1.CreatedAt);

        // Notes-only transition: all non-note properties unchanged between rev1 and rev2
        Assert.Equal(lateRev1.OriginalName, lateRev2.OriginalName);
        Assert.Equal(lateRev1.IngredientKind, lateRev2.IngredientKind);
        Assert.Equal(lateRev1.ManufacturerName, lateRev2.ManufacturerName);
        Assert.Equal(lateRev1.CountryOfOrigin, lateRev2.CountryOfOrigin);
        Assert.Equal(lateRev1.Form, lateRev2.Form);
        Assert.Equal(lateRev1.CropYear, lateRev2.CropYear);
        Assert.Equal(lateRev1.AlphaAcidPercent, lateRev2.AlphaAcidPercent);
        Assert.Equal(lateRev1.MoisturePercent, lateRev2.MoisturePercent);
        Assert.Equal(lateRev1.ConcentrationPercent, lateRev2.ConcentrationPercent);
        Assert.Equal(lateRev1.ConcentrationBasis, lateRev2.ConcentrationBasis);
        Assert.Equal(lateRev1.DensityGPerMl, lateRev2.DensityGPerMl);
        Assert.Equal(lateRev1.GrainState, lateRev2.GrainState);
        Assert.Equal(lateRev1.OccurredAt, lateRev2.OccurredAt);
        Assert.NotEqual(lateRev1.Notes, lateRev2.Notes);
        Assert.NotEqual(lateRev1.OperationId, lateRev2.OperationId);

        // Build full fixture tables (predecessor + new) and verify real audit-link joins
        BrewBotApp.Infrastructure.Persistence.Models.Identity.DomainOperationRow[] allOps =
        [
            .. ReadFixtureData.CreateOperations(),
            .. BrewSessionDetailFixtureData.CreateOperations(),
            .. BrewMeasurementFixtureData.CreateOperations(),
            .. InventoryHistoryFixtureData.CreateOperations(),
            .. ActualResultFixtureData.CreateOperations(),
            .. SessionAnalysisFixtureData.CreateOperations(),
        ];
        BrewIngredientUsageRow[] allUsages =
        [
            .. BrewSessionDetailFixtureData.CreateUsages(),
            .. ActualResultFixtureData.CreateUsages(),
            .. usages,
        ];
        BrewUsageRevisionRow[] allRevs =
        [
            .. BrewSessionDetailFixtureData.CreateRevisions(),
            .. ActualResultFixtureData.CreateUsageRevisions(),
            .. newRevs,
        ];

        var opCreate = Assert.Single(allOps, o => o.Id == lateRev1.OperationId);
        var opCorrect = Assert.Single(allOps, o => o.Id == lateRev2.OperationId);
        Assert.Equal("Committed", opCreate.Status);
        Assert.Equal("Committed", opCorrect.Status);
        Assert.Equal(lateUsage.UserId, opCreate.UserId);
        Assert.Equal(lateUsage.UserId, opCorrect.UserId);
        Assert.Equal(lateUsage.BrewSessionId, opCreate.TargetSessionId);
        Assert.Equal(lateUsage.BrewSessionId, opCorrect.TargetSessionId);
        Assert.Equal(lateUsage.BrewPlanId, opCreate.TargetPlanId);
        Assert.Equal(lateUsage.BrewPlanId, opCorrect.TargetPlanId);
        Assert.Equal(opCreate.CommittedAt, lateRev1.CreatedAt);
        Assert.Equal(opCorrect.CommittedAt, lateRev2.CreatedAt);

        // Two brew_event rows: legacy null metadata on existing usage + v1 metadata on late-mapped usage
        var events = SessionAnalysisFixtureData.CreateBrewEvents();
        Assert.Equal(2, events.Count);
        try
        {
            var legacy = Assert.Single(events, e => e.Metadata is null);
            var legacyUsage = Assert.Single(allUsages, u => u.Id == legacy.UsageId);
            var legacyOp = Assert.Single(allOps, o => o.Id == legacy.OperationId);
            var legacyAfterRev = Assert.Single(
                allRevs,
                r => r.UsageId == legacyUsage.Id && r.OperationId == legacyOp.Id
            );
            Assert.Equal("IngredientUsageCorrected", legacy.Kind);
            Assert.Equal(SessionAnalysisFixtureIds.ExistingCorrectedUsage, legacyUsage.Id);
            Assert.Equal(SessionAnalysisFixtureIds.ExistingCorrectUsageOperation, legacyOp.Id);
            Assert.Equal(legacyUsage.UserId, legacy.UserId);
            Assert.Equal(legacyUsage.BrewSessionId, legacy.BrewSessionId);
            Assert.Equal(legacyUsage.CurrentRevisionId, legacyAfterRev.Id);
            Assert.Equal(legacyAfterRev.OccurredAt, legacy.OccurredAt);
            Assert.Equal(legacyAfterRev.CreatedAt, legacy.CreatedAt);
            Assert.NotEqual(
                allRevs.Single(r => r.UsageId == legacyUsage.Id && r.RevisionNumber == 1).Amount,
                legacyAfterRev.Amount
            );

            var v1 = Assert.Single(events, e => e.Metadata is not null);
            var v1Usage = Assert.Single(allUsages, u => u.Id == v1.UsageId);
            var v1Op = Assert.Single(allOps, o => o.Id == v1.OperationId);
            var v1AfterRev = Assert.Single(
                allRevs,
                r => r.UsageId == v1Usage.Id && r.OperationId == v1Op.Id
            );

            Assert.Equal("IngredientUsageCorrected", v1.Kind);
            Assert.Equal(lateUsage.Id, v1Usage.Id);
            Assert.NotEqual(legacyUsage.Id, v1Usage.Id);
            Assert.Equal(v1Usage.UserId, v1.UserId);
            Assert.Equal(v1Usage.BrewSessionId, v1.BrewSessionId);
            Assert.Equal(v1Op.UserId, v1.UserId);
            Assert.Equal(v1Op.TargetSessionId, v1.BrewSessionId);
            Assert.Equal("Committed", v1Op.Status);
            Assert.Equal(v1Usage.CurrentRevisionId, v1AfterRev.Id);
            Assert.Equal(v1Op.CommittedAt, v1AfterRev.CreatedAt);
            Assert.Equal(v1AfterRev.CreatedAt, v1Usage.UpdatedAt);
            Assert.Equal(v1AfterRev.CreatedAt, v1.CreatedAt);
            Assert.Equal(v1AfterRev.OccurredAt, v1.OccurredAt);
            Assert.Equal(
                $"Updated properties (notes) of usage '{v1AfterRev.OriginalName}'.",
                v1.Description
            );

            var root = v1.Metadata!.RootElement;
            Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
            Assert.Equal("Correct", root.GetProperty("action").GetString());
            Assert.False(root.GetProperty("explicitPlanLineDetach").GetBoolean());
            Assert.Equal(JsonValueKind.Null, root.GetProperty("voidRevisionId").ValueKind);

            var before = root.GetProperty("before");
            var after = root.GetProperty("after");
            Assert.Equal(v1Usage.Id.ToString("D"), before.GetProperty("usageId").GetString());
            Assert.Equal(v1Usage.Id.ToString("D"), after.GetProperty("usageId").GetString());
            var beforeRevId = Guid.Parse(before.GetProperty("revisionId").GetString()!);
            var afterRevId = Guid.Parse(after.GetProperty("revisionId").GetString()!);
            var beforeRev = Assert.Single(allRevs, r => r.Id == beforeRevId);
            var afterRev = Assert.Single(allRevs, r => r.Id == afterRevId);
            Assert.Equal(v1Usage.Id, beforeRev.UsageId);
            Assert.Equal(v1Usage.Id, afterRev.UsageId);
            Assert.Equal(v1AfterRev.Id, afterRev.Id);
            Assert.Equal(beforeRev.RevisionNumber + 1, afterRev.RevisionNumber);
            Assert.Equal(
                v1Usage.InventoryItemId!.Value.ToString("D"),
                before.GetProperty("inventoryItemId").GetString()
            );
            Assert.Equal(
                v1Usage.InventoryItemId!.Value.ToString("D"),
                after.GetProperty("inventoryItemId").GetString()
            );
            Assert.Equal(JsonValueKind.Null, before.GetProperty("planIngredientId").ValueKind);
            Assert.Equal(JsonValueKind.Null, after.GetProperty("planIngredientId").ValueKind);

            // Changes contain only { "notes": { "changed": true } } — no fabricated amount diff, no note text
            var changes = root.GetProperty("changes");
            var changeProps = changes.EnumerateObject().Select(p => p.Name).ToArray();
            Assert.Equal(["notes"], changeProps);
            var notesObj = changes.GetProperty("notes");
            Assert.Equal(["changed"], notesObj.EnumerateObject().Select(p => p.Name).ToArray());
            Assert.True(notesObj.GetProperty("changed").GetBoolean());

            var rawJson = v1.Metadata.RootElement.GetRawText();
            Assert.DoesNotContain(lateRev1.Notes!, rawJson, StringComparison.Ordinal);
            Assert.DoesNotContain(lateRev2.Notes!, rawJson, StringComparison.Ordinal);
        }
        finally
        {
            foreach (var ev in events)
            {
                ev.Metadata?.Dispose();
            }
        }

        // No legitimate stock transaction for OwnerAPilsnerPackage1 -> ledger stays empty
        Assert.Empty(SessionAnalysisFixtureData.CreateUsageLedgerAllocations());

        // OwnerC PreBoilGravity selection preserved in predecessor fixture
        Assert.Contains(
            ActualResultFixtureData.CreateMeasurementSelections(),
            s => s.Role == "PreBoilGravity"
        );
    }

    [Fact]
    public void Event_audit_links_match_actual_operations_usages_and_revisions()
    {
        BrewBotApp.Infrastructure.Persistence.Models.Identity.DomainOperationRow[] allOps =
        [
            .. ReadFixtureData.CreateOperations(),
            .. BrewSessionDetailFixtureData.CreateOperations(),
            .. BrewMeasurementFixtureData.CreateOperations(),
            .. InventoryHistoryFixtureData.CreateOperations(),
            .. ActualResultFixtureData.CreateOperations(),
            .. SessionAnalysisFixtureData.CreateOperations(),
        ];
        BrewIngredientUsageRow[] allUsages =
        [
            .. BrewSessionDetailFixtureData.CreateUsages(),
            .. ActualResultFixtureData.CreateUsages(),
            .. SessionAnalysisFixtureData.CreateUsages(),
        ];
        BrewUsageRevisionRow[] allRevs =
        [
            .. BrewSessionDetailFixtureData.CreateRevisions(),
            .. ActualResultFixtureData.CreateUsageRevisions(),
            .. SessionAnalysisFixtureData.CreateUsageRevisions(),
        ];

        var events = SessionAnalysisFixtureData.CreateBrewEvents();
        try
        {
            var v1 = Assert.Single(events, e => e.Metadata is not null);
            var v1Usage = Assert.Single(allUsages, u => u.Id == v1.UsageId);
            var v1Op = Assert.Single(allOps, o => o.Id == v1.OperationId);
            var v1AfterRev = Assert.Single(
                allRevs,
                r => r.UsageId == v1Usage.Id && r.OperationId == v1Op.Id
            );

            Assert.Equal(SessionAnalysisFixtureIds.UsageNullCanonical, v1Usage.Id);
            Assert.Equal(v1Usage.CurrentRevisionId, v1AfterRev.Id);
            Assert.Equal(v1Op.CommittedAt, v1AfterRev.CreatedAt);
            Assert.Equal(v1AfterRev.CreatedAt, v1.CreatedAt);
            Assert.Equal(v1AfterRev.OccurredAt, v1.OccurredAt);
            var root = v1.Metadata!.RootElement;
            Assert.Equal(
                v1AfterRev.Id.ToString("D"),
                root.GetProperty("after").GetProperty("revisionId").GetString()
            );
            var beforeRevId = Guid.Parse(
                root.GetProperty("before").GetProperty("revisionId").GetString()!
            );
            var beforeRev = Assert.Single(allRevs, r => r.Id == beforeRevId);
            Assert.Equal(v1Usage.Id, beforeRev.UsageId);
            Assert.Equal(beforeRev.RevisionNumber + 1, v1AfterRev.RevisionNumber);
        }
        finally
        {
            foreach (var ev in events)
            {
                ev.Metadata?.Dispose();
            }
        }
    }

    [Fact]
    public void Composition_is_order_independent_and_detects_changed_deleted_extra_and_nullable_rows()
    {
        var predecessor = ReadFixtureProfiles
            .GenerateExpectedManifest(ReadFixtureProfiles.ActualResultsId)
            .Tables;
        var refs = SessionAnalysisFixtureData.CreateIngredientReferences();
        var events = SessionAnalysisFixtureData.CreateBrewEvents();
        var ledger = SessionAnalysisFixtureData.CreateUsageLedgerAllocations();

        try
        {
            var forward = SessionAnalysisFixtureProfileData.Compose(
                predecessor,
                refs,
                events,
                ledger
            );
            var reversed = SessionAnalysisFixtureProfileData.Compose(
                predecessor.Reverse().ToArray(),
                refs.Reverse().ToArray(),
                events.Reverse().ToArray(),
                ledger
            );
            Assert.Equal(36, forward.Count);
            Assert.Equal(forward, reversed);

            // Deleted row detected
            var deleted = SessionAnalysisFixtureProfileData.Compose(
                predecessor,
                refs.Take(1),
                events,
                ledger
            );
            Assert.NotEqual(
                forward.Single(t => t.TableName == "ingredient_reference"),
                deleted.Single(t => t.TableName == "ingredient_reference")
            );

            // Extra row detected
            var extraLedger = new UsageLedgerAllocationRow
            {
                Id = Guid.NewGuid(),
                UserId = ReadFixtureIds.OwnerA,
                UsageId = SessionAnalysisFixtureIds.UsageNullCanonical,
                InventoryItemId = ReadFixtureIds.OwnerAPilsnerPackage1,
                TransactionId = Guid.NewGuid(),
                OperationId = SessionAnalysisFixtureIds.OpNullCanonicalUsage,
                LineNumber = 0,
                ConsumedDelta = 50m,
                Kind = "StockEffect",
                CreatedAt = DateTimeOffset.UnixEpoch,
            };
            var withExtra = SessionAnalysisFixtureProfileData.Compose(
                predecessor,
                refs,
                events,
                [extraLedger]
            );
            Assert.Equal(
                1,
                withExtra.Single(t => t.TableName == "usage_ledger_allocation").RowCount
            );
            Assert.NotEqual(
                forward.Single(t => t.TableName == "usage_ledger_allocation").ContentSha256,
                withExtra.Single(t => t.TableName == "usage_ledger_allocation").ContentSha256
            );

            // Changed nullable / UTC / decimal values detected
            var changedRef = CopyRef(refs[0]);
            changedRef.ColorEbc = changedRef.ColorEbc + 0.001m;
            var changedRefManifest = SessionAnalysisFixtureProfileData.Compose(
                predecessor,
                [changedRef, refs[1]],
                events,
                ledger
            );
            Assert.NotEqual(
                forward.Single(t => t.TableName == "ingredient_reference").ContentSha256,
                changedRefManifest.Single(t => t.TableName == "ingredient_reference").ContentSha256
            );

            // JSON null vs SQL NULL detected on brew_event.metadata
            using var jsonNull = JsonDocument.Parse("null");
            var legacyIdx = events.ToList().FindIndex(e => e.Metadata is null);
            var evCopy = CopyEvent(events[legacyIdx], jsonNull);
            var replacedEvents = events.Select((e, i) => i == legacyIdx ? evCopy : e).ToArray();
            var nullVsJsonNull = SessionAnalysisFixtureProfileData.Compose(
                predecessor,
                refs,
                replacedEvents,
                ledger
            );
            Assert.NotEqual(
                forward.Single(t => t.TableName == "brew_event").ContentSha256,
                nullVsJsonNull.Single(t => t.TableName == "brew_event").ContentSha256
            );
        }
        finally
        {
            foreach (var ev in events)
            {
                ev.Metadata?.Dispose();
            }
        }
    }

    private static IngredientReferenceRow CopyRef(IngredientReferenceRow r) =>
        new()
        {
            Id = r.Id,
            CanonicalIngredientId = r.CanonicalIngredientId,
            RevisionNumber = r.RevisionNumber,
            IngredientKind = r.IngredientKind,
            ManufacturerName = r.ManufacturerName,
            CountryOfOrigin = r.CountryOfOrigin,
            Form = r.Form,
            CropYear = r.CropYear,
            AlphaAcidPercent = r.AlphaAcidPercent,
            ColorEbc = r.ColorEbc,
            ExtractPercent = r.ExtractPercent,
            ExtractBasis = r.ExtractBasis,
            MoisturePercent = r.MoisturePercent,
            ConcentrationPercent = r.ConcentrationPercent,
            ConcentrationBasis = r.ConcentrationBasis,
            DensityGPerMl = r.DensityGPerMl,
            GrainState = r.GrainState,
            SourceDocumentVersionId = r.SourceDocumentVersionId,
            SourceLocator = r.SourceLocator,
            EffectiveFrom = r.EffectiveFrom,
            CreatedAt = r.CreatedAt,
        };

    private static BrewEventRow CopyEvent(BrewEventRow e, JsonDocument? metadata) =>
        new()
        {
            Id = e.Id,
            UserId = e.UserId,
            BrewSessionId = e.BrewSessionId,
            OperationId = e.OperationId,
            Kind = e.Kind,
            OccurredAt = e.OccurredAt,
            Description = e.Description,
            StepId = e.StepId,
            UsageId = e.UsageId,
            MeasurementId = e.MeasurementId,
            Metadata = metadata,
            CreatedAt = e.CreatedAt,
        };
}
