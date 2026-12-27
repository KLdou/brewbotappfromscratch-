using System.Text.Json;
using System.Text.Json.Nodes;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using static BrewBotApp.Infrastructure.Tests.Repositories.BrewSessionBoilStepTestData;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionBoilStepIntegrityTests
{
    private static BrewSessionBoilStepWriteRepository CreateRepo(
        BrewSessionBoilStepTestSession session,
        TimeProvider? clock = null,
        IBrewSessionBoilStepConfirmationContext? confirmation = null,
        BrewBotDbContext? dbOverride = null
    ) => CreateRepository(session, clock, confirmation, dbOverride);

    [Fact]
    public async Task ChangeBoilStepAsync_rejects_empty_CurrentCalculationId_before_preview_or_flush_while_preserving_precedence_and_valid_paths()
    {
        // 1. First Set with CurrentCalculationId == Guid.Empty -> InvalidData(CurrentCalculationId), 0 flushes, 0 commits, clean tracker
        {
            var session = new BrewSessionBoilStepTestSession();
            session.Sessions.Add(
                CreateSession(
                    concurrencyVersion: 4L,
                    boilStepId: null,
                    currentCalculationId: Guid.Empty
                )
            );
            session.Steps.Add(CreateStep(StepAId, concurrencyVersion: 2L));
            var db = CreateDummyDbContext(BaseNow);
            var repo = CreateRepo(session, dbOverride: db);

            var res = await repo.ChangeBoilStepAsync(
                OwnerId,
                PrepareChange("empty-calc-set", SessionId, 4L, "Set", StepAId, 2L)
            );

            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
            Assert.Equal("CurrentCalculationId", res.Error?.Field);
            Assert.Equal(0, session.FlushCount);
            Assert.Equal(0, session.CommitCount);
            Assert.Equal(1, session.RollbackCount);
            Assert.False(db.ChangeTracker.HasChanges());
        }

        // 2. Replacement Set preview & Clear preview with CurrentCalculationId == Guid.Empty -> InvalidData(CurrentCalculationId) before preview
        foreach (
            var (action, targetStepId, stepVer) in new[]
            {
                ("Set", StepBId, 3L),
                ("Clear", StepAId, 2L),
            }
        )
        {
            var session = new BrewSessionBoilStepTestSession();
            session.Sessions.Add(
                CreateSession(
                    concurrencyVersion: 4L,
                    boilStepId: StepAId,
                    currentCalculationId: Guid.Empty
                )
            );
            session.Steps.Add(CreateStep(StepAId, concurrencyVersion: 2L));
            session.Steps.Add(CreateStep(StepBId, concurrencyVersion: 3L));
            var repo = CreateRepo(session);

            var res = await repo.ChangeBoilStepAsync(
                OwnerId,
                PrepareChange($"empty-calc-{action}", SessionId, 4L, action, targetStepId, stepVer)
            );

            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
            Assert.Equal("CurrentCalculationId", res.Error?.Field);
            Assert.Equal(0, session.FlushCount);
            Assert.Equal(0, session.CommitCount);
        }

        // 3. Owner, status/archive, and version guards still take precedence over Guid.Empty CurrentCalculationId
        {
            var session = new BrewSessionBoilStepTestSession();
            session.Sessions.Add(
                CreateSession(
                    userId: OtherOwnerId,
                    concurrencyVersion: 4L,
                    currentCalculationId: Guid.Empty
                )
            );
            var repo = CreateRepo(session);
            var foreign = await repo.ChangeBoilStepAsync(
                OwnerId,
                PrepareChange("empty-calc-foreign", SessionId, 4L, "Set", StepAId, 2L)
            );
            Assert.Equal(CommandFailureKind.NotFound, foreign.Error?.Kind);
            Assert.Equal("BrewSessionId", foreign.Error?.Field);
        }
        {
            var session = new BrewSessionBoilStepTestSession();
            session.Sessions.Add(
                CreateSession(
                    status: "Cancelled",
                    concurrencyVersion: 4L,
                    currentCalculationId: Guid.Empty
                )
            );
            var repo = CreateRepo(session);
            var cancelled = await repo.ChangeBoilStepAsync(
                OwnerId,
                PrepareChange("empty-calc-cancelled", SessionId, 4L, "Set", StepAId, 2L)
            );
            Assert.Equal(CommandFailureKind.Conflict, cancelled.Error?.Kind);
            Assert.Equal("BrewSessionId", cancelled.Error?.Field);
        }
        {
            var session = new BrewSessionBoilStepTestSession();
            session.Sessions.Add(
                CreateSession(concurrencyVersion: 5L, currentCalculationId: Guid.Empty)
            );
            var repo = CreateRepo(session);
            var staleVer = await repo.ChangeBoilStepAsync(
                OwnerId,
                PrepareChange("empty-calc-ver", SessionId, 4L, "Set", StepAId, 2L)
            );
            Assert.Equal(CommandFailureKind.Conflict, staleVer.Error?.Kind);
            Assert.Equal("ExpectedSessionConcurrencyVersion", staleVer.Error?.Field);
        }

        // 4. Valid null / non-empty CurrentCalculationId still succeed, and historical replay does not read live BrewSessionRow
        {
            var session = new BrewSessionBoilStepTestSession();
            session.Sessions.Add(
                CreateSession(concurrencyVersion: 4L, boilStepId: null, currentCalculationId: null)
            );
            session.Steps.Add(CreateStep(StepAId, concurrencyVersion: 2L));
            var repo = CreateRepo(session);
            var cmd = PrepareChange("valid-null-calc", SessionId, 4L, "Set", StepAId, 2L);
            var first = await repo.ChangeBoilStepAsync(OwnerId, cmd);
            Assert.True(first.IsSuccess, $"Unexpected error: {first.Error}");
            Assert.NotNull(session.Sessions[0].CurrentCalculationId);

            // Corrupt live session CurrentCalculationId after commit; replay must ignore live BrewSessionRow
            session.Sessions[0].CurrentCalculationId = Guid.Empty;
            var sessionTableAccessed = false;
            session.OnTableAccess = t =>
            {
                if (t == typeof(BrewSessionRow))
                {
                    sessionTableAccessed = true;
                }
            };
            var replayed = await repo.ChangeBoilStepAsync(OwnerId, cmd);
            Assert.True(replayed.IsSuccess, $"Unexpected replay error: {replayed.Error}");
            Assert.True(replayed.Value!.WasReplayed);
            Assert.False(sessionTableAccessed);
        }
    }

    [Fact]
    public async Task ChangeBoilStepAsync_replay_enforces_historical_confirmation_time_bounds_without_comparing_retry_wall_clock()
    {
        var session = new BrewSessionBoilStepTestSession();
        var clock = new AdjustableTimeProvider(BaseNow);
        session.Sessions.Add(
            CreateSession(concurrencyVersion: 4L, boilStepId: StepAId, currentCalculationId: CalcId)
        );
        session.Steps.Add(CreateStep(StepAId, concurrencyVersion: 2L));
        session.Steps.Add(CreateStep(StepBId, concurrencyVersion: 3L));
        var confirmation = new TestBoilStepConfirmationContext();
        var repo = CreateRepo(session, clock: clock, confirmation: confirmation);

        // Issue preview at BaseNow (expires at BaseNow + 30 min)
        var previewCmd = PrepareChange("time-bounds-1", SessionId, 4L, "Set", StepBId, 3L);
        var previewRes = await repo.ChangeBoilStepAsync(OwnerId, previewCmd);
        Assert.True(previewRes.IsSuccess, $"Unexpected preview error: {previewRes.Error}");
        var preview = previewRes.Value!.Preview!;
        var issuedUtc = preview.IssuedAtUtc;
        var expiresUtc = preview.ExpiresAtUtc;

        // Commit at the LAST valid microsecond (expiresUtc - 1 microsecond)
        var lastValidMicrosecond = expiresUtc.AddTicks(-10);
        clock.UtcNow = lastValidMicrosecond;
        confirmation.Current = CreateConfirmation(
            OwnerId,
            "time-bounds-1",
            SessionId,
            StepBId,
            preview.PreviewHash,
            issuedUtc,
            expiresUtc,
            lastValidMicrosecond,
            callbackDigest: new byte[32]
        );
        var confirmCmd = PrepareChange(
            "time-bounds-1",
            SessionId,
            4L,
            "Set",
            StepBId,
            3L,
            preview.PreviewHash
        );
        var committed = await repo.ChangeBoilStepAsync(OwnerId, confirmCmd);
        Assert.True(committed.IsSuccess, $"Unexpected commit error: {committed.Error}");
        Assert.Equal(lastValidMicrosecond, committed.Value!.CommittedAt);

        var op = Assert.Single(session.Operations);
        var audit = Assert.Single(session.Audits);
        var validAuditJson = audit.Details!.RootElement.GetRawText();

        // 1. Delayed retry 10 days after expiry succeeds (never compares retry wall clock)
        clock.UtcNow = expiresUtc.AddDays(10);
        var delayedReplay = await repo.ChangeBoilStepAsync(OwnerId, confirmCmd);
        Assert.True(
            delayedReplay.IsSuccess,
            $"Unexpected delayed replay error: {delayedReplay.Error}"
        );
        Assert.True(delayedReplay.Value!.WasReplayed);
        Assert.Equal(lastValidMicrosecond, delayedReplay.Value.CommittedAt);
        Assert.Equal(1, session.CommitCount);

        // Helper to set internally consistent (Operation + Audit) timestamps and assert InvalidData(IdempotencyKey)
        async Task AssertHistoricalTimingRejected(
            DateTimeOffset opConfirmedAt,
            DateTimeOffset opCommittedAt
        )
        {
            op.ConfirmedAt = opConfirmedAt;
            op.CommittedAt = opCommittedAt;
            audit.CreatedAt = opCommittedAt;
            var node = JsonNode.Parse(validAuditJson)!.AsObject();
            node["committedAt"] = opCommittedAt.ToUniversalTime().ToString("O");
            audit.Details = JsonDocument.Parse(node.ToJsonString());

            var res = await repo.ChangeBoilStepAsync(OwnerId, confirmCmd);
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
            Assert.Equal("IdempotencyKey", res.Error?.Field);
            Assert.Throws<ObjectDisposedException>(() => audit.Details!.RootElement.GetRawText());
        }

        // 2. Internally consistent corrupted timestamps: committed == expiry (confirmed < expiry)
        await AssertHistoricalTimingRejected(
            opConfirmedAt: lastValidMicrosecond,
            opCommittedAt: expiresUtc
        );

        // 3. Internally consistent corrupted timestamps: committed == expiry + 1 microsecond
        await AssertHistoricalTimingRejected(
            opConfirmedAt: lastValidMicrosecond,
            opCommittedAt: expiresUtc.AddTicks(10)
        );

        // 4. Confirmed earlier than issued (confirmed == issued - 1 microsecond)
        await AssertHistoricalTimingRejected(
            opConfirmedAt: issuedUtc.AddTicks(-10),
            opCommittedAt: lastValidMicrosecond
        );

        Assert.Equal(1, session.CommitCount);
    }

    [Fact]
    public async Task ChangeBoilStepAsync_dangling_BoilStepId_on_Clear_returns_InvalidData_without_exposing_other_sessions_or_accounts()
    {
        var danglingStepId = Guid.Parse("99999999-0000-0000-0000-000000000099");
        var missingOtherStepId = Guid.Parse("99999999-0000-0000-0000-000000000088");

        // Case A: Dangling step does not exist anywhere
        // Case B: Dangling step exists in another session of the same owner
        // Case C: Dangling step exists in another owner's account
        foreach (var scenario in new[] { "missing", "other-session", "other-owner" })
        {
            var session = new BrewSessionBoilStepTestSession();
            session.Sessions.Add(CreateSession(concurrencyVersion: 4L, boilStepId: danglingStepId));
            if (scenario == "other-session")
            {
                session.Steps.Add(
                    CreateStep(
                        danglingStepId,
                        userId: OwnerId,
                        sessionId: OtherSessionId,
                        concurrencyVersion: 2L
                    )
                );
            }
            else if (scenario == "other-owner")
            {
                session.Steps.Add(
                    CreateStep(
                        danglingStepId,
                        userId: OtherOwnerId,
                        sessionId: SessionId,
                        concurrencyVersion: 2L
                    )
                );
            }

            var repo = CreateRepo(session);
            var clearRes = await repo.ChangeBoilStepAsync(
                OwnerId,
                PrepareChange(
                    $"clear-dangling-{scenario}",
                    SessionId,
                    4L,
                    "Clear",
                    danglingStepId,
                    2L
                )
            );

            Assert.False(clearRes.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, clearRes.Error?.Kind);
            Assert.Equal("BoilStepId", clearRes.Error?.Field);
            Assert.Equal(0, session.FlushCount);
            Assert.Equal(0, session.CommitCount);

            // Control 1: Clear of an arbitrary missing/foreign StepId != BoilStepId still returns NotFound(StepId)
            var clearOtherRes = await repo.ChangeBoilStepAsync(
                OwnerId,
                PrepareChange(
                    $"clear-other-{scenario}",
                    SessionId,
                    4L,
                    "Clear",
                    missingOtherStepId,
                    2L
                )
            );
            Assert.Equal(CommandFailureKind.NotFound, clearOtherRes.Error?.Kind);
            Assert.Equal("StepId", clearOtherRes.Error?.Field);

            // Control 2: Set of missing/foreign StepId (even matching dangling BoilStepId) still returns NotFound(StepId)
            var setMissingRes = await repo.ChangeBoilStepAsync(
                OwnerId,
                PrepareChange($"set-missing-{scenario}", SessionId, 4L, "Set", danglingStepId, 2L)
            );
            Assert.Equal(CommandFailureKind.NotFound, setMissingRes.Error?.Kind);
            Assert.Equal("StepId", setMissingRes.Error?.Field);
            Assert.Equal(0, session.FlushCount);
            Assert.Equal(0, session.CommitCount);
        }

        // Control 3: Incompatible Set (non-Timed step) still returns Conflict(StepId)
        {
            var session = new BrewSessionBoilStepTestSession();
            session.Sessions.Add(CreateSession(concurrencyVersion: 4L, boilStepId: null));
            session.Steps.Add(
                CreateStep(StepAId, kind: "Action", status: "Completed", concurrencyVersion: 2L)
            );
            var repo = CreateRepo(session);

            var incompatibleSet = await repo.ChangeBoilStepAsync(
                OwnerId,
                PrepareChange("set-incompatible", SessionId, 4L, "Set", StepAId, 2L)
            );
            Assert.Equal(CommandFailureKind.Conflict, incompatibleSet.Error?.Kind);
            Assert.Equal("StepId", incompatibleSet.Error?.Field);
            Assert.Equal(0, session.FlushCount);
            Assert.Equal(0, session.CommitCount);
        }
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("other-session")]
    [InlineData("other-owner")]
    public async Task ChangeBoilStepAsync_Clear_with_distinct_target_when_BoilStepId_is_dangling_returns_NotFound_StepId_without_writes(
        string targetScenario
    )
    {
        var danglingStepId = Guid.Parse("99999999-0000-0000-0000-000000000099");
        var requestedStepId = Guid.Parse("99999999-0000-0000-0000-000000000088");
        var session = new BrewSessionBoilStepTestSession();
        session.Sessions.Add(CreateSession(concurrencyVersion: 4L, boilStepId: danglingStepId));

        if (targetScenario == "other-session")
        {
            session.Steps.Add(
                CreateStep(
                    requestedStepId,
                    userId: OwnerId,
                    sessionId: OtherSessionId,
                    concurrencyVersion: 2L
                )
            );
            var seeded = Assert.Single(session.Steps, s => s.Id == requestedStepId);
            Assert.Equal(OwnerId, seeded.UserId);
            Assert.Equal(OtherSessionId, seeded.BrewSessionId);
            Assert.Equal(2L, seeded.ConcurrencyVersion);
        }
        else if (targetScenario == "other-owner")
        {
            session.Steps.Add(
                CreateStep(
                    requestedStepId,
                    userId: OtherOwnerId,
                    sessionId: SessionId,
                    concurrencyVersion: 2L
                )
            );
            var seeded = Assert.Single(session.Steps, s => s.Id == requestedStepId);
            Assert.Equal(OtherOwnerId, seeded.UserId);
            Assert.Equal(SessionId, seeded.BrewSessionId);
            Assert.Equal(2L, seeded.ConcurrencyVersion);
        }
        else
        {
            Assert.DoesNotContain(session.Steps, s => s.Id == requestedStepId);
        }

        var repo = CreateRepo(session);
        var res = await repo.ChangeBoilStepAsync(
            OwnerId,
            PrepareChange(
                $"clear-distinct-{targetScenario}",
                SessionId,
                4L,
                "Clear",
                requestedStepId,
                2L
            )
        );

        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.NotFound, res.Error?.Kind);
        Assert.Equal("StepId", res.Error?.Field);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Empty(session.Operations);
        Assert.Empty(session.Events);
        Assert.Empty(session.Audits);
        var currentSession = Assert.Single(session.Sessions);
        Assert.Equal(danglingStepId, currentSession.BoilStepId);
        Assert.Equal(4L, currentSession.ConcurrencyVersion);
    }

    [Fact]
    public async Task ChangeBoilStepAsync_before_commit_failure_after_flush_leaves_durable_state_unchanged_and_commit_failure_throws_CommitOutcomeUnknownException()
    {
        // 1. Before-commit failure after real Phase 1 flush (FlushFailureAt = 2 during auto-recalc Phase 2)
        //    must capture staged calculation/input/audit facts and restore all visible fake tables after rollback.
        await AssertFlushFailureRollsBackStagedMutationAsync(
            idempotencyKey: "tx-fail-phase2",
            flushFailureAt: 2,
            expectNewPointerAtFault: false,
            faultMessage: "simulated phase-2 flush fault"
        );

        // 2. Successful control advances visible state with matching nonempty calculation inputs and pointer
        {
            var stepAStart = BaseNow.AddHours(-3);
            var stepAEnd = BaseNow.AddHours(-2);
            var session = new BrewSessionBoilStepTestSession();
            session.Sessions.Add(
                CreateSession(
                    concurrencyVersion: 4L,
                    boilStepId: null,
                    currentCalculationId: CalcId,
                    updatedAt: BaseNow.AddMinutes(-30)
                )
            );
            session.Steps.Add(
                CreateStep(
                    StepAId,
                    concurrencyVersion: 2L,
                    actualStartAt: stepAStart,
                    actualEndAt: stepAEnd
                )
            );
            var seeded = BrewSessionBoilStepRollbackProbe.SeedMatchingCalculationInputs(session);
            var before = BrewSessionBoilStepRollbackProbe.Capture(session);
            var repo = CreateRepo(session);

            var ok = await repo.ChangeBoilStepAsync(
                OwnerId,
                PrepareChange("tx-ok-control", SessionId, 4L, "Set", StepAId, 2L)
            );
            Assert.True(ok.IsSuccess, $"Unexpected error: {ok.Error}");
            // 1: domain flush, 2: calc/inputs flush, 3: pointer flush, 4: EfUnitOfWork pre-commit flush
            Assert.Equal(4, session.FlushCount);
            Assert.Equal(1, session.CommitCount);
            Assert.Equal(0, session.RollbackCount);

            var after = BrewSessionBoilStepRollbackProbe.Capture(session);
            AssertStagedOrCommittedMutation(
                before,
                after,
                seeded,
                idempotencyKey: "tx-ok-control",
                stepAStart: stepAStart,
                stepAEnd: stepAEnd,
                expectNewPointer: true
            );
            Assert.Equal(before.Selections, after.Selections);
        }

        // 3. Exception at CommitAsync through real EfUnitOfWork -> CommitOutcomeUnknownException, no retry, no false certainty of rollback
        {
            var innerFault = new IOException("simulated transport drop during commit");
            var session = new BrewSessionBoilStepTestSession { CommitFailure = innerFault };
            session.Sessions.Add(
                CreateSession(
                    concurrencyVersion: 4L,
                    boilStepId: null,
                    currentCalculationId: CalcId
                )
            );
            session.Steps.Add(CreateStep(StepAId, concurrencyVersion: 2L));
            session.RecordInitialDurableState();
            var repo = CreateRepo(session);

            var ex = await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
                repo.ChangeBoilStepAsync(
                    OwnerId,
                    PrepareChange("tx-commit-unknown", SessionId, 4L, "Set", StepAId, 2L)
                )
            );

            Assert.Same(innerFault, ex.InnerException);
            Assert.Equal(1, session.CommitAttemptCount); // no retry
            Assert.Equal(0, session.CommitCount);
            Assert.Equal(0, session.RollbackCount); // no false certainty of rollback
        }
    }

    [Fact]
    public async Task ChangeBoilStepAsync_final_pointer_flush_failure_restores_previous_rows_and_pointer() =>
        await AssertFlushFailureRollsBackStagedMutationAsync(
            idempotencyKey: "tx-fail-phase3-pointer",
            flushFailureAt: 3,
            expectNewPointerAtFault: true,
            faultMessage: "simulated final pointer flush fault"
        );

    private static async Task AssertFlushFailureRollsBackStagedMutationAsync(
        string idempotencyKey,
        int flushFailureAt,
        bool expectNewPointerAtFault,
        string faultMessage
    )
    {
        var stepAStart = BaseNow.AddHours(-3);
        var stepAEnd = BaseNow.AddHours(-2);
        var expectedFault = new InvalidOperationException(faultMessage);
        BrewSessionBoilStepRollbackProbe.VisibleStateSnapshot? stagedAtFault = null;

        var session = new BrewSessionBoilStepTestSession
        {
            FlushFailureAt = flushFailureAt,
            FlushFailure = expectedFault,
        };
        session.OnFlush = flush =>
        {
            if (flush == flushFailureAt)
            {
                stagedAtFault = BrewSessionBoilStepRollbackProbe.Capture(session);
            }
        };
        session.Sessions.Add(
            CreateSession(
                concurrencyVersion: 4L,
                boilStepId: null,
                currentCalculationId: CalcId,
                updatedAt: BaseNow.AddMinutes(-30)
            )
        );
        session.Steps.Add(
            CreateStep(
                StepAId,
                concurrencyVersion: 2L,
                actualStartAt: stepAStart,
                actualEndAt: stepAEnd
            )
        );
        var seeded = BrewSessionBoilStepRollbackProbe.SeedMatchingCalculationInputs(session);
        var before = BrewSessionBoilStepRollbackProbe.Capture(session);
        var repo = CreateRepo(session);

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.ChangeBoilStepAsync(
                OwnerId,
                PrepareChange(idempotencyKey, SessionId, 4L, "Set", StepAId, 2L)
            )
        );

        Assert.Same(expectedFault, thrown);
        Assert.Equal(flushFailureAt, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);

        Assert.NotNull(stagedAtFault);
        AssertStagedOrCommittedMutation(
            before,
            stagedAtFault,
            seeded,
            idempotencyKey,
            stepAStart,
            stepAEnd,
            expectNewPointer: expectNewPointerAtFault
        );

        var after = BrewSessionBoilStepRollbackProbe.Capture(session);
        BrewSessionBoilStepRollbackProbe.AssertEqual(before, after);
    }

    private static void AssertStagedOrCommittedMutation(
        BrewSessionBoilStepRollbackProbe.VisibleStateSnapshot before,
        BrewSessionBoilStepRollbackProbe.VisibleStateSnapshot current,
        BrewSessionBoilStepRollbackProbe.SeededInputs seeded,
        string idempotencyKey,
        DateTimeOffset stepAStart,
        DateTimeOffset stepAEnd,
        bool expectNewPointer
    )
    {
        Assert.Equal(before.Operations.Length + 1, current.Operations.Length);
        Assert.Equal(before.Audits.Length + 1, current.Audits.Length);
        Assert.Equal(before.Events.Length + 1, current.Events.Length);
        Assert.Equal(before.Calculations.Length + 1, current.Calculations.Length);
        Assert.Equal(
            before.CalculationMeasurementInputs.Length + seeded.ExpectedMeasurementInputs.Count,
            current.CalculationMeasurementInputs.Length
        );
        Assert.Equal(
            before.CalculationUsageInputs.Length + 1,
            current.CalculationUsageInputs.Length
        );
        Assert.Equal(before.Selections, current.Selections);

        var newOp = Assert.Single(
            current.Operations,
            o => string.Equals(o.IdempotencyKey, idempotencyKey, StringComparison.Ordinal)
        );
        Assert.Equal("BrewSessionBoilStepChange", newOp.Kind);
        Assert.Equal("Committed", newOp.Status);
        Assert.Equal(SessionId, newOp.TargetSessionId);

        var newEvent = Assert.Single(current.Events, e => e.OperationId == newOp.Id);
        Assert.Equal(SessionId, newEvent.BrewSessionId);
        Assert.Equal("BoilStepSelectionChanged", newEvent.Kind);
        Assert.Equal(StepAId, newEvent.StepId);

        var newAudit = Assert.Single(current.Audits, a => a.OperationId == newOp.Id);
        Assert.Equal("BrewSession", newAudit.EntityKind);
        Assert.Equal(SessionId, newAudit.EntityId);
        Assert.Equal("BrewSessionBoilStepChange", newAudit.Action);
        Assert.NotNull(newAudit.DetailsJson);
        using (var auditDoc = JsonDocument.Parse(newAudit.DetailsJson))
        {
            var root = auditDoc.RootElement;
            Assert.Equal("Set", root.GetProperty("action").GetString());
            Assert.Equal(SessionId, root.GetProperty("brewSessionId").GetGuid());
            Assert.Equal(StepAId, root.GetProperty("stepId").GetGuid());
            Assert.Equal(4L, root.GetProperty("expectedSessionConcurrencyVersion").GetInt64());
            Assert.Equal(5L, root.GetProperty("sessionConcurrencyVersion").GetInt64());
            Assert.Equal(2L, root.GetProperty("expectedStepConcurrencyVersion").GetInt64());
            Assert.Equal(CalcId, root.GetProperty("previousCurrentCalculationId").GetGuid());
            Assert.False(root.GetProperty("wasConfirmed").GetBoolean());
            Assert.Equal(
                StepAId,
                root.GetProperty("currentSelection").GetProperty("stepId").GetGuid()
            );
        }

        var newCalc = Assert.Single(current.Calculations, c => c.Id != CalcId);
        Assert.Equal("ActualResult", newCalc.Scope);
        Assert.Equal(5L, newCalc.SessionVersion);
        Assert.Equal(StepAId, newCalc.BoilStepId);
        Assert.Equal(2L, newCalc.BoilStepVersion);
        Assert.Equal("Completed", newCalc.BoilStepStatus);
        Assert.Equal(stepAStart, newCalc.BoilStartedAt);
        Assert.Equal(stepAEnd, newCalc.BoilEndedAt);
        Assert.Equal(41.52m, newCalc.Ibu);
        Assert.Equal(5.32m, newCalc.AbvPercent);

        var calcMeasurementInputs = current
            .CalculationMeasurementInputs.Where(mi => mi.CalculationId == newCalc.Id)
            .Select(mi => (Role: mi.Role!, RevisionId: mi.MeasurementRevisionId))
            .OrderBy(x => x.Role, StringComparer.Ordinal)
            .ToArray();
        Assert.NotEmpty(calcMeasurementInputs);
        Assert.Equal(seeded.ExpectedMeasurementInputs, calcMeasurementInputs);

        var calcUsageInput = Assert.Single(
            current.CalculationUsageInputs,
            ui => ui.CalculationId == newCalc.Id
        );
        Assert.Equal(seeded.ExpectedUsageRevisionId, calcUsageInput.UsageRevisionId);

        var currentSession = Assert.Single(current.Sessions);
        Assert.Equal(StepAId, currentSession.BoilStepId);
        Assert.Equal(5L, currentSession.ConcurrencyVersion);
        Assert.Equal(BaseNow, currentSession.UpdatedAt);
        Assert.Equal(expectNewPointer ? newCalc.Id : CalcId, currentSession.CurrentCalculationId);
    }
}
