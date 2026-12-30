using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using Xunit;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed partial class BrewSessionUsageAutoRecalculationTests
{
    [Fact]
    public async Task UsageAutoRecalcTestSession_event_metadata_snapshots_track_baseline_replacements_clear_and_disposed_identity()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        var preEventId = Guid.NewGuid();
        var preOpId = Guid.NewGuid();
        using var seedDoc = JsonDocument.Parse("{\"seed\":1}");
        session.Events.Add(
            new BrewEventRow
            {
                Id = preEventId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                OperationId = preOpId,
                Kind = "IngredientUsageCorrected",
                OccurredAt = boilStart,
                CreatedAt = boilStart,
                Metadata = seedDoc,
            }
        );

        await session.BeginAsync(CancellationToken.None);
        var baseline = session.ReadDurableSnapshot();
        var baselinePre = Assert.Single(baseline.Events, e => e.Id == preEventId);
        Assert.Equal("{\"seed\":1}", baselinePre.MetadataJson);

        var evId = Guid.NewGuid();
        var evOpId = Guid.NewGuid();
        var docA = JsonDocument.Parse("{\"v\":\"A\"}");
        var ev = new BrewEventRow
        {
            Id = evId,
            UserId = ownerId,
            BrewSessionId = sessionId,
            OperationId = evOpId,
            Kind = "IngredientUsageCorrected",
            OccurredAt = boilStart,
            CreatedAt = boilStart,
            Metadata = docA,
        };
        session.Add(ev);

        await session.FlushAsync(CancellationToken.None);
        var snapAfterA = session.TentativeSnapshot!;
        Assert.Equal(
            "{\"v\":\"A\"}",
            Assert.Single(snapAfterA.Events, e => e.Id == evId).MetadataJson
        );

        // Dispose unchanged document and flush again: cached text is reused for the same event & document identity.
        docA.Dispose();
        await session.FlushAsync(CancellationToken.None);
        Assert.Equal(
            "{\"v\":\"A\"}",
            Assert.Single(session.TentativeSnapshot!.Events, e => e.Id == evId).MetadataJson
        );

        // Replace with B and flush again: tentative updates to B while earlier snapshot remains A.
        using var docB = JsonDocument.Parse("{\"v\":\"B\"}");
        ev.Metadata = docB;
        await session.FlushAsync(CancellationToken.None);
        Assert.Equal(
            "{\"v\":\"B\"}",
            Assert.Single(session.TentativeSnapshot!.Events, e => e.Id == evId).MetadataJson
        );
        Assert.Equal(
            "{\"v\":\"A\"}",
            Assert.Single(snapAfterA.Events, e => e.Id == evId).MetadataJson
        );

        // Post-flush mutation without another flush must never leak into committed durable snapshot.
        using var docUnflushed = JsonDocument.Parse("{\"v\":\"UNFLUSHED\"}");
        ev.Metadata = docUnflushed;
        await session.CommitAsync(CancellationToken.None);
        var durableAfterB = session.ReadDurableSnapshot();
        Assert.Equal(
            "{\"v\":\"B\"}",
            Assert.Single(durableAfterB.Events, e => e.Id == evId).MetadataJson
        );
        Assert.Equal(
            "{\"seed\":1}",
            Assert.Single(durableAfterB.Events, e => e.Id == preEventId).MetadataJson
        );

        // Clear metadata to null, flush, and commit: durable snapshot reflects null.
        await session.BeginAsync(CancellationToken.None);
        ev.Metadata = null;
        await session.FlushAsync(CancellationToken.None);
        Assert.Null(
            Assert.Single(session.TentativeSnapshot!.Events, e => e.Id == evId).MetadataJson
        );
        await session.CommitAsync(CancellationToken.None);
        Assert.Null(
            Assert.Single(session.ReadDurableSnapshot().Events, e => e.Id == evId).MetadataJson
        );

        // Missing capture on an already-disposed uncaptured document must fail instead of silently mapping to null.
        var badSession = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        var disposedDoc = JsonDocument.Parse("{\"gone\":true}");
        disposedDoc.Dispose();
        badSession.Events.Add(
            new BrewEventRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                OperationId = Guid.NewGuid(),
                Kind = "IngredientUsageCorrected",
                OccurredAt = boilStart,
                CreatedAt = boilStart,
                Metadata = disposedDoc,
            }
        );
        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            badSession.BeginAsync(CancellationToken.None)
        );
    }

    private static void AssertCorrectionEventLineage(
        UsageDurableSnapshot snapshot,
        EventSnap ev,
        Guid expectedOwnerId,
        Guid expectedOperationId,
        string expectedAction,
        Guid expectedBeforeUsageId,
        Guid expectedBeforeRevId
    )
    {
        Assert.Equal(expectedOwnerId, ev.UserId);
        Assert.Equal(expectedOperationId, ev.OperationId);
        Assert.False(string.IsNullOrWhiteSpace(ev.MetadataJson));

        using var metaDoc = JsonDocument.Parse(ev.MetadataJson!);
        var root = metaDoc.RootElement;
        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(expectedAction, root.GetProperty("action").GetString());

        var before = root.GetProperty("before");
        Assert.True(
            Guid.TryParseExact(
                before.GetProperty("usageId").GetString(),
                "D",
                out var beforeUsageId
            )
                && beforeUsageId != Guid.Empty,
            "before.usageId must be a non-empty GUID"
        );
        Assert.True(
            Guid.TryParseExact(
                before.GetProperty("revisionId").GetString(),
                "D",
                out var beforeRevId
            )
                && beforeRevId != Guid.Empty,
            "before.revisionId must be a non-empty GUID"
        );
        Assert.Equal(expectedBeforeUsageId, beforeUsageId);
        Assert.Equal(expectedBeforeRevId, beforeRevId);

        var beforeUsage = Assert.Single(snapshot.Usages, u => u.Id == expectedBeforeUsageId);
        Assert.Equal(expectedOwnerId, beforeUsage.UserId);
        var beforeRev = Assert.Single(snapshot.UsageRevisions, r => r.Id == expectedBeforeRevId);
        Assert.Equal(expectedBeforeUsageId, beforeRev.UsageId);

        var voidRevProp = root.GetProperty("voidRevisionId");
        var afterProp = root.GetProperty("after");

        static Guid ParseNonEmptyGuid(JsonElement element, string propertyName)
        {
            Assert.True(
                element.ValueKind == JsonValueKind.String
                    && Guid.TryParseExact(element.GetString(), "D", out var parsed)
                    && parsed != Guid.Empty,
                $"{propertyName} must be a non-empty GUID"
            );
            return Guid.Parse(element.GetString()!);
        }

        static Guid ParseRequiredPropertyGuid(JsonElement obj, string propertyName, string label)
        {
            Assert.True(obj.TryGetProperty(propertyName, out var prop), $"{label} must be present");
            return ParseNonEmptyGuid(prop, label);
        }

        static void AssertPackageSwapLink(
            JsonElement usageMetadata,
            string side,
            string propertyName,
            Guid? expectedId
        )
        {
            var label = $"PackageSwap {side}.{propertyName}";
            Assert.True(
                usageMetadata.TryGetProperty(propertyName, out var property),
                $"{label} must be present"
            );
            Guid? actualId =
                property.ValueKind == JsonValueKind.Null
                    ? null
                    : ParseNonEmptyGuid(property, label);
            Assert.True(
                actualId == expectedId,
                $"{label} must match the durable usage (expected {expectedId?.ToString("D") ?? "null"}, got {actualId?.ToString("D") ?? "null"})"
            );
        }

        if (expectedAction == "Correct")
        {
            Assert.Equal(JsonValueKind.Null, voidRevProp.ValueKind);
            Assert.Equal(JsonValueKind.Object, afterProp.ValueKind);
            var afterUsageId = ParseRequiredPropertyGuid(
                afterProp,
                "usageId",
                "Correct after.usageId"
            );
            var afterRevId = ParseRequiredPropertyGuid(
                afterProp,
                "revisionId",
                "Correct after.revisionId"
            );
            Assert.Equal(expectedBeforeUsageId, afterUsageId);
            Assert.NotEqual(expectedBeforeRevId, afterRevId);
            Assert.Equal(expectedBeforeUsageId, ev.UsageId);

            var afterRev = Assert.Single(snapshot.UsageRevisions, r => r.Id == afterRevId);
            Assert.Equal(expectedBeforeUsageId, afterRev.UsageId);
            Assert.Equal(afterRev.Id, beforeUsage.CurrentRevisionId);
            Assert.False(afterRev.IsVoid);
            Assert.Equal(expectedOperationId, afterRev.OperationId);
        }
        else if (expectedAction == "Void")
        {
            Assert.Equal(JsonValueKind.Null, afterProp.ValueKind);
            var voidRevId = ParseNonEmptyGuid(voidRevProp, "Void voidRevisionId");
            Assert.NotEqual(expectedBeforeRevId, voidRevId);
            Assert.Equal(expectedBeforeUsageId, ev.UsageId);

            var voidRev = Assert.Single(snapshot.UsageRevisions, r => r.Id == voidRevId);
            Assert.Equal(expectedBeforeUsageId, voidRev.UsageId);
            Assert.Equal(voidRev.Id, beforeUsage.CurrentRevisionId);
            Assert.True(voidRev.IsVoid);
            Assert.Equal(expectedOperationId, voidRev.OperationId);
        }
        else if (expectedAction == "PackageSwap")
        {
            var voidRevId = ParseNonEmptyGuid(voidRevProp, "PackageSwap voidRevisionId");
            Assert.Equal(JsonValueKind.Object, afterProp.ValueKind);
            var afterUsageId = ParseRequiredPropertyGuid(
                afterProp,
                "usageId",
                "PackageSwap after.usageId"
            );
            var afterRevId = ParseRequiredPropertyGuid(
                afterProp,
                "revisionId",
                "PackageSwap after.revisionId"
            );
            Assert.NotEqual(expectedBeforeUsageId, afterUsageId);
            Assert.NotEqual(expectedBeforeRevId, voidRevId);
            Assert.NotEqual(expectedBeforeRevId, afterRevId);
            Assert.NotEqual(voidRevId, afterRevId);
            Assert.Equal(afterUsageId, ev.UsageId);

            var voidRev = Assert.Single(snapshot.UsageRevisions, r => r.Id == voidRevId);
            Assert.Equal(expectedBeforeUsageId, voidRev.UsageId);
            Assert.Equal(voidRev.Id, beforeUsage.CurrentRevisionId);
            Assert.True(voidRev.IsVoid);
            Assert.Equal(expectedOperationId, voidRev.OperationId);

            var afterUsage = Assert.Single(snapshot.Usages, u => u.Id == afterUsageId);
            Assert.Equal(expectedOwnerId, afterUsage.UserId);
            var afterRev = Assert.Single(snapshot.UsageRevisions, r => r.Id == afterRevId);
            Assert.Equal(afterUsageId, afterRev.UsageId);
            Assert.Equal(afterRev.Id, afterUsage.CurrentRevisionId);
            Assert.False(afterRev.IsVoid);
            Assert.Equal(expectedOperationId, afterRev.OperationId);

            AssertPackageSwapLink(before, "before", "inventoryItemId", beforeUsage.InventoryItemId);
            AssertPackageSwapLink(
                before,
                "before",
                "planIngredientId",
                beforeUsage.PlanIngredientId
            );
            AssertPackageSwapLink(
                afterProp,
                "after",
                "inventoryItemId",
                afterUsage.InventoryItemId
            );
            AssertPackageSwapLink(
                afterProp,
                "after",
                "planIngredientId",
                afterUsage.PlanIngredientId
            );
        }
        else
        {
            Assert.Fail($"Unexpected correction action: {expectedAction}");
        }
    }

    [Fact]
    public void AssertCorrectionEventLineage_rejects_malformed_lineage_for_Correct_Void_and_PackageSwap()
    {
        var opId = Guid.NewGuid();
        var oldUsageId = Guid.NewGuid();
        var oldRevId = Guid.NewGuid();
        var newRevId = Guid.NewGuid();
        var voidRevId = Guid.NewGuid();
        var newUsageId = Guid.NewGuid();
        var evId = Guid.NewGuid();

        UsageDurableSnapshot MakeSnapshot(UsageSnap[] usages, UsageRevSnap[] revs, EventSnap ev) =>
            new([], usages, revs, [], [], [], [], [], [], [], [ev], [], [], [], []);

        // 1. Correct missing after.revisionId
        {
            var badJson =
                $"{{\"schemaVersion\":1,\"action\":\"Correct\",\"voidRevisionId\":null,\"before\":{{\"usageId\":\"{oldUsageId:D}\",\"revisionId\":\"{oldRevId:D}\"}},\"after\":{{\"usageId\":\"{oldUsageId:D}\"}}}}";
            var ev = new EventSnap(
                evId,
                ownerId,
                opId,
                "IngredientUsageCorrected",
                null,
                oldUsageId,
                badJson
            );
            var snap = MakeSnapshot(
                [new UsageSnap(oldUsageId, ownerId, newRevId, package1Id, null, "Tracked", 2L)],
                [
                    new UsageRevSnap(oldRevId, oldUsageId, 1, Guid.NewGuid(), 20m, "g", false),
                    new UsageRevSnap(newRevId, oldUsageId, 2, opId, 25m, "g", false),
                ],
                ev
            );
            Assert.ThrowsAny<Xunit.Sdk.XunitException>(() =>
                AssertCorrectionEventLineage(
                    snap,
                    ev,
                    ownerId,
                    opId,
                    "Correct",
                    oldUsageId,
                    oldRevId
                )
            );

            var canonical = JsonSerializer.Serialize(
                new
                {
                    schemaVersion = 1,
                    action = "Correct",
                    voidRevisionId = (string?)null,
                    before = new { usageId = oldUsageId, revisionId = oldRevId },
                    after = new { usageId = oldUsageId, revisionId = newRevId },
                }
            );
            var good = ev with { MetadataJson = canonical };
            AssertCorrectionEventLineage(
                snap,
                good,
                ownerId,
                opId,
                "Correct",
                oldUsageId,
                oldRevId
            );
            foreach (var format in new[] { "N", "B" })
            {
                var changed = good with
                {
                    MetadataJson = canonical.Replace(
                        newRevId.ToString("D"),
                        newRevId.ToString(format),
                        StringComparison.Ordinal
                    ),
                };
                Assert.ThrowsAny<Xunit.Sdk.XunitException>(() =>
                    AssertCorrectionEventLineage(
                        snap,
                        changed,
                        ownerId,
                        opId,
                        "Correct",
                        oldUsageId,
                        oldRevId
                    )
                );
            }
        }

        // 2. Void with non-GUID voidRevisionId
        {
            var badJson =
                $"{{\"schemaVersion\":1,\"action\":\"Void\",\"voidRevisionId\":\"not-a-guid\",\"before\":{{\"usageId\":\"{oldUsageId:D}\",\"revisionId\":\"{oldRevId:D}\"}},\"after\":null}}";
            var ev = new EventSnap(
                evId,
                ownerId,
                opId,
                "IngredientUsageVoided",
                null,
                oldUsageId,
                badJson
            );
            var snap = MakeSnapshot(
                [new UsageSnap(oldUsageId, ownerId, voidRevId, package1Id, null, "Tracked", 2L)],
                [
                    new UsageRevSnap(oldRevId, oldUsageId, 1, Guid.NewGuid(), 20m, "g", false),
                    new UsageRevSnap(voidRevId, oldUsageId, 2, opId, 20m, "g", true),
                ],
                ev
            );
            Assert.ThrowsAny<Xunit.Sdk.XunitException>(() =>
                AssertCorrectionEventLineage(snap, ev, ownerId, opId, "Void", oldUsageId, oldRevId)
            );
        }

        // 3. PackageSwap with non-GUID voidRevisionId and after.usageId = null
        {
            var badJson =
                $"{{\"schemaVersion\":1,\"action\":\"PackageSwap\",\"voidRevisionId\":\"not-a-guid\",\"before\":{{\"usageId\":\"{oldUsageId:D}\",\"revisionId\":\"{oldRevId:D}\"}},\"after\":{{\"usageId\":null,\"revisionId\":\"{newRevId:D}\"}}}}";
            var ev = new EventSnap(
                evId,
                ownerId,
                opId,
                "IngredientUsagePackageReplaced",
                null,
                newUsageId,
                badJson
            );
            var snap = MakeSnapshot(
                [
                    new UsageSnap(oldUsageId, ownerId, voidRevId, package1Id, null, "Tracked", 2L),
                    new UsageSnap(newUsageId, ownerId, newRevId, package2Id, null, "Tracked", 1L),
                ],
                [
                    new UsageRevSnap(oldRevId, oldUsageId, 1, Guid.NewGuid(), 20m, "g", false),
                    new UsageRevSnap(voidRevId, oldUsageId, 2, opId, 20m, "g", true),
                    new UsageRevSnap(newRevId, newUsageId, 1, opId, 20m, "g", false),
                ],
                ev
            );
            Assert.ThrowsAny<Xunit.Sdk.XunitException>(() =>
                AssertCorrectionEventLineage(
                    snap,
                    ev,
                    ownerId,
                    opId,
                    "PackageSwap",
                    oldUsageId,
                    oldRevId
                )
            );
        }
    }
}
