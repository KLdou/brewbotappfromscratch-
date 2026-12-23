using System.Text.Json;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Repositories;
using static BrewBotApp.Infrastructure.Tests.Repositories.BrewActualResultCommandTestData;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewActualResultCommandWriteTests
{
    [Fact]
    public async Task RecalculateAsync_positive_end_to_end_calculates_stages_links_audits_updates_pointer_and_advances_version_once()
    {
        var capturedLocks = new List<long>();
        var session = new BrewActualResultCommandTestSession();
        session.Sessions.Add(
            MakeSession(status: "Fermenting", concurrencyVersion: 4L, boilStepId: BoilStepId)
        );
        SeedStandardBrewFacts(session);
        var repo = CreateRepo(session, capturedLocks: capturedLocks);

        var res = await repo.RecalculateAsync(
            OwnerId,
            PrepareRecalculate("recalc-1", SessionId, 4L)
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        var val = res.Value!;
        Assert.Equal(SessionId, val.BrewSessionId);
        Assert.Equal(5L, val.SessionConcurrencyVersion);
        Assert.NotEqual(Guid.Empty, val.OperationId);
        Assert.Equal(BaseNow, val.CommittedAt);
        Assert.False(val.WasReplayed);
        Assert.NotEqual(Guid.Empty, val.CalculationId);
        Assert.Null(val.PreviousCalculationId);
        Assert.Equal(5.32m, val.Snapshot.AbvPercent);
        Assert.Equal(41.52m, val.Snapshot.Ibu);
        Assert.Equal(20000m, val.Snapshot.PostBoilMl);
        Assert.Equal(4, val.CreatedCorrectionIds.Count);
        Assert.Equal(4, val.CreatedCorrectionIds.Distinct().Count());
        Assert.Equal(4, val.Snapshot.MeasurementInputs.Count);
        Assert.All(
            val.Snapshot.MeasurementInputs,
            mi =>
            {
                Assert.True(mi.CorrectionId.HasValue);
                Assert.NotEqual(Guid.Empty, mi.CorrectionId.Value);
                Assert.Contains(mi.CorrectionId.Value, val.CreatedCorrectionIds);
            }
        );
        var ogInput = Assert.Single(val.Snapshot.MeasurementInputs, mi => mi.Role == "OG");
        Assert.True(ogInput.CorrectionOutcome.DerivedExtractBrix.HasValue);
        var volInput = Assert.Single(
            val.Snapshot.MeasurementInputs,
            mi => mi.Role == "PostBoilVolume"
        );
        Assert.Null(volInput.CorrectionOutcome.DerivedExtractBrix);

        // Session pointer updated and ConcurrencyVersion advanced once
        Assert.Equal(val.CalculationId, session.Sessions[0].CurrentCalculationId);
        Assert.Equal(5L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(BaseNow, session.Sessions[0].UpdatedAt);
        Assert.Equal(4, session.FlushCount);
        Assert.Equal(1, session.CommitCount);
        Assert.Equal(0, session.RollbackCount);

        // Lock order: idempotency lock -> owner session lock
        Assert.Equal(
            [
                InventoryWriteLocks.ComputeIdempotencyLockKey(OwnerId, "recalc-1"),
                BrewSessionWriteLocks.ComputeOwnerSessionLockKey(OwnerId),
            ],
            capturedLocks
        );

        // DomainOperationRow: no confirmation columns set
        var op = Assert.Single(session.Operations);
        Assert.Equal(val.OperationId, op.Id);
        Assert.Equal(OwnerId, op.UserId);
        Assert.Equal("BrewActualResultRecalculate", op.Kind);
        Assert.Equal("Committed", op.Status);
        Assert.Equal(SessionId, op.TargetSessionId);
        Assert.Equal(BaseNow, op.CommittedAt);
        Assert.Null(op.ConfirmedPreviewHash);
        Assert.Null(op.ConfirmedAt);
        Assert.Null(op.ConfirmationSourceMessageId);
        Assert.Null(op.ConfirmationCallbackDigest);

        // BrewEventRow
        var ev = Assert.Single(session.Events);
        Assert.Equal("ActualResultCalculated", ev.Kind);
        Assert.Equal(BaseNow, ev.OccurredAt);
        Assert.Equal(BaseNow, ev.CreatedAt);
        Assert.Equal(val.OperationId, ev.OperationId);
        Assert.Contains(val.CalculationId.ToString("D"), ev.Description, StringComparison.Ordinal);

        // DomainAuditRow: 1 main BrewCalculation + 4 MeasurementCorrection links
        Assert.Equal(5, session.Audits.Count);
        var mainAudit = Assert.Single(
            session.Audits,
            a => a.EntityKind == "BrewCalculation" && a.Action == "BrewActualResultRecalculate"
        );
        Assert.Equal(val.CalculationId, mainAudit.EntityId);
        Assert.Equal(val.OperationId, mainAudit.OperationId);
        Assert.Equal(BaseNow, mainAudit.CreatedAt);
        Assert.NotNull(mainAudit.Details);
        Assert.Equal(2, mainAudit.Details!.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(
            4,
            mainAudit.Details.RootElement.GetProperty("createdCorrectionCount").GetInt32()
        );

        var linkAudits = session
            .Audits.Where(a => a.EntityKind == "MeasurementCorrection")
            .ToList();
        Assert.Equal(4, linkAudits.Count);
        Assert.All(
            linkAudits,
            l =>
            {
                Assert.Equal(OwnerId, l.UserId);
                Assert.Equal(val.OperationId, l.OperationId);
                Assert.Equal("Created", l.Action);
                Assert.Null(l.Details);
                Assert.Equal(BaseNow, l.CreatedAt);
            }
        );
        Assert.Equal(
            val.CreatedCorrectionIds.OrderBy(x => x),
            linkAudits.Select(l => l.EntityId).OrderBy(x => x)
        );
    }

    [Fact]
    public async Task RecalculateAsync_second_call_preserves_history_reuses_preferences_and_creates_zero_correction_links()
    {
        var session = new BrewActualResultCommandTestSession();
        session.Sessions.Add(
            MakeSession(status: "Fermenting", concurrencyVersion: 4L, boilStepId: BoilStepId)
        );
        SeedStandardBrewFacts(session);
        var clock = new AdjustableTimeProvider(BaseNow);
        var repo = CreateRepo(session, clock: clock);

        var first = await repo.RecalculateAsync(
            OwnerId,
            PrepareRecalculate("recalc-1", SessionId, 4L)
        );
        Assert.True(first.IsSuccess, $"Unexpected error: {first.Error}");
        var firstCalcId = first.Value!.CalculationId;

        clock.UtcNow = BaseNow.AddMinutes(5);
        var second = await repo.RecalculateAsync(
            OwnerId,
            PrepareRecalculate("recalc-2", SessionId, 5L)
        );
        Assert.True(second.IsSuccess, $"Unexpected error: {second.Error}");
        var val2 = second.Value!;
        Assert.Equal(6L, val2.SessionConcurrencyVersion);
        Assert.Equal(firstCalcId, val2.PreviousCalculationId);
        Assert.NotEqual(firstCalcId, val2.CalculationId);
        Assert.Empty(val2.CreatedCorrectionIds);
        Assert.Equal(val2.CalculationId, session.Sessions[0].CurrentCalculationId);
        Assert.Equal(2, session.Calculations.Count);
        Assert.Equal(4, session.MeasurementCorrections.Count);

        var op2Audits = session.Audits.Where(a => a.OperationId == val2.OperationId).ToList();
        var main2 = Assert.Single(op2Audits);
        Assert.Equal("BrewCalculation", main2.EntityKind);
        Assert.Equal(val2.CalculationId, main2.EntityId);
        Assert.Equal(
            0,
            main2.Details!.RootElement.GetProperty("createdCorrectionCount").GetInt32()
        );
        Assert.DoesNotContain(op2Audits, a => a.EntityKind == "MeasurementCorrection");
    }

    [Theory]
    [InlineData("Brewing")]
    [InlineData("Fermenting")]
    [InlineData("Packaging")]
    [InlineData("Completed")]
    public async Task RecalculateAsync_supports_writable_statuses_and_empty_facts_with_missing_codes(
        string status
    )
    {
        var session = new BrewActualResultCommandTestSession();
        session.Plans.Add(MakePlan());
        session.PlanRevisions.Add(MakePlanRevision());
        session.Sessions.Add(MakeSession(status: status, concurrencyVersion: 1L, boilStepId: null));
        var repo = CreateRepo(session);

        var res = await repo.RecalculateAsync(
            OwnerId,
            PrepareRecalculate("recalc-empty", SessionId, 1L)
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        var val = res.Value!;
        Assert.Null(val.Snapshot.AbvPercent);
        Assert.Null(val.Snapshot.Ibu);
        Assert.Null(val.Snapshot.PreBoilMl);
        Assert.Null(val.Snapshot.PostBoilMl);
        Assert.Empty(val.CreatedCorrectionIds);
        Assert.Contains("OG_MISSING", val.Snapshot.MissingInputCodes);
        Assert.Contains("BOIL_STEP_MISSING", val.Snapshot.MissingInputCodes);
        Assert.Single(session.Audits);
    }

    [Fact]
    public async Task RecalculateAsync_rejects_missing_foreign_cancelled_archived_invalid_and_version_mismatch_sessions()
    {
        // Missing / foreign session -> NotFound("BrewSessionId")
        {
            var session = new BrewActualResultCommandTestSession();
            session.Sessions.Add(MakeSession(userId: OtherOwnerId));
            var repo = CreateRepo(session);

            var res = await repo.RecalculateAsync(
                OwnerId,
                PrepareRecalculate("miss-1", SessionId, 4L)
            );
            Assert.Equal(CommandFailureKind.NotFound, res.Error?.Kind);
            Assert.Equal("BrewSessionId", res.Error?.Field);
            Assert.Equal(1, session.RollbackCount);
            Assert.Equal(0, session.CommitCount);
        }

        // Cancelled or Archived -> Conflict("BrewSessionId")
        foreach (
            var badSession in new[]
            {
                MakeSession(status: "Cancelled"),
                MakeSession(status: "Fermenting", archivedAt: BaseNow.AddDays(-1)),
            }
        )
        {
            var session = new BrewActualResultCommandTestSession();
            session.Sessions.Add(badSession);
            var repo = CreateRepo(session);

            var res = await repo.RecalculateAsync(
                OwnerId,
                PrepareRecalculate("closed-1", SessionId, 4L)
            );
            Assert.Equal(CommandFailureKind.Conflict, res.Error?.Kind);
            Assert.Equal("BrewSessionId", res.Error?.Field);
            Assert.Equal(1, session.RollbackCount);
            Assert.Equal(0, session.CommitCount);
        }

        // Unknown Status -> InvalidData("Status")
        {
            var session = new BrewActualResultCommandTestSession();
            session.Sessions.Add(MakeSession(status: "Draft"));
            var repo = CreateRepo(session);

            var res = await repo.RecalculateAsync(
                OwnerId,
                PrepareRecalculate("status-1", SessionId, 4L)
            );
            Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
            Assert.Equal("Status", res.Error?.Field);
            Assert.Equal(1, session.RollbackCount);
            Assert.Equal(0, session.CommitCount);
        }

        // Empty BrewPlanId or PlanRevisionId -> InvalidData("BrewPlanId")
        foreach (
            var badSession in new[]
            {
                MakeSession(brewPlanId: Guid.Empty),
                MakeSession(planRevisionId: Guid.Empty),
            }
        )
        {
            var session = new BrewActualResultCommandTestSession();
            session.Sessions.Add(badSession);
            var repo = CreateRepo(session);

            var res = await repo.RecalculateAsync(
                OwnerId,
                PrepareRecalculate("plan-1", SessionId, 4L)
            );
            Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
            Assert.Equal("BrewPlanId", res.Error?.Field);
            Assert.Equal(1, session.RollbackCount);
            Assert.Equal(0, session.CommitCount);
        }

        // ConcurrencyVersion < 1 -> InvalidData("SessionConcurrencyVersion")
        {
            var session = new BrewActualResultCommandTestSession();
            session.Sessions.Add(MakeSession(concurrencyVersion: 0L));
            var repo = CreateRepo(session);

            var res = await repo.RecalculateAsync(
                OwnerId,
                PrepareRecalculate("ver-bad", SessionId, 4L)
            );
            Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
            Assert.Equal("SessionConcurrencyVersion", res.Error?.Field);
            Assert.Equal(1, session.RollbackCount);
            Assert.Equal(0, session.CommitCount);
        }

        // Version mismatch / long.MaxValue -> Conflict("ExpectedSessionConcurrencyVersion")
        foreach (
            var (sessionVer, expectedVer) in new[] { (5L, 4L), (long.MaxValue, long.MaxValue) }
        )
        {
            var session = new BrewActualResultCommandTestSession();
            session.Sessions.Add(MakeSession(concurrencyVersion: sessionVer));
            var repo = CreateRepo(session);

            var res = await repo.RecalculateAsync(
                OwnerId,
                PrepareRecalculate("ver-conflict", SessionId, expectedVer)
            );
            Assert.Equal(CommandFailureKind.Conflict, res.Error?.Kind);
            Assert.Equal("ExpectedSessionConcurrencyVersion", res.Error?.Field);
            Assert.Equal(1, session.RollbackCount);
            Assert.Equal(0, session.CommitCount);
        }
    }

    [Fact]
    public async Task RecalculateAsync_rolls_back_phase1_cleanly_when_stage_async_fails()
    {
        var session = new BrewActualResultCommandTestSession();
        // Missing BrewPlanRow causes real BrewActualResultWriter.StageAsync to fail with InvalidData("BrewPlanId")
        session.Sessions.Add(MakeSession(status: "Fermenting", concurrencyVersion: 4L));
        var repo = CreateRepo(session);

        var res = await repo.RecalculateAsync(
            OwnerId,
            PrepareRecalculate("stage-fail", SessionId, 4L)
        );

        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
        Assert.Equal("BrewPlanId", res.Error?.Field);
        Assert.Equal(1, session.FlushCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Empty(session.Calculations);
        Assert.Empty(session.Operations);
        Assert.Empty(session.Audits);
        Assert.Empty(session.Events);
    }
}
