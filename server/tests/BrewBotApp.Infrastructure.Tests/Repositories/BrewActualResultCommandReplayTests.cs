using System.Text.Json;
using System.Text.Json.Nodes;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using static BrewBotApp.Infrastructure.Tests.Repositories.BrewActualResultCommandTestData;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewActualResultCommandReplayTests
{
    [Fact]
    public async Task RecalculateAsync_replays_original_calculation_and_correction_links_after_subsequent_recalc_fact_mutations_and_session_cancellation_using_only_idempotency_lock()
    {
        var capturedLocks = new List<long>();
        var session = new BrewActualResultCommandTestSession();
        var clock = new AdjustableTimeProvider(BaseNow);
        session.Sessions.Add(
            MakeSession(status: "Fermenting", concurrencyVersion: 4L, boilStepId: BoilStepId)
        );
        SeedStandardBrewFacts(session);
        var repo = CreateRepo(session, clock: clock, capturedLocks: capturedLocks);

        // 1. First recalculation (creates 4 corrections)
        var cmd1 = PrepareRecalculate("rep-1", SessionId, 4L);
        var res1 = await repo.RecalculateAsync(OwnerId, cmd1);
        Assert.True(res1.IsSuccess, $"Unexpected error: {res1.Error}");

        // 2. Second recalculation (reuses preferences, 0 new corrections, updates CurrentCalculationId)
        clock.UtcNow = BaseNow.AddMinutes(10);
        var cmd2 = PrepareRecalculate("rep-2", SessionId, 5L);
        var res2 = await repo.RecalculateAsync(OwnerId, cmd2);
        Assert.True(res2.IsSuccess, $"Unexpected error: {res2.Error}");

        // Snapshot raw audit JSON before mutating live state
        var audit1Main = Assert.Single(
            session.Audits,
            a => a.OperationId == res1.Value!.OperationId && a.EntityKind == "BrewCalculation"
        );
        var audit2Main = Assert.Single(
            session.Audits,
            a => a.OperationId == res2.Value!.OperationId && a.EntityKind == "BrewCalculation"
        );
        var validAudit1Json = audit1Main.Details!.RootElement.GetRawText();
        var validAudit2Json = audit2Main.Details!.RootElement.GetRawText();

        // Mutate live state: change selections, measurements, boil step, usages, cancel + archive session, advance clock
        session.Selections.Clear();
        session.Steps[0].ActualEndAt = BaseNow.AddHours(5);
        session.Steps[0].Status = "Cancelled";
        session.Usages[0].CurrentRevisionId = Guid.NewGuid();
        session.Sessions[0].Status = "Cancelled";
        session.Sessions[0].ArchivedAt = BaseNow.AddDays(1);
        session.Sessions[0].BoilStepId = null;
        clock.UtcNow = BaseNow.AddDays(30);

        // Replay must NOT access live BrewSessionRow, BrewMeasurementSelectionRow, BrewSessionStepRow, or BrewIngredientUsageRow
        var forbiddenTablesAccessed = new List<Type>();
        session.OnTableAccess = t =>
        {
            if (
                t == typeof(BrewSessionRow)
                || t == typeof(BrewMeasurementSelectionRow)
                || t == typeof(BrewSessionStepRow)
                || t == typeof(BrewIngredientUsageRow)
            )
            {
                forbiddenTablesAccessed.Add(t);
            }
        };

        capturedLocks.Clear();
        var replay1 = await repo.RecalculateAsync(OwnerId, cmd1);
        Assert.True(replay1.IsSuccess, $"Unexpected replay1 error: {replay1.Error}");
        Assert.Empty(forbiddenTablesAccessed);
        Assert.Equal(
            [InventoryWriteLocks.ComputeIdempotencyLockKey(OwnerId, "rep-1")],
            capturedLocks
        );

        var r1 = replay1.Value!;
        Assert.True(r1.WasReplayed);
        Assert.Equal(res1.Value!.BrewSessionId, r1.BrewSessionId);
        Assert.Equal(res1.Value.SessionConcurrencyVersion, r1.SessionConcurrencyVersion);
        Assert.Equal(res1.Value.OperationId, r1.OperationId);
        Assert.Equal(res1.Value.CommittedAt, r1.CommittedAt);
        Assert.Equal(res1.Value.CalculationId, r1.CalculationId);
        Assert.Equal(res1.Value.PreviousCalculationId, r1.PreviousCalculationId);
        Assert.Equal(res1.Value.CreatedCorrectionIds, r1.CreatedCorrectionIds);
        Assert.Equal(res1.Value.Snapshot.AbvPercent, r1.Snapshot.AbvPercent);
        Assert.Equal(res1.Value.Snapshot.Ibu, r1.Snapshot.Ibu);
        Assert.Equal(res1.Value.Snapshot.PostBoilMl, r1.Snapshot.PostBoilMl);
        Assert.Equal(res1.Value.Snapshot.BoilStepId, r1.Snapshot.BoilStepId);
        Assert.Equal(res1.Value.Snapshot.MissingInputCodes, r1.Snapshot.MissingInputCodes);
        Assert.Equal(
            res1.Value.Snapshot.MeasurementInputs.Count,
            r1.Snapshot.MeasurementInputs.Count
        );
        Assert.Equal(res1.Value.Snapshot.MeasurementInputs, r1.Snapshot.MeasurementInputs);
        Assert.Equal(res1.Value.Snapshot.UsageInputs.Count, r1.Snapshot.UsageInputs.Count);
        Assert.Equal(res1.Value.Snapshot.UsageInputs, r1.Snapshot.UsageInputs);
        Assert.Throws<ObjectDisposedException>(() => audit1Main.Details!.RootElement.GetRawText());

        // Replay second op (0 created corrections)
        capturedLocks.Clear();
        var replay2 = await repo.RecalculateAsync(OwnerId, cmd2);
        Assert.True(replay2.IsSuccess, $"Unexpected replay2 error: {replay2.Error}");
        Assert.Empty(forbiddenTablesAccessed);
        Assert.Equal(
            [InventoryWriteLocks.ComputeIdempotencyLockKey(OwnerId, "rep-2")],
            capturedLocks
        );
        Assert.True(replay2.Value!.WasReplayed);
        Assert.Equal(res2.Value!.CalculationId, replay2.Value.CalculationId);
        Assert.Equal(res1.Value.CalculationId, replay2.Value.PreviousCalculationId);
        Assert.Empty(replay2.Value.CreatedCorrectionIds);
        Assert.Equal(
            res2.Value.Snapshot.MeasurementInputs,
            replay2.Value.Snapshot.MeasurementInputs
        );
        Assert.Equal(res2.Value.Snapshot.UsageInputs, replay2.Value.Snapshot.UsageInputs);
        Assert.Equal(0, session.CommitCount - 2); // Only 2 commits total from initial runs

        // Reset audit1Main for negative tests below
        session.OnTableAccess = null;
        audit1Main.Details = JsonDocument.Parse(validAudit1Json);
        audit2Main.Details = JsonDocument.Parse(validAudit2Json);

        // Negative 1: Different intent / non-committed operation -> Conflict("IdempotencyKey")
        var diffIntent = await repo.RecalculateAsync(
            OwnerId,
            PrepareRecalculate("rep-1", SessionId, 99L)
        );
        Assert.Equal(CommandFailureKind.Conflict, diffIntent.Error?.Kind);
        Assert.Equal("IdempotencyKey", diffIntent.Error?.Field);

        var op1 = session.Operations[0];
        var savedOp1Status = op1.Status;
        op1.Status = "Prepared";
        var nonCommitted = await repo.RecalculateAsync(OwnerId, cmd1);
        Assert.Equal(CommandFailureKind.Conflict, nonCommitted.Error?.Kind);
        Assert.Equal("IdempotencyKey", nonCommitted.Error?.Field);
        op1.Status = savedOp1Status;

        // Negative 2: Non-empty confirmation columns on domain_operation -> InvalidData("IdempotencyKey")
        op1.ConfirmedPreviewHash = new string('a', 64);
        var unexpectedConf = await repo.RecalculateAsync(OwnerId, cmd1);
        Assert.Equal(CommandFailureKind.InvalidData, unexpectedConf.Error?.Kind);
        Assert.Equal("IdempotencyKey", unexpectedConf.Error?.Field);
        op1.ConfirmedPreviewHash = null;

        // Negative 3: Unknown schemaVersion -> InvalidData("IdempotencyKey") and disposes JsonDocument
        audit1Main.Details = JsonDocument.Parse("{\"schemaVersion\":99}");
        var badSchema = await repo.RecalculateAsync(OwnerId, cmd1);
        Assert.Equal(CommandFailureKind.InvalidData, badSchema.Error?.Kind);
        Assert.Equal("IdempotencyKey", badSchema.Error?.Field);
        Assert.Throws<ObjectDisposedException>(() => audit1Main.Details!.RootElement.GetRawText());

        // Negative 4: Missing link audit -> InvalidData("IdempotencyKey")
        audit1Main.Details = JsonDocument.Parse(validAudit1Json);
        var firstLink = session.Audits.First(a =>
            a.OperationId == op1.Id && a.EntityKind == "MeasurementCorrection"
        );
        session.Audits.Remove(firstLink);
        var missingLink = await repo.RecalculateAsync(OwnerId, cmd1);
        Assert.Equal(CommandFailureKind.InvalidData, missingLink.Error?.Kind);
        Assert.Equal("IdempotencyKey", missingLink.Error?.Field);
        Assert.Throws<ObjectDisposedException>(() => audit1Main.Details!.RootElement.GetRawText());
        session.Audits.Add(firstLink);

        // Negative 5: Extra link audit -> InvalidData("IdempotencyKey")
        audit1Main.Details = JsonDocument.Parse(validAudit1Json);
        var extraLink = new DomainAuditRow
        {
            Id = Guid.NewGuid(),
            UserId = OwnerId,
            OperationId = op1.Id,
            EntityKind = "MeasurementCorrection",
            EntityId = Guid.NewGuid(),
            Action = "Created",
            Details = null,
            CreatedAt = op1.CommittedAt!.Value,
        };
        session.Audits.Add(extraLink);
        var extraLinkRes = await repo.RecalculateAsync(OwnerId, cmd1);
        Assert.Equal(CommandFailureKind.InvalidData, extraLinkRes.Error?.Kind);
        Assert.Equal("IdempotencyKey", extraLinkRes.Error?.Field);
        session.Audits.Remove(extraLink);

        // Negative 6: Duplicate main audit -> InvalidData("IdempotencyKey")
        audit1Main.Details = JsonDocument.Parse(validAudit1Json);
        var dupMain = new DomainAuditRow
        {
            Id = Guid.NewGuid(),
            UserId = OwnerId,
            OperationId = op1.Id,
            EntityKind = "BrewCalculation",
            EntityId = res1.Value.CalculationId,
            Action = "BrewActualResultRecalculate",
            Details = JsonDocument.Parse(validAudit1Json),
            CreatedAt = op1.CommittedAt!.Value,
        };
        session.Audits.Add(dupMain);
        var dupMainRes = await repo.RecalculateAsync(OwnerId, cmd1);
        Assert.Equal(CommandFailureKind.InvalidData, dupMainRes.Error?.Kind);
        Assert.Equal("IdempotencyKey", dupMainRes.Error?.Field);
        Assert.Throws<ObjectDisposedException>(() => dupMain.Details!.RootElement.GetRawText());
        session.Audits.Remove(dupMain);

        // Negative 7: Tampered BrewCalculationRow -> InvalidData("IdempotencyKey")
        audit1Main.Details = JsonDocument.Parse(validAudit1Json);
        var calc1 = session.Calculations.Single(c => c.Id == res1.Value.CalculationId);
        var savedAbv = calc1.AbvPercent;
        calc1.AbvPercent = 9.99m;
        var tamperedCalc = await repo.RecalculateAsync(OwnerId, cmd1);
        Assert.Equal(CommandFailureKind.InvalidData, tamperedCalc.Error?.Kind);
        Assert.Equal("IdempotencyKey", tamperedCalc.Error?.Field);
        calc1.AbvPercent = savedAbv;

        // Negative 8: Tampered CalculationMeasurementInputRow (missing input row) -> InvalidData("IdempotencyKey")
        audit1Main.Details = JsonDocument.Parse(validAudit1Json);
        var removedMeasInput = session.CalculationMeasurementInputs.First(mi =>
            mi.CalculationId == calc1.Id
        );
        session.CalculationMeasurementInputs.Remove(removedMeasInput);
        var missingMeasInput = await repo.RecalculateAsync(OwnerId, cmd1);
        Assert.Equal(CommandFailureKind.InvalidData, missingMeasInput.Error?.Kind);
        Assert.Equal("IdempotencyKey", missingMeasInput.Error?.Field);
        session.CalculationMeasurementInputs.Add(removedMeasInput);

        // Negative 9: Tampered CalculationUsageInputRow (missing usage input row) -> InvalidData("IdempotencyKey")
        audit1Main.Details = JsonDocument.Parse(validAudit1Json);
        var removedUsageInput = session.CalculationUsageInputs.First(ui =>
            ui.CalculationId == calc1.Id
        );
        session.CalculationUsageInputs.Remove(removedUsageInput);
        var missingUsageInput = await repo.RecalculateAsync(OwnerId, cmd1);
        Assert.Equal(CommandFailureKind.InvalidData, missingUsageInput.Error?.Kind);
        Assert.Equal("IdempotencyKey", missingUsageInput.Error?.Field);
        session.CalculationUsageInputs.Add(removedUsageInput);

        // Negative 10: Tampered created correction CreatedAt -> InvalidData("IdempotencyKey")
        audit1Main.Details = JsonDocument.Parse(validAudit1Json);
        var createdCorr = session.MeasurementCorrections.First(c =>
            c.Id == res1.Value.CreatedCorrectionIds[0]
        );
        var savedCorrCreated = createdCorr.CreatedAt;
        createdCorr.CreatedAt = BaseNow.AddSeconds(-1);
        var badCorrDate = await repo.RecalculateAsync(OwnerId, cmd1);
        Assert.Equal(CommandFailureKind.InvalidData, badCorrDate.Error?.Kind);
        Assert.Equal("IdempotencyKey", badCorrDate.Error?.Field);
        createdCorr.CreatedAt = savedCorrCreated;

        // Negative 11: Missing BrewCalculationRow -> InvalidData("IdempotencyKey")
        audit1Main.Details = JsonDocument.Parse(validAudit1Json);
        session.Calculations.Remove(calc1);
        var missingCalc = await repo.RecalculateAsync(OwnerId, cmd1);
        Assert.Equal(CommandFailureKind.InvalidData, missingCalc.Error?.Kind);
        Assert.Equal("IdempotencyKey", missingCalc.Error?.Field);
        session.Calculations.Add(calc1);

        // Negative 12: Foreign MeasurementRevisionRow (LEFT JOIN orphan) -> InvalidData("IdempotencyKey")
        audit1Main.Details = JsonDocument.Parse(validAudit1Json);
        var targetMeasRev = session.MeasurementRevisions.First(r =>
            r.Id == removedMeasInput.MeasurementRevisionId
        );
        var savedMeasRevUser = targetMeasRev.UserId;
        targetMeasRev.UserId = OtherOwnerId;
        var foreignMeasRev = await repo.RecalculateAsync(OwnerId, cmd1);
        Assert.Equal(CommandFailureKind.InvalidData, foreignMeasRev.Error?.Kind);
        Assert.Equal("IdempotencyKey", foreignMeasRev.Error?.Field);
        targetMeasRev.UserId = savedMeasRevUser;

        // Negative 13: Foreign BrewUsageRevisionRow (LEFT JOIN orphan) -> InvalidData("IdempotencyKey")
        audit1Main.Details = JsonDocument.Parse(validAudit1Json);
        var targetUsageRev = session.UsageRevisions.First(r =>
            r.Id == removedUsageInput.UsageRevisionId
        );
        var savedUsageRevUser = targetUsageRev.UserId;
        targetUsageRev.UserId = OtherOwnerId;
        var foreignUsageRev = await repo.RecalculateAsync(OwnerId, cmd1);
        Assert.Equal(CommandFailureKind.InvalidData, foreignUsageRev.Error?.Kind);
        Assert.Equal("IdempotencyKey", foreignUsageRev.Error?.Field);
        targetUsageRev.UserId = savedUsageRevUser;

        // Negative 14: Tampered JSON createdCorrectionCount -> InvalidData("IdempotencyKey")
        {
            var node = JsonNode.Parse(validAudit1Json)!.AsObject();
            node["createdCorrectionCount"] = 3;
            audit1Main.Details = JsonDocument.Parse(node.ToJsonString());
        }
        var badJsonCount = await repo.RecalculateAsync(OwnerId, cmd1);
        Assert.Equal(CommandFailureKind.InvalidData, badJsonCount.Error?.Kind);
        Assert.Equal("IdempotencyKey", badJsonCount.Error?.Field);
    }
}
