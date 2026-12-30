using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed partial class BrewSessionUsageAutoRecalculationTests
{
    [Fact]
    public async Task Correction_event_metadata_records_AA_only_change_without_misleading_amount_description_or_extra_stock()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRecordImpactRepo(
            session,
            db,
            new TestUsageConfirmationContext(),
            new MutableTimeProvider(baseNow)
        );

        var rec = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "evt-aa-init",
                1L,
                "Tracked",
                package1Id,
                amount: 20m,
                alphaAcid: 12m,
                occurredAt: boilStart
            )
        );
        Assert.True(rec.IsSuccess);
        var usageId = rec.Value!.Usage!.UsageId;
        var initRevId = rec.Value.Usage.RevisionId;
        var txCountBefore = session.Transactions.Count;
        var allocCountBefore = session.Allocations.Count;

        var aaCmd = CreateCorrectCmd("evt-aa-corr", usageId, 2L) with
        {
            AlphaAcidPercent = BrewSessionFieldPatch<decimal?>.Of(14m),
            Reason = "bag label check",
        };
        var corr = await repo.CorrectIngredientUsageAsync(ownerId, aaCmd);
        Assert.True(corr.IsSuccess, $"corr failed: {corr.Error}");
        Assert.Equal(txCountBefore, session.Transactions.Count);
        Assert.Equal(allocCountBefore, session.Allocations.Count);

        var ev = Assert.Single(session.Events, e => e.OperationId == corr.Value!.OperationId);
        Assert.Equal("IngredientUsageCorrected", ev.Kind);
        Assert.Equal(usageId, ev.UsageId);
        Assert.Equal(sessionId, ev.BrewSessionId);
        Assert.DoesNotContain("to 20 g", ev.Description, StringComparison.OrdinalIgnoreCase);

        var rawJson = session.EventMetadataJsonById[ev.Id];
        Assert.NotNull(rawJson);
        using var doc = JsonDocument.Parse(rawJson!);
        var root = doc.RootElement;
        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("Correct", root.GetProperty("action").GetString());
        Assert.Equal("bag label check", root.GetProperty("reason").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("voidRevisionId").ValueKind);

        var before = root.GetProperty("before");
        Assert.Equal(usageId.ToString("D"), before.GetProperty("usageId").GetString());
        Assert.Equal(initRevId.ToString("D"), before.GetProperty("revisionId").GetString());
        Assert.Equal(package1Id.ToString("D"), before.GetProperty("inventoryItemId").GetString());
        Assert.Equal(planIngId.ToString("D"), before.GetProperty("planIngredientId").GetString());

        var after = root.GetProperty("after");
        Assert.Equal(usageId.ToString("D"), after.GetProperty("usageId").GetString());
        Assert.Equal(
            corr.Value!.Usage!.RevisionId.ToString("D"),
            after.GetProperty("revisionId").GetString()
        );
        Assert.Equal(package1Id.ToString("D"), after.GetProperty("inventoryItemId").GetString());
        Assert.Equal(planIngId.ToString("D"), after.GetProperty("planIngredientId").GetString());

        var changes = root.GetProperty("changes");
        var changeNames = changes.EnumerateObject().Select(p => p.Name).ToArray();
        Assert.Equal(["alphaAcidPercent"], changeNames);
        Assert.Equal(12m, changes.GetProperty("alphaAcidPercent").GetProperty("old").GetDecimal());
        Assert.Equal(14m, changes.GetProperty("alphaAcidPercent").GetProperty("new").GetDecimal());

        // Replay does not duplicate or alter the event
        var eventCountBeforeReplay = session.Events.Count;
        var replay = await repo.CorrectIngredientUsageAsync(ownerId, aaCmd);
        Assert.True(replay.IsSuccess && replay.Value!.WasReplayed);
        Assert.Equal(eventCountBeforeReplay, session.Events.Count);
        Assert.Equal(rawJson, session.EventMetadataJsonById[ev.Id]);
    }

    [Fact]
    public async Task Correction_event_metadata_handles_multi_field_clear_notes_marker_null_reason_detach_culture_swap_void_and_rollback()
    {
        var previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ru-RU");

            var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
            session.Packages.Single(p => p.Id == package2Id).AlphaAcidPercent = null;
            session.Packages.Single(p => p.Id == package2Id).ManufacturerName = "Other Maltster";

            using var db = CreateDummyDbContext(baseNow);
            var repo = CreateRecordImpactRepo(
                session,
                db,
                new TestUsageConfirmationContext(),
                new MutableTimeProvider(baseNow)
            );

            var rec = await repo.RecordIngredientUsageAsync(
                ownerId,
                CreateRecordCmd(
                    "evt-full-init",
                    1L,
                    "Tracked",
                    package1Id,
                    amount: 20m,
                    alphaAcid: 12m,
                    form: "WholeLeaf",
                    occurredAt: boilStart
                )
            );
            Assert.True(rec.IsSuccess);
            var usageId = rec.Value!.Usage!.UsageId;
            var initRevId = rec.Value.Usage.RevisionId;

            // 1. Multiple changes: same form (no diff!), clear AA to null, set notes (marker only, no free text!),
            //    null reason (must NOT infer from notes!), explicit detach, fractional decimal under ru-RU!
            var newOccurredAt = boilStart.AddMinutes(5);
            var corr1 = await repo.CorrectIngredientUsageAsync(
                ownerId,
                CreateCorrectCmd("evt-multi", usageId, 2L, newAmount: 18.5m) with
                {
                    Form = BrewSessionFieldPatch<string?>.Of("WholeLeaf"), // same value -> NOT in changes!
                    AlphaAcidPercent = BrewSessionFieldPatch<decimal?>.Of(null),
                    ManufacturerName = BrewSessionFieldPatch<string?>.Of("Yakima Chief"),
                    CountryOfOrigin = BrewSessionFieldPatch<string?>.Of("US"),
                    CropYear = BrewSessionFieldPatch<int?>.Of(2025),
                    OccurredAt = BrewSessionFieldPatch<DateTimeOffset?>.Of(newOccurredAt),
                    Notes = BrewSessionFieldPatch<string?>.Of("SECRET_NOTE_TEXT_DO_NOT_COPY"),
                    PlanIngredientId = BrewSessionFieldPatch<Guid?>.Of(null),
                    Reason = null,
                }
            );
            Assert.True(corr1.IsSuccess, $"corr1 failed: {corr1.Error}");
            var corr1RevId = corr1.Value!.Usage!.RevisionId;
            Assert.NotEqual(initRevId, corr1RevId);
            var corr1RevRow = session.UsageRevisions.Single(r => r.Id == corr1RevId);
            Assert.Equal(usageId, corr1RevRow.UsageId);
            Assert.False(corr1RevRow.IsVoid);
            Assert.Equal(corr1.Value.OperationId, corr1RevRow.OperationId);
            Assert.Equal(corr1RevId, session.Usages.Single(u => u.Id == usageId).CurrentRevisionId);

            var ev1 = Assert.Single(session.Events, e => e.OperationId == corr1.Value.OperationId);
            var json1 = session.EventMetadataJsonById[ev1.Id]!;
            Assert.DoesNotContain("SECRET_NOTE_TEXT_DO_NOT_COPY", json1, StringComparison.Ordinal);
            Assert.DoesNotContain("18,5", json1, StringComparison.Ordinal);
            using (var doc1 = JsonDocument.Parse(json1))
            {
                var r1 = doc1.RootElement;
                Assert.Equal("Correct", r1.GetProperty("action").GetString());
                Assert.Equal(JsonValueKind.Null, r1.GetProperty("reason").ValueKind);
                Assert.Equal(JsonValueKind.Null, r1.GetProperty("voidRevisionId").ValueKind);
                Assert.True(r1.GetProperty("explicitPlanLineDetach").GetBoolean());
                Assert.Equal(
                    usageId.ToString("D"),
                    r1.GetProperty("before").GetProperty("usageId").GetString()
                );
                Assert.Equal(
                    initRevId.ToString("D"),
                    r1.GetProperty("before").GetProperty("revisionId").GetString()
                );
                Assert.Equal(
                    usageId.ToString("D"),
                    r1.GetProperty("after").GetProperty("usageId").GetString()
                );
                Assert.Equal(
                    corr1RevId.ToString("D"),
                    r1.GetProperty("after").GetProperty("revisionId").GetString()
                );
                Assert.Equal(
                    planIngId.ToString("D"),
                    r1.GetProperty("before").GetProperty("planIngredientId").GetString()
                );
                Assert.Equal(
                    JsonValueKind.Null,
                    r1.GetProperty("after").GetProperty("planIngredientId").ValueKind
                );
                var c1 = r1.GetProperty("changes");
                Assert.False(c1.TryGetProperty("form", out _));
                Assert.Equal(18.5m, c1.GetProperty("amount").GetProperty("new").GetDecimal());
                Assert.Equal(
                    JsonValueKind.Number,
                    c1.GetProperty("amount").GetProperty("new").ValueKind
                );
                Assert.Equal(
                    JsonValueKind.Null,
                    c1.GetProperty("alphaAcidPercent").GetProperty("new").ValueKind
                );
                Assert.Equal(
                    12m,
                    c1.GetProperty("alphaAcidPercent").GetProperty("old").GetDecimal()
                );
                Assert.Equal(
                    "Yakima Chief",
                    c1.GetProperty("manufacturerName").GetProperty("new").GetString()
                );
                Assert.Equal(
                    "US",
                    c1.GetProperty("countryOfOrigin").GetProperty("new").GetString()
                );
                Assert.Equal(2025, c1.GetProperty("cropYear").GetProperty("new").GetInt32());
                Assert.Equal(
                    newOccurredAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
                    c1.GetProperty("occurredAt").GetProperty("new").GetString()
                );
                Assert.True(c1.GetProperty("notes").GetProperty("changed").GetBoolean());
                Assert.Equal(
                    JsonValueKind.Null,
                    c1.GetProperty("planIngredientId").GetProperty("new").ValueKind
                );
            }

            // 2. PackageSwap: old/new usage IDs, voidRevisionId, unknown AA on replacement recorded as null
            var swap = await repo.CorrectIngredientUsageAsync(
                ownerId,
                CreateCorrectCmd(
                    "evt-swap",
                    usageId,
                    3L,
                    newAmount: 18.5m,
                    replacementPackageId: package2Id
                ) with
                {
                    Reason = "switched bag",
                }
            );
            Assert.True(swap.IsSuccess, $"swap failed: {swap.Error}");
            var newUsageId = swap.Value!.Usage!.UsageId;
            var swapActiveRevId = swap.Value.Usage.RevisionId;
            Assert.Equal(usageId, swap.Value.VoidedUsageId);
            Assert.NotEqual(usageId, newUsageId);
            var voidRevOnOldRow = session.UsageRevisions.Single(r =>
                r.UsageId == usageId && r.IsVoid
            );
            var voidRevOnOld = voidRevOnOldRow.Id;
            var swapActiveRevRow = session.UsageRevisions.Single(r => r.Id == swapActiveRevId);
            Assert.Equal(usageId, voidRevOnOldRow.UsageId);
            Assert.Equal(swap.Value.OperationId, voidRevOnOldRow.OperationId);
            Assert.Equal(
                voidRevOnOld,
                session.Usages.Single(u => u.Id == usageId).CurrentRevisionId
            );
            Assert.Equal(newUsageId, swapActiveRevRow.UsageId);
            Assert.False(swapActiveRevRow.IsVoid);
            Assert.Equal(swap.Value.OperationId, swapActiveRevRow.OperationId);
            Assert.Equal(
                swapActiveRevId,
                session.Usages.Single(u => u.Id == newUsageId).CurrentRevisionId
            );
            Assert.NotEqual(initRevId, voidRevOnOld);
            Assert.NotEqual(corr1RevId, voidRevOnOld);
            Assert.NotEqual(voidRevOnOld, swapActiveRevId);

            var evSwap = Assert.Single(
                session.Events,
                e => e.OperationId == swap.Value.OperationId
            );
            Assert.Equal("IngredientUsagePackageReplaced", evSwap.Kind);
            Assert.Equal(newUsageId, evSwap.UsageId);
            var detachedSwapSnapshot = session.ReadDurableSnapshot();
            AssertCorrectionEventLineage(
                detachedSwapSnapshot,
                Assert.Single(detachedSwapSnapshot.Events, e => e.Id == evSwap.Id),
                ownerId,
                swap.Value.OperationId!.Value,
                "PackageSwap",
                usageId,
                corr1RevId
            );
            using (var docSwap = JsonDocument.Parse(session.EventMetadataJsonById[evSwap.Id]!))
            {
                var rs = docSwap.RootElement;
                Assert.Equal("PackageSwap", rs.GetProperty("action").GetString());
                Assert.Equal("switched bag", rs.GetProperty("reason").GetString());
                Assert.Equal(
                    voidRevOnOld.ToString("D"),
                    rs.GetProperty("voidRevisionId").GetString()
                );
                Assert.Equal(
                    usageId.ToString("D"),
                    rs.GetProperty("before").GetProperty("usageId").GetString()
                );
                var swapBeforeRevId = rs.GetProperty("before")
                    .GetProperty("revisionId")
                    .GetString();
                Assert.Equal(corr1RevId.ToString("D"), swapBeforeRevId);
                Assert.NotEqual(initRevId.ToString("D"), swapBeforeRevId);
                Assert.Equal(
                    newUsageId.ToString("D"),
                    rs.GetProperty("after").GetProperty("usageId").GetString()
                );
                var swapAfterRevId = rs.GetProperty("after").GetProperty("revisionId").GetString();
                Assert.Equal(swapActiveRevId.ToString("D"), swapAfterRevId);
                Assert.NotEqual(voidRevOnOld.ToString("D"), swapAfterRevId);
                Assert.Equal(
                    package1Id.ToString("D"),
                    rs.GetProperty("before").GetProperty("inventoryItemId").GetString()
                );
                Assert.Equal(
                    package2Id.ToString("D"),
                    rs.GetProperty("after").GetProperty("inventoryItemId").GetString()
                );
                var cs = rs.GetProperty("changes");
                Assert.Equal(
                    "Other Maltster",
                    cs.GetProperty("manufacturerName").GetProperty("new").GetString()
                );
                Assert.Equal(
                    JsonValueKind.Null,
                    cs.GetProperty("countryOfOrigin").GetProperty("new").ValueKind
                );
            }

            // 3. Void: lifecycle transition -> after = null, voidRevisionId set, changes = {}
            var voided = await repo.CorrectIngredientUsageAsync(
                ownerId,
                CreateCorrectCmd("evt-void", newUsageId, 4L, voidUsage: true) with
                {
                    Reason = "duplicate entry",
                }
            );
            Assert.True(voided.IsSuccess, $"voided failed: {voided.Error}");
            Assert.Null(voided.Value!.Usage);
            Assert.Equal(newUsageId, voided.Value.VoidedUsageId);
            var voidRevOnNewRow = session.UsageRevisions.Single(r =>
                r.UsageId == newUsageId && r.IsVoid
            );
            var voidRevOnNew = voidRevOnNewRow.Id;
            Assert.Equal(newUsageId, voidRevOnNewRow.UsageId);
            Assert.Equal(voided.Value.OperationId, voidRevOnNewRow.OperationId);
            Assert.Equal(
                voidRevOnNew,
                session.Usages.Single(u => u.Id == newUsageId).CurrentRevisionId
            );
            Assert.NotEqual(voidRevOnOld, voidRevOnNew);
            Assert.NotEqual(swapActiveRevId, voidRevOnNew);

            var evVoid = Assert.Single(
                session.Events,
                e => e.OperationId == voided.Value.OperationId
            );
            Assert.Equal("IngredientUsageVoided", evVoid.Kind);
            Assert.Equal(newUsageId, evVoid.UsageId);
            using (var docVoid = JsonDocument.Parse(session.EventMetadataJsonById[evVoid.Id]!))
            {
                var rv = docVoid.RootElement;
                Assert.Equal("Void", rv.GetProperty("action").GetString());
                Assert.Equal("duplicate entry", rv.GetProperty("reason").GetString());
                Assert.Equal(
                    newUsageId.ToString("D"),
                    rv.GetProperty("before").GetProperty("usageId").GetString()
                );
                var voidBeforeRevId = rv.GetProperty("before")
                    .GetProperty("revisionId")
                    .GetString();
                Assert.Equal(swapActiveRevId.ToString("D"), voidBeforeRevId);
                Assert.NotEqual(voidRevOnNew.ToString("D"), voidBeforeRevId);
                Assert.Equal(JsonValueKind.Null, rv.GetProperty("after").ValueKind);
                Assert.Equal(
                    voidRevOnNew.ToString("D"),
                    rv.GetProperty("voidRevisionId").GetString()
                );
                Assert.Empty(rv.GetProperty("changes").EnumerateObject());
            }

            // 4. Failed gate (insufficient stock) leaves no persisted event
            var eventsBeforeFail = session.Events.Count;
            var legSession = CreateStandardSession("Brewing", concurrencyVersion: 1L);
            legSession.Packages.Single(p => p.Id == package1Id).CurrentAmount = 5m;
            var legRec = await CreateRecordImpactRepo(
                    legSession,
                    CreateDummyDbContext(baseNow),
                    new TestUsageConfirmationContext(),
                    new MutableTimeProvider(baseNow)
                )
                .RecordIngredientUsageAsync(
                    ownerId,
                    CreateRecordCmd(
                        "evt-short-init",
                        1L,
                        "Tracked",
                        package1Id,
                        amount: 5m,
                        alphaAcid: 12m,
                        occurredAt: boilStart
                    )
                );
            Assert.True(legRec.IsSuccess);
            var legEventsBefore = legSession.Events.Count;
            var shortCorr = await CreateRecordImpactRepo(
                    legSession,
                    CreateDummyDbContext(baseNow),
                    new TestUsageConfirmationContext(),
                    new MutableTimeProvider(baseNow)
                )
                .CorrectIngredientUsageAsync(
                    ownerId,
                    CreateCorrectCmd(
                        "evt-short-corr",
                        legRec.Value!.Usage!.UsageId,
                        2L,
                        newAmount: 50m
                    )
                );
            Assert.Equal(
                BrewIngredientUsageOperationStatus.InsufficientPhysicalStock,
                shortCorr.Value!.Status
            );
            Assert.Equal(legEventsBefore, legSession.Events.Count);
            Assert.Equal(eventsBeforeFail, session.Events.Count);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    [Fact]
    public async Task Correction_event_metadata_preserves_legacy_rev1_recovered_line_as_before_and_after_when_omitted()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        var resA = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = planIngId,
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 20m,
            FulfilledAmount = 20m,
            ReservedAmount = 0m,
            RequiredUnit = "g",
            Status = "Fulfilled",
            ConcurrencyVersion = 1L,
            UpdatedAt = baseNow,
        };
        session.Reservations.Add(resA);
        var usageId = Guid.NewGuid();
        var rev1Id = Guid.NewGuid();
        var op1Id = Guid.NewGuid();
        session.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = usageId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = null, // legacy null
                InventoryItemId = package1Id,
                CanonicalIngredientId = canonicalHopId,
                StockMode = "Tracked",
                CurrentRevisionId = rev1Id,
                ConcurrencyVersion = 1L,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
            }
        );
        session.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = rev1Id,
                UserId = ownerId,
                UsageId = usageId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = op1Id,
                OriginalName = "Cascade A",
                CanonicalAtUseId = canonicalHopId,
                Amount = 20m,
                Unit = "g",
                IngredientKind = "Hop",
                AlphaAcidPercent = 12m,
                IsVoid = false,
                CreatedAt = baseNow,
            }
        );
        var tx1Id = Guid.NewGuid();
        session.Transactions.Add(
            new InventoryTransactionRow
            {
                Id = tx1Id,
                UserId = ownerId,
                InventoryItemId = package1Id,
                OperationId = op1Id,
                LineNumber = 0,
                Kind = "BrewUsage",
                AmountDelta = -20m,
                Reason = "Brew session usage: Cascade A",
                CreatedAt = baseNow,
            }
        );
        session.Allocations.Add(
            new UsageLedgerAllocationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                UsageId = usageId,
                InventoryItemId = package1Id,
                TransactionId = tx1Id,
                OperationId = op1Id,
                LineNumber = 0,
                ConsumedDelta = 20m,
                Kind = "StockEffect",
                CreatedAt = baseNow,
            }
        );
        session.ReservationEvents.Add(
            new ReservationEventRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                ReservationId = resA.Id,
                OperationId = op1Id,
                ReservedDelta = -20m,
                FulfilledDelta = 20m,
                Reason = "SessionUsageFulfillment",
                CreatedAt = baseNow,
            }
        );

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRecordImpactRepo(
            session,
            db,
            new TestUsageConfirmationContext(),
            new MutableTimeProvider(baseNow)
        );
        var corr = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("evt-leg-omit", usageId, 1L) with
            {
                AlphaAcidPercent = BrewSessionFieldPatch<decimal?>.Of(13m),
            }
        );
        Assert.True(corr.IsSuccess, $"corr failed: {corr.Error}");
        var ev = Assert.Single(session.Events, e => e.OperationId == corr.Value!.OperationId);
        using var doc = JsonDocument.Parse(session.EventMetadataJsonById[ev.Id]!);
        var root = doc.RootElement;
        Assert.False(root.GetProperty("explicitPlanLineDetach").GetBoolean());
        Assert.Equal(
            planIngId.ToString("D"),
            root.GetProperty("before").GetProperty("planIngredientId").GetString()
        );
        Assert.Equal(
            planIngId.ToString("D"),
            root.GetProperty("after").GetProperty("planIngredientId").GetString()
        );
        Assert.False(root.GetProperty("changes").TryGetProperty("planIngredientId", out _));
        Assert.Equal(
            13m,
            root.GetProperty("changes")
                .GetProperty("alphaAcidPercent")
                .GetProperty("new")
                .GetDecimal()
        );
    }

    [Fact]
    public async Task Correction_event_late_recalculation_failure_rolls_back_flushed_metadata_for_Correct_Void_and_PackageSwap_while_success_persists_it()
    {
        var failure = new CommandError(CommandFailureKind.InvalidData, "BrewPlanId");

        async Task AssertLateStageFailureRollsBackCorrectionEventAsync(
            string keyPrefix,
            string expectedEventKind,
            string expectedAction,
            Func<Guid, PreparedCorrectBrewIngredientUsage> createCommand
        )
        {
            var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
            using var dbRecord = CreateDummyDbContext(baseNow);
            var recordRepo = CreateRealRepo(session, dbOverride: dbRecord);

            var rec = await recordRepo.RecordIngredientUsageAsync(
                ownerId,
                CreateRecordCmd(
                    $"{keyPrefix}-rec",
                    1L,
                    "Tracked",
                    package1Id,
                    amount: 20m,
                    alphaAcid: 12m,
                    occurredAt: boilStart
                )
            );
            Assert.True(rec.IsSuccess, $"record failed: {rec.Error}");
            var usageId = rec.Value!.Usage!.UsageId;

            var afterRecord = session.ReadDurableSnapshot();
            var originalRecordEvent = Assert.Single(afterRecord.Events);
            Assert.Equal("IngredientUsageRecorded", originalRecordEvent.Kind);
            Assert.Equal(rec.Value.OperationId, originalRecordEvent.OperationId);
            Assert.Null(originalRecordEvent.MetadataJson);

            // Seed a prior committed correction with non-empty metadata so rollback proves non-empty payload preservation.
            using var dbPriorCorr = CreateDummyDbContext(baseNow);
            var priorCorrRepo = CreateRealRepo(session, dbOverride: dbPriorCorr);
            var priorCorr = await priorCorrRepo.CorrectIngredientUsageAsync(
                ownerId,
                CreateCorrectCmd($"{keyPrefix}-prior-corr", usageId, 2L, newAmount: 22m) with
                {
                    Reason = "baseline scale adjustment",
                }
            );
            Assert.True(priorCorr.IsSuccess, $"prior correction failed: {priorCorr.Error}");
            var beforeRevId = priorCorr.Value!.Usage!.RevisionId;

            var baseline = session.ReadDurableSnapshot();
            Assert.Equal(2, baseline.Events.Length);
            Assert.Contains(originalRecordEvent, baseline.Events);
            var preexistingCorrEvent = Assert.Single(
                baseline.Events,
                e => e.OperationId == priorCorr.Value.OperationId
            );
            Assert.Equal("IngredientUsageCorrected", preexistingCorrEvent.Kind);
            Assert.False(string.IsNullOrWhiteSpace(preexistingCorrEvent.MetadataJson));
            var commitsBefore = session.CommitCount;
            var rollbacksBefore = session.RollbackCount;
            Assert.Equal(2, commitsBefore);
            Assert.Equal(0, rollbacksBefore);

            using var dbFail = CreateDummyDbContext(baseNow);
            var spy = new SpyWriter(inner: null, failWith: failure, session: session);
            var failingRepo = CreateRepoWithSpyWriter(session, dbFail, spy);

            var res = await failingRepo.CorrectIngredientUsageAsync(
                ownerId,
                createCommand(usageId)
            );

            // Exact error, single spy call, rollback without extra commit, tentative state discarded.
            Assert.False(res.IsSuccess);
            Assert.Equal(failure, res.Error);
            Assert.Equal(1, spy.CallCount);
            Assert.Equal(spy.FlushCountAtEntry.Single(), session.FlushCount);
            Assert.Equal(commitsBefore, session.CommitCount);
            Assert.Equal(rollbacksBefore + 1, session.RollbackCount);
            Assert.Null(session.TentativeSnapshot);

            // Observe the new correction event and frozen metadata at flush BEFORE spy failure.
            var tentative = spy.TentativeAtEntry.Single();
            var baselineOpIds = baseline.Operations.Select(o => o.Id).ToHashSet();
            var baselineEventIds = baseline.Events.Select(e => e.Id).ToHashSet();
            var newOp = Assert.Single(tentative.Operations, o => !baselineOpIds.Contains(o.Id));
            var newEvent = Assert.Single(tentative.Events, e => !baselineEventIds.Contains(e.Id));
            Assert.Equal(expectedEventKind, newEvent.Kind);
            AssertCorrectionEventLineage(
                tentative,
                newEvent,
                ownerId,
                newOp.Id,
                expectedAction,
                usageId,
                beforeRevId
            );

            // Committed durable snapshot (including EventSnap.MetadataJson) matches baseline:
            // preexisting non-empty correction event preserved, flushed correction event never durable.
            // Tracked in-memory list still holds the added row (in-memory UoW rollback, not physical DB rollback).
            var durableAfter = session.ReadDurableSnapshot();
            AssertSnapshotsEqual(baseline, durableAfter);
            var survivingCorrEvent = Assert.Single(
                durableAfter.Events,
                e => e.Id == preexistingCorrEvent.Id
            );
            Assert.Equal(preexistingCorrEvent.MetadataJson, survivingCorrEvent.MetadataJson);
            Assert.DoesNotContain(durableAfter.Events, e => e.Id == newEvent.Id);
            Assert.Contains(session.Events, e => e.Id == newEvent.Id);
        }

        // 1. Standard Correct late recalculation failure
        await AssertLateStageFailureRollsBackCorrectionEventAsync(
            "late-fail-corr",
            "IngredientUsageCorrected",
            "Correct",
            usageId =>
                CreateCorrectCmd("late-fail-corr-cmd", usageId, 3L, newAmount: 25m) with
                {
                    Reason = "scale check",
                }
        );

        // 2. Void late recalculation failure
        await AssertLateStageFailureRollsBackCorrectionEventAsync(
            "late-fail-void",
            "IngredientUsageVoided",
            "Void",
            usageId =>
                CreateCorrectCmd("late-fail-void-cmd", usageId, 3L, voidUsage: true) with
                {
                    Reason = "wrong entry",
                }
        );

        // 3. PackageSwap late recalculation failure
        await AssertLateStageFailureRollsBackCorrectionEventAsync(
            "late-fail-swap",
            "IngredientUsagePackageReplaced",
            "PackageSwap",
            usageId =>
                CreateCorrectCmd(
                    "late-fail-swap-cmd",
                    usageId,
                    3L,
                    newAmount: 22m,
                    replacementPackageId: package2Id
                ) with
                {
                    Reason = "other bag",
                }
        );

        // 4. Successful path controls: flushed correction events and their metadata persist durably on commit
        // for Correct, PackageSwap, and Void, verified against committed snapshot lineage.
        {
            var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
            using var dbRecord = CreateDummyDbContext(baseNow);
            var recordRepo = CreateRealRepo(session, dbOverride: dbRecord);

            var rec = await recordRepo.RecordIngredientUsageAsync(
                ownerId,
                CreateRecordCmd(
                    "late-ok-rec",
                    1L,
                    "Tracked",
                    package1Id,
                    amount: 20m,
                    alphaAcid: 12m,
                    occurredAt: boilStart
                )
            );
            Assert.True(rec.IsSuccess, $"record failed: {rec.Error}");
            var usageId = rec.Value!.Usage!.UsageId;
            var initRevId = rec.Value.Usage.RevisionId;

            var afterRecord = session.ReadDurableSnapshot();
            var originalRecordEvent = Assert.Single(afterRecord.Events);
            Assert.Equal("IngredientUsageRecorded", originalRecordEvent.Kind);
            Assert.Equal(rec.Value.OperationId, originalRecordEvent.OperationId);
            Assert.Null(originalRecordEvent.MetadataJson);

            // 4a. Committed Correct
            using var dbOkCorr = CreateDummyDbContext(baseNow);
            var (okCorrRepo, corrSpy) = CreateRealRepoWithForwardingSpy(session, dbOkCorr);
            var okCorr = await okCorrRepo.CorrectIngredientUsageAsync(
                ownerId,
                CreateCorrectCmd("late-ok-corr", usageId, 2L, newAmount: 25m) with
                {
                    Reason = "confirmed weight",
                }
            );
            Assert.True(okCorr.IsSuccess, $"okCorr failed: {okCorr.Error}");
            Assert.Equal(1, corrSpy.CallCount);
            Assert.Equal(2, session.CommitCount);
            Assert.Equal(0, session.RollbackCount);
            Assert.Null(session.TentativeSnapshot);

            var durableAfterCorr = session.ReadDurableSnapshot();
            Assert.Equal(2, durableAfterCorr.Events.Length);
            Assert.Contains(originalRecordEvent, durableAfterCorr.Events);
            var durableCorrEvent = Assert.Single(
                durableAfterCorr.Events,
                e => e.OperationId == okCorr.Value!.OperationId
            );
            Assert.Equal("IngredientUsageCorrected", durableCorrEvent.Kind);
            AssertCorrectionEventLineage(
                durableAfterCorr,
                durableCorrEvent,
                ownerId,
                okCorr.Value!.OperationId!.Value,
                "Correct",
                usageId,
                initRevId
            );
            var flushedCorrEvent = Assert.Single(
                corrSpy.TentativeAtEntry.Single().Events,
                e => e.Id == durableCorrEvent.Id
            );
            Assert.Equal(flushedCorrEvent, durableCorrEvent);
            var corrRevId = okCorr.Value.Usage!.RevisionId;

            // 4b. Committed PackageSwap
            using var dbOkSwap = CreateDummyDbContext(baseNow);
            var (okSwapRepo, swapSpy) = CreateRealRepoWithForwardingSpy(session, dbOkSwap);
            var okSwap = await okSwapRepo.CorrectIngredientUsageAsync(
                ownerId,
                CreateCorrectCmd(
                    "late-ok-swap",
                    usageId,
                    3L,
                    newAmount: 25m,
                    replacementPackageId: package2Id
                ) with
                {
                    Reason = "switched bag",
                }
            );
            Assert.True(okSwap.IsSuccess, $"okSwap failed: {okSwap.Error}");
            Assert.Equal(1, swapSpy.CallCount);
            Assert.Equal(3, session.CommitCount);
            Assert.Equal(0, session.RollbackCount);
            Assert.Null(session.TentativeSnapshot);
            var durableAfterSwap = session.ReadDurableSnapshot();
            Assert.Equal(3, durableAfterSwap.Events.Length);
            Assert.Contains(originalRecordEvent, durableAfterSwap.Events);
            Assert.Contains(durableCorrEvent, durableAfterSwap.Events);
            var durableSwapEvent = Assert.Single(
                durableAfterSwap.Events,
                e => e.OperationId == okSwap.Value!.OperationId
            );
            Assert.Equal("IngredientUsagePackageReplaced", durableSwapEvent.Kind);
            AssertCorrectionEventLineage(
                durableAfterSwap,
                durableSwapEvent,
                ownerId,
                okSwap.Value!.OperationId!.Value,
                "PackageSwap",
                usageId,
                corrRevId
            );

            void AssertWrongSwapLinkRejected(string propertyName, Guid wrongId)
            {
                var metadata = JsonNode.Parse(durableSwapEvent.MetadataJson!)!.AsObject();
                metadata["after"]!.AsObject()[propertyName] = wrongId.ToString("D");
                var malformedEvent = durableSwapEvent with
                {
                    MetadataJson = metadata.ToJsonString(),
                };

                var error = Assert.ThrowsAny<Xunit.Sdk.XunitException>(() =>
                    AssertCorrectionEventLineage(
                        durableAfterSwap,
                        malformedEvent,
                        ownerId,
                        okSwap.Value.OperationId!.Value,
                        "PackageSwap",
                        usageId,
                        corrRevId
                    )
                );
                Assert.Contains(
                    $"PackageSwap after.{propertyName} must match the durable usage",
                    error.Message,
                    StringComparison.Ordinal
                );
            }

            Assert.Multiple(
                () => AssertWrongSwapLinkRejected("inventoryItemId", package1Id),
                () => AssertWrongSwapLinkRejected("planIngredientId", planRevisionId)
            );
            var flushedSwapEvent = Assert.Single(
                swapSpy.TentativeAtEntry.Single().Events,
                e => e.Id == durableSwapEvent.Id
            );
            Assert.Equal(flushedSwapEvent, durableSwapEvent);
            var swappedUsageId = okSwap.Value.Usage!.UsageId;
            var swappedRevId = okSwap.Value.Usage.RevisionId;

            // 4c. Committed Void
            using var dbOkVoid = CreateDummyDbContext(baseNow);
            var (okVoidRepo, voidSpy) = CreateRealRepoWithForwardingSpy(session, dbOkVoid);
            var okVoid = await okVoidRepo.CorrectIngredientUsageAsync(
                ownerId,
                CreateCorrectCmd("late-ok-void", swappedUsageId, 4L, voidUsage: true) with
                {
                    Reason = "removed addition",
                }
            );
            Assert.True(okVoid.IsSuccess, $"okVoid failed: {okVoid.Error}");
            Assert.Equal(1, voidSpy.CallCount);
            Assert.Equal(4, session.CommitCount);
            Assert.Equal(0, session.RollbackCount);
            Assert.Null(session.TentativeSnapshot);
            var durableAfterVoid = session.ReadDurableSnapshot();
            Assert.Equal(4, durableAfterVoid.Events.Length);
            Assert.Contains(originalRecordEvent, durableAfterVoid.Events);
            Assert.Contains(durableCorrEvent, durableAfterVoid.Events);
            Assert.Contains(durableSwapEvent, durableAfterVoid.Events);
            var durableVoidEvent = Assert.Single(
                durableAfterVoid.Events,
                e => e.OperationId == okVoid.Value!.OperationId
            );
            Assert.Equal("IngredientUsageVoided", durableVoidEvent.Kind);
            AssertCorrectionEventLineage(
                durableAfterVoid,
                durableVoidEvent,
                ownerId,
                okVoid.Value!.OperationId!.Value,
                "Void",
                swappedUsageId,
                swappedRevId
            );
            var flushedVoidEvent = Assert.Single(
                voidSpy.TentativeAtEntry.Single().Events,
                e => e.Id == durableVoidEvent.Id
            );
            Assert.Equal(flushedVoidEvent, durableVoidEvent);

            using var doc = JsonDocument.Parse(durableCorrEvent.MetadataJson!);
            var root = doc.RootElement;
            Assert.Equal("confirmed weight", root.GetProperty("reason").GetString());
            Assert.Equal(
                okCorr.Value!.Usage!.RevisionId.ToString("D"),
                root.GetProperty("after").GetProperty("revisionId").GetString()
            );
        }
    }

    [Fact]
    public async Task Correction_event_metadata_distinguishes_explicit_null_plan_line_patch_from_omitted_patch_on_Void()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        var rec1 = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "void-detach-rec-1",
                1L,
                "Tracked",
                package1Id,
                amount: 20m,
                alphaAcid: 12m,
                occurredAt: boilStart
            ) with
            {
                PlanIngredientId = planIngId,
            }
        );
        Assert.True(rec1.IsSuccess, $"rec1 failed: {rec1.Error}");
        var u1Id = rec1.Value!.Usage!.UsageId;
        var u1RevId = rec1.Value.Usage.RevisionId;

        var rec2 = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "void-detach-rec-2",
                rec1.Value.SessionConcurrencyVersion,
                "Tracked",
                package1Id,
                amount: 20m,
                alphaAcid: 12m,
                occurredAt: boilStart
            ) with
            {
                PlanIngredientId = planIngId,
            }
        );
        Assert.True(rec2.IsSuccess, $"rec2 failed: {rec2.Error}");
        var u2Id = rec2.Value!.Usage!.UsageId;
        var u2RevId = rec2.Value.Usage.RevisionId;
        var stockBeforeVoids = session.Packages.Single(p => p.Id == package1Id).CurrentAmount;

        // 1. Void u1 with OMITTED PlanIngredientId patch -> explicitPlanLineDetach = false
        var voidOmitted = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd(
                "void-omitted",
                u1Id,
                rec2.Value.SessionConcurrencyVersion,
                voidUsage: true
            ) with
            {
                Reason = "removed duplicate",
            }
        );
        Assert.True(voidOmitted.IsSuccess, $"voidOmitted failed: {voidOmitted.Error}");
        Assert.Equal(20m, voidOmitted.Value!.StockDeltaAmount);
        Assert.Equal(
            stockBeforeVoids + 20m,
            session.Packages.Single(p => p.Id == package1Id).CurrentAmount
        );

        var evOmitted = session.Events.Single(e => e.OperationId == voidOmitted.Value.OperationId);
        Assert.Equal("IngredientUsageVoided", evOmitted.Kind);
        using (var doc = JsonDocument.Parse(session.EventMetadataJsonById[evOmitted.Id]!))
        {
            var root = doc.RootElement;
            Assert.Equal("Void", root.GetProperty("action").GetString());
            Assert.False(root.GetProperty("explicitPlanLineDetach").GetBoolean());
            Assert.Equal(JsonValueKind.Null, root.GetProperty("after").ValueKind);
            Assert.Empty(root.GetProperty("changes").EnumerateObject());
            Assert.Equal(
                u1RevId.ToString("D"),
                root.GetProperty("before").GetProperty("revisionId").GetString()
            );
            Assert.Equal(
                planIngId.ToString("D"),
                root.GetProperty("before").GetProperty("planIngredientId").GetString()
            );
            Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("voidRevisionId").GetString()));
        }

        // 2. Void u2 with EXPLICIT null PlanIngredientId patch -> explicitPlanLineDetach = true
        var voidExplicitNull = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd(
                "void-explicit-null",
                u2Id,
                voidOmitted.Value.SessionConcurrencyVersion,
                voidUsage: true
            ) with
            {
                PlanIngredientId = BrewSessionFieldPatch<Guid?>.Of(null),
                Reason = "removed and detached",
            }
        );
        Assert.True(
            voidExplicitNull.IsSuccess,
            $"voidExplicitNull failed: {voidExplicitNull.Error}"
        );
        Assert.Equal(20m, voidExplicitNull.Value!.StockDeltaAmount);
        Assert.Equal(
            stockBeforeVoids + 40m,
            session.Packages.Single(p => p.Id == package1Id).CurrentAmount
        );

        var evExplicit = session.Events.Single(e =>
            e.OperationId == voidExplicitNull.Value.OperationId
        );
        Assert.Equal("IngredientUsageVoided", evExplicit.Kind);
        using (var doc = JsonDocument.Parse(session.EventMetadataJsonById[evExplicit.Id]!))
        {
            var root = doc.RootElement;
            Assert.Equal("Void", root.GetProperty("action").GetString());
            Assert.True(root.GetProperty("explicitPlanLineDetach").GetBoolean());
            Assert.Equal(JsonValueKind.Null, root.GetProperty("after").ValueKind);
            Assert.Empty(root.GetProperty("changes").EnumerateObject());
            Assert.Equal(
                u2RevId.ToString("D"),
                root.GetProperty("before").GetProperty("revisionId").GetString()
            );
            Assert.Equal(
                planIngId.ToString("D"),
                root.GetProperty("before").GetProperty("planIngredientId").GetString()
            );
            Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("voidRevisionId").GetString()));
        }
    }
}
