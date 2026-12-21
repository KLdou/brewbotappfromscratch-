using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionBoilStepWriteTests
{
    private static BrewSessionBoilStepWriteRepository CreateRepo(
        BrewSessionBoilStepTestSession session,
        IBrewSessionBoilStepConfirmationContext? confirmation = null,
        TimeProvider? clock = null,
        List<long>? capturedLocks = null
    )
    {
        var tp =
            clock
            ?? new BrewSessionBoilStepTestData.FixedTimeProvider(
                BrewSessionBoilStepTestData.BaseNow
            );
        var uow = new EfUnitOfWork(session, tp);
        var db = BrewSessionBoilStepTestData.CreateDummyDbContext(
            BrewSessionBoilStepTestData.BaseNow,
            capturedLocks
        );
        return new BrewSessionBoilStepWriteRepository(
            uow,
            db,
            confirmation ?? new UnavailableBrewSessionBoilStepConfirmationContext(),
            BrewSessionBoilStepTestData.CreateRealAutoRecalculator(uow, db),
            tp
        );
    }

    [Fact]
    public async Task ChangeBoilStepAsync_set_replace_and_clear_full_lifecycle_preserves_steps_clears_calculation_and_enforces_locks()
    {
        var capturedLocks = new List<long>();
        var session = new BrewSessionBoilStepTestSession();
        var confirmation = new BrewSessionBoilStepTestData.TestBoilStepConfirmationContext();
        var clock = new BrewSessionBoilStepTestData.AdjustableTimeProvider(
            BrewSessionBoilStepTestData.BaseNow
        );
        var repo = CreateRepo(session, confirmation, clock, capturedLocks);

        var sStartA = BrewSessionBoilStepTestData.BaseNow.AddHours(-2);
        var sEndA = BrewSessionBoilStepTestData.BaseNow.AddHours(-1);
        session.Sessions.Add(
            BrewSessionBoilStepTestData.CreateSession(
                status: "Fermenting",
                concurrencyVersion: 4L,
                currentCalculationId: BrewSessionBoilStepTestData.CalcId
            )
        );
        // Same NameSnapshot on A and B to verify selection uses StepId, not name
        var stepA = BrewSessionBoilStepTestData.CreateStep(
            BrewSessionBoilStepTestData.StepAId,
            kind: "Timed",
            nameSnapshot: "Boil",
            status: "Completed",
            concurrencyVersion: 2L,
            actualStartAt: sStartA,
            actualEndAt: sEndA,
            position: 1,
            notes: "Keep notes untouched"
        );
        var stepB = BrewSessionBoilStepTestData.CreateStep(
            BrewSessionBoilStepTestData.StepBId,
            kind: "Timed",
            nameSnapshot: "Boil",
            status: "Active",
            concurrencyVersion: 5L,
            actualStartAt: BrewSessionBoilStepTestData.BaseNow.AddMinutes(-30),
            actualEndAt: null,
            position: 2
        );
        session.Steps.Add(stepA);
        session.Steps.Add(stepB);

        // 1. First Set A (empty link mode) -> commits immediately without preview/confirmation
        var setA = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "boil-set-a",
                BrewSessionBoilStepTestData.SessionId,
                4L,
                "Set",
                BrewSessionBoilStepTestData.StepAId,
                2L
            )
        );

        Assert.True(setA.IsSuccess, $"Unexpected error: {setA.Error}");
        Assert.True(setA.Value!.Committed);
        Assert.False(setA.Value.WasReplayed);
        Assert.Equal(5L, setA.Value.SessionConcurrencyVersion);
        Assert.Equal("Set", setA.Value.Action);
        Assert.Equal(BrewSessionBoilStepTestData.StepAId, setA.Value.StepId);
        Assert.Null(setA.Value.PreviousSelection);
        Assert.Equal(BrewSessionBoilStepTestData.StepAId, setA.Value.CurrentSelection!.StepId);
        Assert.Equal(2L, setA.Value.CurrentSelection.ConcurrencyVersion);
        Assert.Equal("Completed", setA.Value.CurrentSelection.Status);
        Assert.Equal(sStartA, setA.Value.CurrentSelection.ActualStartAt);
        Assert.Equal(sEndA, setA.Value.CurrentSelection.ActualEndAt);
        Assert.Null(setA.Value.Preview);
        Assert.Equal(BrewSessionBoilStepTestData.StepAId, session.Sessions[0].BoilStepId);
        Assert.NotNull(session.Sessions[0].CurrentCalculationId);
        Assert.NotEqual(
            BrewSessionBoilStepTestData.CalcId,
            session.Sessions[0].CurrentCalculationId
        );
        Assert.Contains(
            session.Calculations,
            c =>
                c.Id == session.Sessions[0].CurrentCalculationId
                && string.Equals(c.Scope, "ActualResult", StringComparison.Ordinal)
        );
        Assert.Equal(5L, session.Sessions[0].ConcurrencyVersion);
        // Step is NOT modified and its version does NOT advance
        Assert.Equal(2L, stepA.ConcurrencyVersion);
        Assert.Equal("Keep notes untouched", stepA.Notes);
        Assert.Equal("Fermenting", session.Sessions[0].Status);

        Assert.Equal(
            [
                InventoryWriteLocks.ComputeIdempotencyLockKey(
                    BrewSessionBoilStepTestData.OwnerId,
                    "boil-set-a"
                ),
                BrewSessionWriteLocks.ComputeOwnerSessionLockKey(
                    BrewSessionBoilStepTestData.OwnerId
                ),
            ],
            capturedLocks
        );

        var op1 = Assert.Single(session.Operations);
        Assert.Equal(BrewSessionBoilStepTestData.SessionId, op1.TargetSessionId);
        Assert.Null(op1.ConfirmedPreviewHash);
        Assert.Null(op1.ConfirmedAt);
        Assert.Null(op1.ConfirmationSourceMessageId);
        Assert.Null(op1.ConfirmationCallbackDigest);

        var ev1 = Assert.Single(session.Events);
        Assert.Equal("BoilStepSelectionChanged", ev1.Kind);
        Assert.Equal(BrewSessionBoilStepTestData.StepAId, ev1.StepId);
        Assert.Equal(BrewSessionBoilStepTestData.BaseNow, ev1.OccurredAt);
        Assert.Equal(BrewSessionBoilStepTestData.BaseNow, ev1.CreatedAt);

        var audit1 = Assert.Single(session.Audits);
        Assert.Equal("BrewSession", audit1.EntityKind);
        Assert.Equal(BrewSessionBoilStepTestData.SessionId, audit1.EntityId);
        Assert.Equal("BrewSessionBoilStepChange", audit1.Action);

        // 2. Replace A -> B: preview first (non-committed), then confirm
        session.Sessions[0].CurrentCalculationId = BrewSessionBoilStepTestData.CalcId;
        var previewB = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "boil-replace-b",
                BrewSessionBoilStepTestData.SessionId,
                5L,
                "Set",
                BrewSessionBoilStepTestData.StepBId,
                5L
            )
        );
        Assert.True(previewB.IsSuccess, $"Unexpected error: {previewB.Error}");
        Assert.False(previewB.Value!.Committed);
        Assert.False(previewB.Value.WasReplayed);
        Assert.Equal(5L, previewB.Value.SessionConcurrencyVersion);
        Assert.Null(previewB.Value.OperationId);
        Assert.Null(previewB.Value.CommittedAt);
        Assert.Equal(BrewSessionBoilStepTestData.StepAId, previewB.Value.PreviousSelection!.StepId);
        Assert.Equal(BrewSessionBoilStepTestData.StepAId, previewB.Value.CurrentSelection!.StepId);
        Assert.NotNull(previewB.Value.Preview);
        Assert.Equal(
            BrewSessionBoilStepTestData.StepBId,
            previewB.Value.Preview!.ProposedSelection!.StepId
        );
        Assert.Equal(
            BrewSessionBoilStepTestData.CalcId,
            previewB.Value.Preview.CurrentCalculationId
        );
        Assert.Equal(BrewSessionBoilStepTestData.StepAId, session.Sessions[0].BoilStepId);
        Assert.Equal(BrewSessionBoilStepTestData.CalcId, session.Sessions[0].CurrentCalculationId);

        var confirmTime = BrewSessionBoilStepTestData.BaseNow.AddMinutes(5);
        clock.UtcNow = confirmTime;
        confirmation.Current = BrewSessionBoilStepTestData.CreateConfirmation(
            BrewSessionBoilStepTestData.OwnerId,
            "boil-replace-b",
            BrewSessionBoilStepTestData.SessionId,
            BrewSessionBoilStepTestData.StepBId,
            previewB.Value.Preview.PreviewHash,
            previewB.Value.Preview.IssuedAtUtc,
            previewB.Value.Preview.ExpiresAtUtc,
            confirmTime,
            callbackDigest: Enumerable.Repeat((byte)0x11, 32).ToArray()
        );
        var replaceB = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "boil-replace-b",
                BrewSessionBoilStepTestData.SessionId,
                5L,
                "Set",
                BrewSessionBoilStepTestData.StepBId,
                5L,
                previewB.Value.Preview.PreviewHash
            )
        );
        Assert.True(replaceB.IsSuccess, $"Unexpected error: {replaceB.Error}");
        Assert.True(replaceB.Value!.Committed);
        Assert.Equal(6L, replaceB.Value.SessionConcurrencyVersion);
        Assert.Equal(BrewSessionBoilStepTestData.StepAId, replaceB.Value.PreviousSelection!.StepId);
        Assert.Equal(BrewSessionBoilStepTestData.StepBId, replaceB.Value.CurrentSelection!.StepId);
        Assert.Null(replaceB.Value.Preview);
        Assert.Equal(BrewSessionBoilStepTestData.StepBId, session.Sessions[0].BoilStepId);
        Assert.NotNull(session.Sessions[0].CurrentCalculationId);
        Assert.NotEqual(
            BrewSessionBoilStepTestData.CalcId,
            session.Sessions[0].CurrentCalculationId
        );

        // 3. Clear B: preview first, then confirm -> returns to empty BoilStepId = null
        var previewClear = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "boil-clear-b",
                BrewSessionBoilStepTestData.SessionId,
                6L,
                "Clear",
                BrewSessionBoilStepTestData.StepBId,
                5L
            )
        );
        Assert.True(previewClear.IsSuccess, $"Unexpected error: {previewClear.Error}");
        Assert.False(previewClear.Value!.Committed);
        Assert.Null(previewClear.Value.Preview!.ProposedSelection);
        Assert.Equal(
            BrewSessionBoilStepTestData.StepBId,
            previewClear.Value.Preview.CurrentSelection.StepId
        );

        confirmation.Current = BrewSessionBoilStepTestData.CreateConfirmation(
            BrewSessionBoilStepTestData.OwnerId,
            "boil-clear-b",
            BrewSessionBoilStepTestData.SessionId,
            BrewSessionBoilStepTestData.StepBId,
            previewClear.Value.Preview.PreviewHash,
            previewClear.Value.Preview.IssuedAtUtc,
            previewClear.Value.Preview.ExpiresAtUtc,
            confirmTime,
            callbackDigest: Enumerable.Repeat((byte)0x22, 32).ToArray()
        );
        var clearB = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "boil-clear-b",
                BrewSessionBoilStepTestData.SessionId,
                6L,
                "Clear",
                BrewSessionBoilStepTestData.StepBId,
                5L,
                previewClear.Value.Preview.PreviewHash
            )
        );
        Assert.True(clearB.IsSuccess, $"Unexpected error: {clearB.Error}");
        Assert.True(clearB.Value!.Committed);
        Assert.Equal(7L, clearB.Value.SessionConcurrencyVersion);
        Assert.Equal(BrewSessionBoilStepTestData.StepBId, clearB.Value.PreviousSelection!.StepId);
        Assert.Null(clearB.Value.CurrentSelection);
        Assert.Null(session.Sessions[0].BoilStepId);
    }

    [Theory]
    [InlineData("Brewing")]
    [InlineData("Fermenting")]
    [InlineData("Packaging")]
    [InlineData("Completed")]
    public async Task ChangeBoilStepAsync_allows_writable_session_statuses_and_incomplete_or_equal_bounds(
        string sessionStatus
    )
    {
        var session = new BrewSessionBoilStepTestSession();
        var repo = CreateRepo(session);
        session.Sessions.Add(
            BrewSessionBoilStepTestData.CreateSession(status: sessionStatus, concurrencyVersion: 1L)
        );
        var equalTime = BrewSessionBoilStepTestData.BaseNow.AddMinutes(-10);
        session.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                BrewSessionBoilStepTestData.StepAId,
                kind: "Timed",
                status: "Completed",
                concurrencyVersion: long.MaxValue,
                actualStartAt: equalTime,
                actualEndAt: equalTime
            )
        );

        var res = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "boil-status-ok",
                BrewSessionBoilStepTestData.SessionId,
                1L,
                "Set",
                BrewSessionBoilStepTestData.StepAId,
                long.MaxValue
            )
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.Equal(2L, res.Value!.SessionConcurrencyVersion);
        Assert.Equal(long.MaxValue, res.Value.CurrentSelection!.ConcurrencyVersion);
        Assert.Equal(long.MaxValue, session.Steps[0].ConcurrencyVersion);
    }

    [Theory]
    [InlineData("Pending")]
    [InlineData("Active")]
    [InlineData("Completed")]
    public async Task ChangeBoilStepAsync_allows_Timed_in_Pending_Active_Completed_and_incomplete_bounds(
        string stepStatus
    )
    {
        var session = new BrewSessionBoilStepTestSession();
        var repo = CreateRepo(session);
        session.Sessions.Add(BrewSessionBoilStepTestData.CreateSession(concurrencyVersion: 1L));
        session.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                BrewSessionBoilStepTestData.StepAId,
                kind: "Timed",
                status: stepStatus,
                concurrencyVersion: 1L,
                actualStartAt: null,
                actualEndAt: null
            )
        );

        var res = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "boil-step-status-ok",
                BrewSessionBoilStepTestData.SessionId,
                1L,
                "Set",
                BrewSessionBoilStepTestData.StepAId,
                1L
            )
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
    }

    [Fact]
    public async Task ChangeBoilStepAsync_rejects_cross_owner_missing_cancelled_archived_and_version_mismatches()
    {
        var session = new BrewSessionBoilStepTestSession();
        var repo = CreateRepo(session);
        session.Sessions.Add(BrewSessionBoilStepTestData.CreateSession(concurrencyVersion: 4L));
        session.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                BrewSessionBoilStepTestData.StepAId,
                concurrencyVersion: 2L
            )
        );
        session.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                BrewSessionBoilStepTestData.StepBId,
                sessionId: BrewSessionBoilStepTestData.OtherSessionId,
                concurrencyVersion: 2L
            )
        );

        // Cross-owner session -> NotFound(BrewSessionId)
        var crossOwner = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OtherOwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "err-owner",
                BrewSessionBoilStepTestData.SessionId,
                4L,
                "Set",
                BrewSessionBoilStepTestData.StepAId,
                2L
            )
        );
        Assert.Equal(CommandFailureKind.NotFound, crossOwner.Error?.Kind);
        Assert.Equal("BrewSessionId", crossOwner.Error?.Field);

        // Missing step or step in other session -> NotFound(StepId)
        var otherSessionStep = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "err-other-step",
                BrewSessionBoilStepTestData.SessionId,
                4L,
                "Set",
                BrewSessionBoilStepTestData.StepBId,
                2L
            )
        );
        Assert.Equal(CommandFailureKind.NotFound, otherSessionStep.Error?.Kind);
        Assert.Equal("StepId", otherSessionStep.Error?.Field);

        // Session version mismatch -> Conflict(ExpectedSessionConcurrencyVersion)
        var badSessionVer = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "err-sver",
                BrewSessionBoilStepTestData.SessionId,
                99L,
                "Set",
                BrewSessionBoilStepTestData.StepAId,
                2L
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, badSessionVer.Error?.Kind);
        Assert.Equal("ExpectedSessionConcurrencyVersion", badSessionVer.Error?.Field);

        // Step version mismatch -> Conflict(ExpectedStepConcurrencyVersion)
        var badStepVer = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "err-stepver",
                BrewSessionBoilStepTestData.SessionId,
                4L,
                "Set",
                BrewSessionBoilStepTestData.StepAId,
                99L
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, badStepVer.Error?.Kind);
        Assert.Equal("ExpectedStepConcurrencyVersion", badStepVer.Error?.Field);

        // Session long.MaxValue -> Conflict(ExpectedSessionConcurrencyVersion)
        session.Sessions[0].ConcurrencyVersion = long.MaxValue;
        var maxSessionVer = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "err-smax",
                BrewSessionBoilStepTestData.SessionId,
                long.MaxValue,
                "Set",
                BrewSessionBoilStepTestData.StepAId,
                2L
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, maxSessionVer.Error?.Kind);
        Assert.Equal("ExpectedSessionConcurrencyVersion", maxSessionVer.Error?.Field);

        // Cancelled & Archived -> Conflict(BrewSessionId)
        session.Sessions[0].ConcurrencyVersion = 4L;
        session.Sessions[0].Status = "Cancelled";
        var cancelled = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "err-cancelled",
                BrewSessionBoilStepTestData.SessionId,
                4L,
                "Set",
                BrewSessionBoilStepTestData.StepAId,
                2L
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, cancelled.Error?.Kind);
        Assert.Equal("BrewSessionId", cancelled.Error?.Field);

        session.Sessions[0].Status = "Fermenting";
        session.Sessions[0].ArchivedAt = BrewSessionBoilStepTestData.BaseNow;
        var archived = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "err-archived",
                BrewSessionBoilStepTestData.SessionId,
                4L,
                "Set",
                BrewSessionBoilStepTestData.StepAId,
                2L
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, archived.Error?.Kind);
        Assert.Equal("BrewSessionId", archived.Error?.Field);
        Assert.Empty(session.Operations);
    }

    [Fact]
    public async Task ChangeBoilStepAsync_rejects_invalid_kind_or_status_duplicates_and_allows_clearing_or_replacing_skipped_or_cancelled_previous_step()
    {
        var session = new BrewSessionBoilStepTestSession();
        var confirmation = new BrewSessionBoilStepTestData.TestBoilStepConfirmationContext();
        var repo = CreateRepo(session, confirmation);
        session.Sessions.Add(BrewSessionBoilStepTestData.CreateSession(concurrencyVersion: 4L));
        session.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                BrewSessionBoilStepTestData.StepAId,
                kind: "Action",
                status: "Completed",
                concurrencyVersion: 1L
            )
        );
        session.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                BrewSessionBoilStepTestData.StepBId,
                kind: "Timed",
                status: "Skipped",
                concurrencyVersion: 1L
            )
        );
        session.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                BrewSessionBoilStepTestData.StepOtherId,
                kind: "Timed",
                status: "Completed",
                concurrencyVersion: 1L
            )
        );

        // Non-Timed -> Conflict(StepId)
        var nonTimed = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "err-nontimed",
                BrewSessionBoilStepTestData.SessionId,
                4L,
                "Set",
                BrewSessionBoilStepTestData.StepAId,
                1L
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, nonTimed.Error?.Kind);
        Assert.Equal("StepId", nonTimed.Error?.Field);

        // Skipped -> Conflict(StepId)
        var skipped = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "err-skipped",
                BrewSessionBoilStepTestData.SessionId,
                4L,
                "Set",
                BrewSessionBoilStepTestData.StepBId,
                1L
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, skipped.Error?.Kind);
        Assert.Equal("StepId", skipped.Error?.Field);

        // Clear when nothing selected -> Conflict(StepId)
        var clearEmpty = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "err-clearempty",
                BrewSessionBoilStepTestData.SessionId,
                4L,
                "Clear",
                BrewSessionBoilStepTestData.StepOtherId,
                1L
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, clearEmpty.Error?.Kind);
        Assert.Equal("StepId", clearEmpty.Error?.Field);

        // First Set with unexpected hash -> Conflict(ConfirmedPreviewHash)
        var unexpHash = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "err-unexphash",
                BrewSessionBoilStepTestData.SessionId,
                4L,
                "Set",
                BrewSessionBoilStepTestData.StepOtherId,
                1L,
                new string('a', 64)
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, unexpHash.Error?.Kind);
        Assert.Equal("ConfirmedPreviewHash", unexpHash.Error?.Field);

        // Now mark StepB (Timed, Skipped) as currently selected boil step -> can preview & Clear or replace with StepOther
        session.Sessions[0].BoilStepId = BrewSessionBoilStepTestData.StepBId;

        // Set same step already selected -> Conflict(StepId)
        var sameStep = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "err-same",
                BrewSessionBoilStepTestData.SessionId,
                4L,
                "Set",
                BrewSessionBoilStepTestData.StepBId,
                1L
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, sameStep.Error?.Kind);
        Assert.Equal("StepId", sameStep.Error?.Field);

        // Clear wrong StepId -> Conflict(StepId)
        var clearWrong = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "err-clearwrong",
                BrewSessionBoilStepTestData.SessionId,
                4L,
                "Clear",
                BrewSessionBoilStepTestData.StepOtherId,
                1L
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, clearWrong.Error?.Kind);
        Assert.Equal("StepId", clearWrong.Error?.Field);

        // Preview and confirm replacing Skipped StepB with Completed StepOther -> allowed!
        var previewReplace = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "ok-replace-skipped",
                BrewSessionBoilStepTestData.SessionId,
                4L,
                "Set",
                BrewSessionBoilStepTestData.StepOtherId,
                1L
            )
        );
        Assert.True(previewReplace.IsSuccess, $"Unexpected error: {previewReplace.Error}");
        confirmation.Current = BrewSessionBoilStepTestData.CreateConfirmation(
            BrewSessionBoilStepTestData.OwnerId,
            "ok-replace-skipped",
            BrewSessionBoilStepTestData.SessionId,
            BrewSessionBoilStepTestData.StepOtherId,
            previewReplace.Value!.Preview!.PreviewHash,
            previewReplace.Value.Preview.IssuedAtUtc,
            previewReplace.Value.Preview.ExpiresAtUtc,
            BrewSessionBoilStepTestData.BaseNow,
            callbackDigest: Enumerable.Repeat((byte)0x33, 32).ToArray()
        );
        var replaced = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "ok-replace-skipped",
                BrewSessionBoilStepTestData.SessionId,
                4L,
                "Set",
                BrewSessionBoilStepTestData.StepOtherId,
                1L,
                previewReplace.Value.Preview.PreviewHash
            )
        );
        Assert.True(replaced.IsSuccess, $"Unexpected error: {replaced.Error}");
        Assert.Equal("Skipped", replaced.Value!.PreviousSelection!.Status);
        Assert.Equal(
            BrewSessionBoilStepTestData.StepOtherId,
            replaced.Value.CurrentSelection!.StepId
        );

        // Mark StepOther as Cancelled and verify Clear with confirmation succeeds
        session.Steps.Single(s => s.Id == BrewSessionBoilStepTestData.StepOtherId).Status =
            "Cancelled";
        var previewClearCancelled = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "ok-clear-cancelled",
                BrewSessionBoilStepTestData.SessionId,
                5L,
                "Clear",
                BrewSessionBoilStepTestData.StepOtherId,
                1L
            )
        );
        Assert.True(
            previewClearCancelled.IsSuccess,
            $"Unexpected error: {previewClearCancelled.Error}"
        );
        confirmation.Current = BrewSessionBoilStepTestData.CreateConfirmation(
            BrewSessionBoilStepTestData.OwnerId,
            "ok-clear-cancelled",
            BrewSessionBoilStepTestData.SessionId,
            BrewSessionBoilStepTestData.StepOtherId,
            previewClearCancelled.Value!.Preview!.PreviewHash,
            previewClearCancelled.Value.Preview.IssuedAtUtc,
            previewClearCancelled.Value.Preview.ExpiresAtUtc,
            BrewSessionBoilStepTestData.BaseNow,
            callbackDigest: Enumerable.Repeat((byte)0x44, 32).ToArray()
        );
        var clearedCancelled = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "ok-clear-cancelled",
                BrewSessionBoilStepTestData.SessionId,
                5L,
                "Clear",
                BrewSessionBoilStepTestData.StepOtherId,
                1L,
                previewClearCancelled.Value.Preview.PreviewHash
            )
        );
        Assert.True(clearedCancelled.IsSuccess, $"Unexpected error: {clearedCancelled.Error}");
        Assert.Equal("Cancelled", clearedCancelled.Value!.PreviousSelection!.Status);
        Assert.Null(clearedCancelled.Value.CurrentSelection);
    }

    [Fact]
    public async Task ChangeBoilStepAsync_rejects_broken_links_plan_revision_mismatch_and_invalid_step_data_with_InvalidData_BoilStepId_and_zero_writes()
    {
        var cases = new Action<BrewSessionBoilStepTestSession>[]
        {
            // Dangling BoilStepId
            s => s.Sessions[0].BoilStepId = Guid.NewGuid(),
            // Non-Timed in current BoilStepId
            s =>
            {
                s.Sessions[0].BoilStepId = BrewSessionBoilStepTestData.StepBId;
                s.Steps.Add(
                    BrewSessionBoilStepTestData.CreateStep(
                        BrewSessionBoilStepTestData.StepBId,
                        kind: "Wait"
                    )
                );
            },
            // PlanId mismatch on target step
            s => s.Steps[0].BrewPlanId = BrewSessionBoilStepTestData.OtherPlanId,
            // Frozen PlanRevisionId mismatch on target step
            s => s.Steps[0].PlanRevisionId = BrewSessionBoilStepTestData.OtherPlanRevisionId,
            // PlanRevisionId mismatch on current BoilStepId
            s =>
            {
                s.Sessions[0].BoilStepId = BrewSessionBoilStepTestData.StepBId;
                s.Steps.Add(
                    BrewSessionBoilStepTestData.CreateStep(
                        BrewSessionBoilStepTestData.StepBId,
                        planRevisionId: BrewSessionBoilStepTestData.OtherPlanRevisionId
                    )
                );
            },
            // Step ConcurrencyVersion <= 0
            s => s.Steps[0].ConcurrencyVersion = 0L,
            // Empty NameSnapshot
            s => s.Steps[0].NameSnapshot = "   ",
            // Unknown status
            s => s.Steps[0].Status = "Paused",
            // Sub-microsecond timestamp
            s =>
                s.Steps[0].ActualStartAt = new DateTimeOffset(
                    BrewSessionBoilStepTestData.BaseNow.UtcTicks + 1L,
                    TimeSpan.Zero
                ),
            // Inverted bounds (ActualEndAt < ActualStartAt)
            s =>
            {
                s.Steps[0].ActualStartAt = BrewSessionBoilStepTestData.BaseNow;
                s.Steps[0].ActualEndAt = BrewSessionBoilStepTestData.BaseNow.AddMinutes(-1);
            },
        };

        foreach (var corrupt in cases)
        {
            var session = new BrewSessionBoilStepTestSession();
            session.Sessions.Add(BrewSessionBoilStepTestData.CreateSession(concurrencyVersion: 4L));
            session.Steps.Add(
                BrewSessionBoilStepTestData.CreateStep(
                    BrewSessionBoilStepTestData.StepAId,
                    concurrencyVersion: 2L
                )
            );
            corrupt(session);

            var repo = CreateRepo(session);
            var res = await repo.ChangeBoilStepAsync(
                BrewSessionBoilStepTestData.OwnerId,
                BrewSessionBoilStepTestData.PrepareChange(
                    "invalid-data-case",
                    BrewSessionBoilStepTestData.SessionId,
                    4L,
                    "Set",
                    BrewSessionBoilStepTestData.StepAId,
                    2L
                )
            );

            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
            Assert.Equal("BoilStepId", res.Error?.Field);
            Assert.Empty(session.Operations);
            Assert.Empty(session.Events);
            Assert.Empty(session.Audits);
            Assert.Equal(0, session.CommitCount);
            Assert.Equal(1, session.RollbackCount);
        }
    }
}
