using System.Text.Json;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewMeasurementWriteSelectionReplayTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly DateTimeOffset baseNow = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly observedDate = new(2026, 12, 13);

    [Fact]
    public async Task ChangeSelectionAsync_and_CorrectAsync_replay_exact_results_after_later_changes_and_reject_mismatched_intent_or_corrupt_audit()
    {
        var capturedLocks = new List<long>();
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        BrewMeasurementWriteRepositoryTests.SeedSession(uow, "Fermenting", version: 1);
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow, capturedLocks);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            new UnavailableBrewMeasurementConfirmationContext(),
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new BrewMeasurementWriteRepositoryTests.FixedTimeProvider(baseNow)
        );

        var rec = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "rep-rec",
                sessionId,
                1,
                new BrewObservationInput(
                    "Volume",
                    21.45m,
                    observedDate,
                    "L",
                    "Volumetric",
                    ObservedTimeZone: "UTC",
                    Stage: "PostBoil"
                )
            )
        );
        var mId = rec.Value!.MeasurementId;
        var r1Id = rec.Value.RevisionId!.Value;

        // 1. Set PostBoilVolume (v2 -> v3)
        var selCmd = BrewMeasurementWriteSelectionTests.PrepareSelection(
            "rep-sel-1",
            sessionId,
            2,
            "PostBoilVolume",
            "Set",
            mId,
            r1Id
        );
        var sel1 = await repo.ChangeSelectionAsync(ownerId, selCmd);
        Assert.True(sel1.IsSuccess, $"Unexpected error: {sel1.Error}");

        // 2. Explicit Correct (v3 -> v4)
        var corCmd = BrewMeasurementWriteCorrectionTests.PrepareCorrect(
            "rep-cor-1",
            sessionId,
            3,
            mId,
            r1Id
        );
        var cor1 = await repo.CorrectAsync(ownerId, corCmd);
        Assert.True(cor1.IsSuccess, $"Unexpected error: {cor1.Error}");

        // Capture raw audit JSON BEFORE replay (in-memory fake shares JsonDocument reference)
        // Exactly one main BrewMeasurement audit plus exact MeasurementCorrection link audit per operation
        var selAudit = uow.Audits.Single(a =>
            a.OperationId == sel1.Value!.OperationId && a.EntityKind == "BrewMeasurement"
        );
        var selLink = uow.Audits.Single(a =>
            a.OperationId == sel1.Value!.OperationId && a.EntityKind == "MeasurementCorrection"
        );
        Assert.Equal("Created", selLink.Action);
        Assert.Equal(sel1.Value!.Corrections[0].CorrectionId, selLink.EntityId);
        Assert.Null(selLink.Details);
        var validSelJson = selAudit.Details!.RootElement.GetRawText();

        var corAudit = uow.Audits.Single(a =>
            a.OperationId == cor1.Value!.OperationId && a.EntityKind == "BrewMeasurement"
        );
        var corLink = uow.Audits.Single(a =>
            a.OperationId == cor1.Value!.OperationId && a.EntityKind == "MeasurementCorrection"
        );
        Assert.Equal("Created", corLink.Action);
        Assert.Equal(cor1.Value!.Corrections[0].CorrectionId, corLink.EntityId);
        Assert.Null(corLink.Details);
        var validCorJson = corAudit.Details!.RootElement.GetRawText();

        // Cancel session afterwards -> replay of both must still succeed with ONLY idempotency lock
        uow.Sessions[0].Status = "Cancelled";

        capturedLocks.Clear();
        var selReplay = await repo.ChangeSelectionAsync(ownerId, selCmd);
        Assert.True(selReplay.IsSuccess, $"Unexpected error: {selReplay.Error}");
        Assert.True(selReplay.Value!.WasReplayed);
        Assert.Equal(sel1.Value!.OperationId, selReplay.Value.OperationId);
        Assert.Equal(3L, selReplay.Value.SessionConcurrencyVersion);
        Assert.Single(selReplay.Value.Corrections);
        Assert.Equal(
            [InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "rep-sel-1")],
            capturedLocks
        );

        capturedLocks.Clear();
        var corReplay = await repo.CorrectAsync(ownerId, corCmd);
        Assert.True(corReplay.IsSuccess, $"Unexpected error: {corReplay.Error}");
        Assert.True(corReplay.Value!.WasReplayed);
        Assert.Equal(cor1.Value!.OperationId, corReplay.Value.OperationId);
        Assert.Equal(4L, corReplay.Value.SessionConcurrencyVersion);
        Assert.Equal(
            [InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "rep-cor-1")],
            capturedLocks
        );

        // Mismatched intent with committed key -> Conflict(IdempotencyKey)
        var mismatch = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "rep-sel-1",
                sessionId,
                2,
                "PreBoilVolume",
                "Set",
                mId,
                r1Id
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, mismatch.Error?.Kind);
        Assert.Equal("IdempotencyKey", mismatch.Error?.Field);

        // Corrupted audit -> InvalidData(IdempotencyKey)
        // 1. Unknown schemaVersion
        selAudit.Details = JsonDocument.Parse("{\"schemaVersion\":999}");
        var corrupt = await repo.ChangeSelectionAsync(ownerId, selCmd);
        Assert.Equal(CommandFailureKind.InvalidData, corrupt.Error?.Kind);
        Assert.Equal("IdempotencyKey", corrupt.Error?.Field);

        // 2. Set with currentSelection = null -> InvalidData(IdempotencyKey)
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(validSelJson)!.AsObject();
            node["currentSelection"] = null;
            selAudit.Details = JsonDocument.Parse(node.ToJsonString());
        }
        var nullCurrent = await repo.ChangeSelectionAsync(ownerId, selCmd);
        Assert.Equal(CommandFailureKind.InvalidData, nullCurrent.Error?.Kind);
        Assert.Equal("IdempotencyKey", nullCurrent.Error?.Field);

        var incompatible = System.Text.Json.Nodes.JsonNode.Parse(validSelJson)!;
        incompatible["currentSelection"]!["stage"] = "PreBoil";
        selAudit.Details = JsonDocument.Parse(incompatible.ToJsonString());
        var wrongStage = await repo.ChangeSelectionAsync(ownerId, selCmd);
        Assert.Equal(CommandFailureKind.InvalidData, wrongStage.Error?.Kind);
        Assert.Equal("IdempotencyKey", wrongStage.Error?.Field);

        // 3. Set with empty corrections=[] -> InvalidData(IdempotencyKey)
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(validSelJson)!.AsObject();
            node["corrections"] = new System.Text.Json.Nodes.JsonArray();
            selAudit.Details = JsonDocument.Parse(node.ToJsonString());
        }
        var emptySelCorr = await repo.ChangeSelectionAsync(ownerId, selCmd);
        Assert.Equal(CommandFailureKind.InvalidData, emptySelCorr.Error?.Kind);
        Assert.Equal("IdempotencyKey", emptySelCorr.Error?.Field);

        // 4. Correct with empty corrections=[] -> InvalidData(IdempotencyKey)
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(validCorJson)!.AsObject();
            node["corrections"] = new System.Text.Json.Nodes.JsonArray();
            corAudit.Details = JsonDocument.Parse(node.ToJsonString());
        }
        var emptyCor = await repo.CorrectAsync(ownerId, corCmd);
        Assert.Equal(CommandFailureKind.InvalidData, emptyCor.Error?.Kind);
        Assert.Equal("IdempotencyKey", emptyCor.Error?.Field);

        // 5. Correct with mismatched measurementRevisionId -> InvalidData(IdempotencyKey)
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(validCorJson)!.AsObject();
            node["corrections"]![0]!["measurementRevisionId"] = Guid.NewGuid().ToString("D");
            corAudit.Details = JsonDocument.Parse(node.ToJsonString());
        }
        var wrongRevCor = await repo.CorrectAsync(ownerId, corCmd);
        Assert.Equal(CommandFailureKind.InvalidData, wrongRevCor.Error?.Kind);
        Assert.Equal("IdempotencyKey", wrongRevCor.Error?.Field);
    }
}
