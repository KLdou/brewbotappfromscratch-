using System.Text.Json;
using System.Text.Json.Nodes;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionUsageAuditSnapshotsTests
{
    private static readonly Guid operationId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid sessionId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid usageId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid revisionId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid itemId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid otherItemId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid txId = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private static readonly DateTimeOffset committedAt = new(2026, 12, 23, 14, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset occurredAt = new DateTimeOffset(
        2026,
        12,
        23,
        13,
        30,
        15,
        123,
        TimeSpan.Zero
    ).AddTicks(4560);

    [Fact]
    public void V2_associate_roundtrip_preserves_all_preview_fields_and_decimal_precision()
    {
        var original = CreateSampleResult(withPreview: true);
        using var doc = BrewSessionUsageAuditSnapshots.CreateOperationAudit(original);

        Assert.Equal(2, doc.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.True(
            BrewSessionUsageAuditSnapshots.TryParseOperationAudit(
                doc,
                operationId,
                committedAt,
                requireAssociationPreview: true,
                out var parsed
            )
        );
        Assert.NotNull(parsed);
        Assert.True(parsed!.WasReplayed);
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, parsed.Status);
        Assert.Equal(operationId, parsed.OperationId);
        Assert.Equal(committedAt, parsed.CommittedAt);
        Assert.Equal(original.Usage, parsed.Usage);
        Assert.Equal(original.AssociationPreview, parsed.AssociationPreview);
    }

    [Fact]
    public void V2_non_associate_writes_explicit_null_preview_and_rejects_non_null_preview()
    {
        var original = CreateSampleResult(withPreview: false);
        using var doc = BrewSessionUsageAuditSnapshots.CreateOperationAudit(original);

        Assert.Equal(2, doc.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.True(doc.RootElement.TryGetProperty("associationPreview", out var pEl));
        Assert.Equal(JsonValueKind.Null, pEl.ValueKind);

        Assert.True(
            BrewSessionUsageAuditSnapshots.TryParseOperationAudit(
                doc,
                operationId,
                committedAt,
                requireAssociationPreview: false,
                out var parsed
            )
        );
        Assert.Null(parsed!.AssociationPreview);

        Assert.False(
            BrewSessionUsageAuditSnapshots.TryParseOperationAudit(
                doc,
                operationId,
                committedAt,
                requireAssociationPreview: true,
                out _
            )
        );
    }

    [Fact]
    public void V1_legacy_audits_replay_with_null_preview_and_reject_corrupt_preview_property()
    {
        var original = CreateSampleResult(withPreview: false);
        using var v2Doc = BrewSessionUsageAuditSnapshots.CreateOperationAudit(original);
        var node = JsonNode.Parse(v2Doc.RootElement.GetRawText())!.AsObject();
        node["schemaVersion"] = 1;
        node.Remove("associationPreview");

        using var v1Doc = JsonDocument.Parse(node.ToJsonString());
        Assert.True(
            BrewSessionUsageAuditSnapshots.TryParseOperationAudit(
                v1Doc,
                operationId,
                committedAt,
                requireAssociationPreview: true,
                out var parsedAssoc
            )
        );
        Assert.Null(parsedAssoc!.AssociationPreview);

        Assert.True(
            BrewSessionUsageAuditSnapshots.TryParseOperationAudit(
                v1Doc,
                operationId,
                committedAt,
                requireAssociationPreview: false,
                out var parsedRec
            )
        );
        Assert.Null(parsedRec!.AssociationPreview);

        node["associationPreview"] = new JsonObject();
        using var corruptV1 = JsonDocument.Parse(node.ToJsonString());
        Assert.False(
            BrewSessionUsageAuditSnapshots.TryParseOperationAudit(
                corruptV1,
                operationId,
                committedAt,
                requireAssociationPreview: false,
                out _
            )
        );
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("\"hello\"")]
    [InlineData("123")]
    [InlineData("true")]
    public void Non_object_root_fails_closed(string rawJson)
    {
        using var doc = JsonDocument.Parse(rawJson);
        Assert.False(
            BrewSessionUsageAuditSnapshots.TryParseOperationAudit(
                doc,
                operationId,
                committedAt,
                requireAssociationPreview: false,
                out _
            )
        );
    }

    [Fact]
    public void Null_document_fails_closed()
    {
        Assert.False(
            BrewSessionUsageAuditSnapshots.TryParseOperationAudit(
                null,
                operationId,
                committedAt,
                requireAssociationPreview: false,
                out _
            )
        );
    }

    [Theory]
    [InlineData("0")]
    [InlineData("3")]
    [InlineData("2.5")]
    [InlineData("\"2\"")]
    [InlineData("true")]
    public void Unsupported_or_wrong_kind_schema_version_fails_closed(string rawVersion)
    {
        var node = CreateBaseV2Object(withPreview: false);
        node["schemaVersion"] = JsonNode.Parse(rawVersion);
        using var doc = JsonDocument.Parse(node.ToJsonString());
        Assert.False(
            BrewSessionUsageAuditSnapshots.TryParseOperationAudit(
                doc,
                operationId,
                committedAt,
                requireAssociationPreview: false,
                out _
            )
        );
    }

    [Theory]
    [InlineData("0")]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("\"0\"")]
    [InlineData("\"1\"")]
    [InlineData("\" 0 \"")]
    [InlineData("\"committed\"")]
    [InlineData("\"Unknown\"")]
    [InlineData("\"InsufficientPhysicalStock\"")]
    [InlineData("\"ConfirmationRequired\"")]
    public void Invalid_non_string_or_non_committed_status_fails_closed(string rawStatus)
    {
        var node = CreateBaseV2Object(withPreview: false);
        node["status"] = JsonNode.Parse(rawStatus);
        using var doc = JsonDocument.Parse(node.ToJsonString());
        Assert.False(
            BrewSessionUsageAuditSnapshots.TryParseOperationAudit(
                doc,
                operationId,
                committedAt,
                requireAssociationPreview: false,
                out _
            )
        );
    }

    [Fact]
    public void V2_missing_or_wrong_kind_association_preview_fails_closed()
    {
        var missingNode = CreateBaseV2Object(withPreview: false);
        missingNode.Remove("associationPreview");
        using (var missingDoc = JsonDocument.Parse(missingNode.ToJsonString()))
        {
            Assert.False(
                BrewSessionUsageAuditSnapshots.TryParseOperationAudit(
                    missingDoc,
                    operationId,
                    committedAt,
                    requireAssociationPreview: false,
                    out _
                )
            );
            Assert.False(
                BrewSessionUsageAuditSnapshots.TryParseOperationAudit(
                    missingDoc,
                    operationId,
                    committedAt,
                    requireAssociationPreview: true,
                    out _
                )
            );
        }

        foreach (var badPreview in new[] { "[]", "\"str\"", "123", "true" })
        {
            var node = CreateBaseV2Object(withPreview: true);
            node["associationPreview"] = JsonNode.Parse(badPreview);
            using var doc = JsonDocument.Parse(node.ToJsonString());
            Assert.False(
                BrewSessionUsageAuditSnapshots.TryParseOperationAudit(
                    doc,
                    operationId,
                    committedAt,
                    requireAssociationPreview: true,
                    out _
                )
            );
            Assert.False(
                BrewSessionUsageAuditSnapshots.TryParseOperationAudit(
                    doc,
                    operationId,
                    committedAt,
                    requireAssociationPreview: false,
                    out _
                )
            );
        }
    }

    [Fact]
    public void V2_associate_with_wrong_nested_kinds_empty_ids_mismatch_or_bad_math_fails_closed()
    {
        var cases = new Action<JsonObject>[]
        {
            // Wrong nested JSON kinds
            n => n["associationPreview"]!["inventoryTransactionId"] = 123,
            n => n["associationPreview"]!["inventoryItemId"] = true,
            n => n["associationPreview"]!["packageOriginalName"] = 42,
            n => n["associationPreview"]!["transactionKind"] = new JsonArray(),
            n => n["associationPreview"]!["totalOutgoingAmount"] = 100.123456m,
            n => n["associationPreview"]!["alreadyAllocatedAmount"] = null,
            n => n["associationPreview"]!["remainingAllocatableAmount"] = new JsonObject(),
            n => n["associationPreview"]!["unit"] = null,
            n => n["associationPreview"]!["occurredAt"] = 12345,
            // Empty or blank identifiers
            n => n["associationPreview"]!["inventoryTransactionId"] = Guid.Empty.ToString("D"),
            n => n["associationPreview"]!["inventoryItemId"] = Guid.Empty.ToString("D"),
            n => n["associationPreview"]!["packageOriginalName"] = "   ",
            n => n["associationPreview"]!["transactionKind"] = "",
            n => n["associationPreview"]!["unit"] = "g\0",
            // Outer / usage mismatch
            n => n["usage"] = null,
            n => n["usage"]!["amount"] = "0",
            n => n["usage"]!["amount"] = "66.790124",
            n => n["associationPreview"]!["inventoryItemId"] = otherItemId.ToString("D"),
            n => n["associationPreview"]!["unit"] = "ml",
            n => n["usage"]!["unit"] = "ml",
            // Inconsistent amounts
            n =>
            {
                n["associationPreview"]!["totalOutgoingAmount"] = "0";
                n["associationPreview"]!["alreadyAllocatedAmount"] = "0";
                n["associationPreview"]!["remainingAllocatableAmount"] = "0";
            },
            n =>
            {
                n["associationPreview"]!["alreadyAllocatedAmount"] = "-1";
                n["associationPreview"]!["remainingAllocatableAmount"] = "101.123456";
            },
            n =>
            {
                n["associationPreview"]!["alreadyAllocatedAmount"] = "101";
                n["associationPreview"]!["remainingAllocatableAmount"] = "-0.876544";
            },
            n => n["associationPreview"]!["remainingAllocatableAmount"] = "1.000000",
            // Corrupt nested kinds outside preview
            n => n["usage"]!["revisionNumber"] = "1",
            n => n["usage"]!["amount"] = 10,
            n => n["affectedPlans"] = "not-array",
            n => n["warnings"] = new JsonObject(),
        };

        foreach (var mutate in cases)
        {
            var node = CreateBaseV2Object(withPreview: true);
            mutate(node);
            using var doc = JsonDocument.Parse(node.ToJsonString());
            Assert.False(
                BrewSessionUsageAuditSnapshots.TryParseOperationAudit(
                    doc,
                    operationId,
                    committedAt,
                    requireAssociationPreview: true,
                    out _
                ),
                $"Expected corrupt case to fail closed: {node["associationPreview"]?.ToJsonString()}"
            );
        }
    }

    private static JsonObject CreateBaseV2Object(bool withPreview)
    {
        using var doc = BrewSessionUsageAuditSnapshots.CreateOperationAudit(
            CreateSampleResult(withPreview)
        );
        return JsonNode.Parse(doc.RootElement.GetRawText())!.AsObject();
    }

    private static BrewIngredientUsageOperationResult CreateSampleResult(bool withPreview)
    {
        var usage = new BrewSessionActualIngredient(
            usageId,
            revisionId,
            1,
            null,
            itemId,
            "Tracked",
            "Dextrose",
            null,
            33.333333m,
            "g",
            "Adjunct",
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            occurredAt,
            committedAt,
            "note"
        );
        var preview = withPreview
            ? new StandaloneTransactionAssociationPreview(
                txId,
                itemId,
                "Dextrose",
                "Waste",
                100.123456m,
                33.333333m,
                66.790123m,
                "g",
                occurredAt
            )
            : null;
        return new BrewIngredientUsageOperationResult(
            BrewIngredientUsageOperationStatus.Committed,
            operationId,
            sessionId,
            "Brewing",
            2L,
            usage,
            null,
            itemId,
            1L,
            500m,
            0m,
            "g",
            null,
            null,
            false,
            false,
            false,
            false,
            null,
            [],
            preview,
            [],
            committedAt,
            false
        );
    }
}
