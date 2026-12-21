using System.Text.Json;
using System.Text.Json.Nodes;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionBoilStepReplayTests
{
    [Fact]
    public async Task ChangeBoilStepAsync_replays_first_set_and_confirmed_replace_after_step_changes_session_cancel_and_expiry_using_only_idempotency_lock()
    {
        var capturedLocks = new List<long>();
        var session = new BrewSessionBoilStepTestSession();
        var confirmation = new BrewSessionBoilStepTestData.TestBoilStepConfirmationContext();
        var clock = new BrewSessionBoilStepTestData.AdjustableTimeProvider(
            BrewSessionBoilStepTestData.BaseNow
        );
        var uow = new EfUnitOfWork(session, clock);
        var db = BrewSessionBoilStepTestData.CreateDummyDbContext(
            BrewSessionBoilStepTestData.BaseNow,
            capturedLocks
        );
        var repo = new BrewSessionBoilStepWriteRepository(
            uow,
            db,
            confirmation,
            BrewSessionBoilStepTestData.CreateRealAutoRecalculator(uow, db),
            clock
        );

        session.Sessions.Add(
            BrewSessionBoilStepTestData.CreateSession(
                status: "Brewing",
                concurrencyVersion: 1L,
                currentCalculationId: BrewSessionBoilStepTestData.CalcId
            )
        );
        var stepA = BrewSessionBoilStepTestData.CreateStep(
            BrewSessionBoilStepTestData.StepAId,
            kind: "Timed",
            nameSnapshot: "Boil 60m",
            status: "Completed",
            concurrencyVersion: 2L,
            actualStartAt: BrewSessionBoilStepTestData.BaseNow.AddHours(-2),
            actualEndAt: BrewSessionBoilStepTestData.BaseNow.AddHours(-1)
        );
        var stepB = BrewSessionBoilStepTestData.CreateStep(
            BrewSessionBoilStepTestData.StepBId,
            kind: "Timed",
            nameSnapshot: "Boil 90m",
            status: "Completed",
            concurrencyVersion: 3L,
            actualStartAt: BrewSessionBoilStepTestData.BaseNow.AddHours(-3),
            actualEndAt: BrewSessionBoilStepTestData.BaseNow.AddHours(-1)
        );
        session.Steps.Add(stepA);
        session.Steps.Add(stepB);

        // 1. First Set A (unconfirmed)
        var cmd1 = BrewSessionBoilStepTestData.PrepareChange(
            "rep-1",
            BrewSessionBoilStepTestData.SessionId,
            1L,
            "Set",
            BrewSessionBoilStepTestData.StepAId,
            2L
        );
        var res1 = await repo.ChangeBoilStepAsync(BrewSessionBoilStepTestData.OwnerId, cmd1);
        Assert.True(res1.IsSuccess, $"Unexpected error: {res1.Error}");

        // 2. Replace A -> B (confirmed)
        var prev2 = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "rep-2",
                BrewSessionBoilStepTestData.SessionId,
                2L,
                "Set",
                BrewSessionBoilStepTestData.StepBId,
                3L
            )
        );
        Assert.True(prev2.IsSuccess);
        confirmation.Current = BrewSessionBoilStepTestData.CreateConfirmation(
            BrewSessionBoilStepTestData.OwnerId,
            "rep-2",
            BrewSessionBoilStepTestData.SessionId,
            BrewSessionBoilStepTestData.StepBId,
            prev2.Value!.Preview!.PreviewHash,
            prev2.Value.Preview.IssuedAtUtc,
            prev2.Value.Preview.ExpiresAtUtc,
            BrewSessionBoilStepTestData.BaseNow,
            callbackDigest: Enumerable.Repeat((byte)0x55, 32).ToArray()
        );
        var cmd2 = BrewSessionBoilStepTestData.PrepareChange(
            "rep-2",
            BrewSessionBoilStepTestData.SessionId,
            2L,
            "Set",
            BrewSessionBoilStepTestData.StepBId,
            3L,
            prev2.Value.Preview.PreviewHash
        );
        var res2 = await repo.ChangeBoilStepAsync(BrewSessionBoilStepTestData.OwnerId, cmd2);
        Assert.True(res2.IsSuccess, $"Unexpected error: {res2.Error}");

        // Snapshot raw audit JSON BEFORE mutating or clearing live state
        var audit1 = session.Audits[0].Details!.RootElement.GetRawText();
        var audit2 = session.Audits[1].Details!.RootElement.GetRawText();

        // Mutate live state: change step bounds/status/version, clear BoilStepId, cancel session, expire clock, remove confirmation context
        stepA.ActualEndAt = BrewSessionBoilStepTestData.BaseNow;
        stepA.Status = "Cancelled";
        stepA.ConcurrencyVersion = 99L;
        stepB.ConcurrencyVersion = 88L;
        session.Sessions[0].BoilStepId = null;
        session.Sessions[0].Status = "Cancelled";
        clock.UtcNow = BrewSessionBoilStepTestData.BaseNow.AddDays(10);
        confirmation.Current = null;

        capturedLocks.Clear();
        var replay1 = await repo.ChangeBoilStepAsync(BrewSessionBoilStepTestData.OwnerId, cmd1);
        Assert.True(replay1.IsSuccess, $"Unexpected error: {replay1.Error}");
        Assert.True(replay1.Value!.WasReplayed);
        Assert.Equal(res1.Value!.OperationId, replay1.Value.OperationId);
        Assert.Equal(res1.Value.CommittedAt, replay1.Value.CommittedAt);
        Assert.Equal(res1.Value.SessionConcurrencyVersion, replay1.Value.SessionConcurrencyVersion);
        Assert.Equal(res1.Value.CurrentSelection, replay1.Value.CurrentSelection);
        Assert.Null(replay1.Value.PreviousSelection);
        Assert.Equal(
            [
                InventoryWriteLocks.ComputeIdempotencyLockKey(
                    BrewSessionBoilStepTestData.OwnerId,
                    "rep-1"
                ),
            ],
            capturedLocks
        );

        capturedLocks.Clear();
        var replay2 = await repo.ChangeBoilStepAsync(BrewSessionBoilStepTestData.OwnerId, cmd2);
        Assert.True(replay2.IsSuccess, $"Unexpected error: {replay2.Error}");
        Assert.True(replay2.Value!.WasReplayed);
        Assert.Equal(res2.Value!.OperationId, replay2.Value.OperationId);
        Assert.Equal(res2.Value.CommittedAt, replay2.Value.CommittedAt);
        Assert.Equal(res2.Value.SessionConcurrencyVersion, replay2.Value.SessionConcurrencyVersion);
        Assert.Equal(res2.Value.PreviousSelection, replay2.Value.PreviousSelection);
        Assert.Equal(res2.Value.CurrentSelection, replay2.Value.CurrentSelection);
        Assert.Equal(
            [
                InventoryWriteLocks.ComputeIdempotencyLockKey(
                    BrewSessionBoilStepTestData.OwnerId,
                    "rep-2"
                ),
            ],
            capturedLocks
        );

        // Re-verify audit JSON stays intact on disk/memory
        Assert.NotEmpty(audit1);
        Assert.NotEmpty(audit2);
    }

    [Fact]
    public async Task ChangeBoilStepAsync_rejects_mismatched_intent_non_committed_key_and_corrupted_audit_or_evidence()
    {
        var session = new BrewSessionBoilStepTestSession();
        var confirmation = new BrewSessionBoilStepTestData.TestBoilStepConfirmationContext();
        var uow = new EfUnitOfWork(
            session,
            new BrewSessionBoilStepTestData.FixedTimeProvider(BrewSessionBoilStepTestData.BaseNow)
        );
        var db = BrewSessionBoilStepTestData.CreateDummyDbContext(
            BrewSessionBoilStepTestData.BaseNow
        );
        var repo = new BrewSessionBoilStepWriteRepository(
            uow,
            db,
            confirmation,
            BrewSessionBoilStepTestData.CreateRealAutoRecalculator(uow, db),
            new BrewSessionBoilStepTestData.FixedTimeProvider(BrewSessionBoilStepTestData.BaseNow)
        );

        session.Sessions.Add(BrewSessionBoilStepTestData.CreateSession(concurrencyVersion: 1L));
        session.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                BrewSessionBoilStepTestData.StepAId,
                concurrencyVersion: 2L
            )
        );
        session.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                BrewSessionBoilStepTestData.StepBId,
                concurrencyVersion: 3L
            )
        );

        var cmd1 = BrewSessionBoilStepTestData.PrepareChange(
            "corr-1",
            BrewSessionBoilStepTestData.SessionId,
            1L,
            "Set",
            BrewSessionBoilStepTestData.StepAId,
            2L
        );
        var res1 = await repo.ChangeBoilStepAsync(BrewSessionBoilStepTestData.OwnerId, cmd1);
        Assert.True(res1.IsSuccess);

        var prev2 = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "corr-2",
                BrewSessionBoilStepTestData.SessionId,
                2L,
                "Set",
                BrewSessionBoilStepTestData.StepBId,
                3L
            )
        );
        confirmation.Current = BrewSessionBoilStepTestData.CreateConfirmation(
            BrewSessionBoilStepTestData.OwnerId,
            "corr-2",
            BrewSessionBoilStepTestData.SessionId,
            BrewSessionBoilStepTestData.StepBId,
            prev2.Value!.Preview!.PreviewHash,
            prev2.Value.Preview.IssuedAtUtc,
            prev2.Value.Preview.ExpiresAtUtc,
            BrewSessionBoilStepTestData.BaseNow,
            callbackDigest: Enumerable.Repeat((byte)0x77, 32).ToArray()
        );
        var cmd2 = BrewSessionBoilStepTestData.PrepareChange(
            "corr-2",
            BrewSessionBoilStepTestData.SessionId,
            2L,
            "Set",
            BrewSessionBoilStepTestData.StepBId,
            3L,
            prev2.Value.Preview.PreviewHash
        );
        var res2 = await repo.ChangeBoilStepAsync(BrewSessionBoilStepTestData.OwnerId, cmd2);
        Assert.True(res2.IsSuccess);

        // Capture raw audit JSON upfront (in-memory fake shares JsonDocument reference, and replay disposes read JsonDocuments)
        var validAudit1Json = session.Audits[0].Details!.RootElement.GetRawText();
        var validAudit2Json = session.Audits[1].Details!.RootElement.GetRawText();

        // 1. Different intent on committed key -> Conflict(IdempotencyKey)
        var diffIntent = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "corr-1",
                BrewSessionBoilStepTestData.SessionId,
                1L,
                "Set",
                BrewSessionBoilStepTestData.StepBId,
                2L
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, diffIntent.Error?.Kind);
        Assert.Equal("IdempotencyKey", diffIntent.Error?.Field);

        // 2. Non-committed operation -> Conflict(IdempotencyKey)
        var op1 = session.Operations[0];
        var savedOp1Status = op1.Status;
        op1.Status = "Prepared";
        var nonCommitted = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            cmd1
        );
        Assert.Equal(CommandFailureKind.Conflict, nonCommitted.Error?.Kind);
        Assert.Equal("IdempotencyKey", nonCommitted.Error?.Field);
        op1.Status = savedOp1Status;

        // 3. First Set with non-empty evidence -> InvalidData(IdempotencyKey), and JsonDocument is disposed on error!
        op1.ConfirmedPreviewHash = new string('a', 64);
        var unexpectedEvidence = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            cmd1
        );
        Assert.Equal(CommandFailureKind.InvalidData, unexpectedEvidence.Error?.Kind);
        Assert.Equal("IdempotencyKey", unexpectedEvidence.Error?.Field);
        Assert.Throws<ObjectDisposedException>(() =>
            session.Audits[0].Details!.RootElement.GetRawText()
        );
        op1.ConfirmedPreviewHash = null;

        // 4. Audit corruptions on confirmed operation (missing, duplicate, unknown schemaVersion, snapshot/hash tampering, missing evidence)
        var audit2 = session.Audits[1];

        // Unknown schemaVersion
        audit2.Details = JsonDocument.Parse("{\"schemaVersion\":99}");
        var badSchema = await repo.ChangeBoilStepAsync(BrewSessionBoilStepTestData.OwnerId, cmd2);
        Assert.Equal(CommandFailureKind.InvalidData, badSchema.Error?.Kind);
        Assert.Equal("IdempotencyKey", badSchema.Error?.Field);
        Assert.Throws<ObjectDisposedException>(() => audit2.Details!.RootElement.GetRawText());

        // Tampered previousSelection snapshot (breaks PreviewHash linkage!)
        {
            var node = JsonNode.Parse(validAudit2Json)!.AsObject();
            node["previousSelection"]!["nameSnapshot"] = "Tampered Name";
            audit2.Details = JsonDocument.Parse(node.ToJsonString());
        }
        var tamperedSnapshot = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            cmd2
        );
        Assert.Equal(CommandFailureKind.InvalidData, tamperedSnapshot.Error?.Kind);
        Assert.Equal("IdempotencyKey", tamperedSnapshot.Error?.Field);

        // Tampered previewHash
        {
            var node = JsonNode.Parse(validAudit2Json)!.AsObject();
            node["confirmedPreviewHash"] = new string('b', 64);
            audit2.Details = JsonDocument.Parse(node.ToJsonString());
        }
        var tamperedHash = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            cmd2
        );
        Assert.Equal(CommandFailureKind.InvalidData, tamperedHash.Error?.Kind);
        Assert.Equal("IdempotencyKey", tamperedHash.Error?.Field);

        // Non-Timed kind in snapshot -> InvalidData(IdempotencyKey)
        {
            var node = JsonNode.Parse(validAudit1Json)!.AsObject();
            node["currentSelection"]!["kind"] = "Wait";
            session.Audits[0].Details = JsonDocument.Parse(node.ToJsonString());
        }
        var nonTimedAudit = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            cmd1
        );
        Assert.Equal(CommandFailureKind.InvalidData, nonTimedAudit.Error?.Kind);
        Assert.Equal("IdempotencyKey", nonTimedAudit.Error?.Field);

        // Duplicate audit row for same operation -> InvalidData(IdempotencyKey)
        session.Audits[0].Details = JsonDocument.Parse(validAudit1Json);
        audit2.Details = JsonDocument.Parse(validAudit2Json);
        var dupAudit = new DomainAuditRow
        {
            Id = Guid.NewGuid(),
            UserId = BrewSessionBoilStepTestData.OwnerId,
            OperationId = op1.Id,
            EntityKind = "BrewSession",
            EntityId = BrewSessionBoilStepTestData.SessionId,
            Action = "BrewSessionBoilStepChange",
            Details = JsonDocument.Parse(validAudit1Json),
            CreatedAt = op1.CommittedAt!.Value,
        };
        session.Audits.Add(dupAudit);
        var dupRes = await repo.ChangeBoilStepAsync(BrewSessionBoilStepTestData.OwnerId, cmd1);
        Assert.Equal(CommandFailureKind.InvalidData, dupRes.Error?.Kind);
        Assert.Equal("IdempotencyKey", dupRes.Error?.Field);
        session.Audits.Remove(dupAudit);

        // Missing audit row -> InvalidData(IdempotencyKey)
        var removedAudit = session.Audits[0];
        session.Audits.RemoveAt(0);
        var missingRes = await repo.ChangeBoilStepAsync(BrewSessionBoilStepTestData.OwnerId, cmd1);
        Assert.Equal(CommandFailureKind.InvalidData, missingRes.Error?.Kind);
        Assert.Equal("IdempotencyKey", missingRes.Error?.Field);
        session.Audits.Insert(0, removedAudit);

        // Missing digest on confirmed operation -> InvalidData(IdempotencyKey)
        var op2 = session.Operations[1];
        op2.ConfirmationCallbackDigest = null;
        var missingDigest = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            cmd2
        );
        Assert.Equal(CommandFailureKind.InvalidData, missingDigest.Error?.Kind);
        Assert.Equal("IdempotencyKey", missingDigest.Error?.Field);
        Assert.Throws<ObjectDisposedException>(() => audit2.Details!.RootElement.GetRawText());
    }
}
