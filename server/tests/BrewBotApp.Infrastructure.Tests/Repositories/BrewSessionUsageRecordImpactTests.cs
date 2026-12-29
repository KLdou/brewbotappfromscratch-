using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed partial class BrewSessionUsageAutoRecalculationTests
{
    [Fact]
    public async Task Record_impact_handles_100g_30g_70g_outside_plan_separate_flags_trusted_proof_and_post_expiry_replay()
    {
        // --- Case 1: 100g example, 30g => only other plan (-10 future); trusted User message proof; replay after expiry ---
        var (session30, _, _, line2Id30, futureLineId30) = Create100gDecisionSession();
        var userMsgId = Guid.NewGuid();
        session30.Messages.Add(
            new ConversationMessageRow
            {
                Id = userMsgId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "User",
                Kind = "Text",
                Text = "Yes, reduce future brew by 10g.",
                CreatedAt = baseNow,
            }
        );
        var confirmCtx30 = new TestUsageConfirmationContext();
        var clock30 = new MutableTimeProvider(baseNow);
        using var db30 = CreateDummyDbContext(baseNow);
        var repo30 = CreateRecordImpactRepo(session30, db30, confirmCtx30, clock30);

        // Unconfirmed preview (even with ConfirmCrossPlanReservationImpact=true and no hash!)
        var cmd30NoHash = CreateRecordCmd(
            "rec-30",
            expectedSessionVersion: 1L,
            stockMode: "Tracked",
            inventoryItemId: package1Id,
            originalName: null,
            amount: 30m
        ) with
        {
            PlanIngredientId = planIngId,
            ConfirmCrossPlanReservationImpact = true,
            ConfirmedPreviewHash = null,
        };
        var preview30Res = await repo30.RecordIngredientUsageAsync(ownerId, cmd30NoHash);
        Assert.True(preview30Res.IsSuccess, $"preview30 failed: {preview30Res.Error}");
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            preview30Res.Value!.Status
        );
        Assert.True(preview30Res.Value.RequiresCrossPlanConfirmation);
        Assert.False(preview30Res.Value.RequiresSiblingConfirmation);
        var preview30 = preview30Res.Value.ReservationImpactPreview!;
        Assert.NotNull(preview30);
        Assert.Equal(baseNow, preview30.IssuedAtUtc);
        Assert.Equal(baseNow.AddMinutes(30), preview30.ExpiresAtUtc);
        Assert.Equal("g", preview30.Unit);
        AssertZeroWrites(session30, expectedSessionVersion: 1L, expectedPkgAmount: 100m);

        // Trusted User message confirmation commits
        confirmCtx30.Current = new BrewSessionUsageConfirmation(
            ownerId,
            "RecordBrewIngredientUsage",
            "rec-30",
            sessionId,
            preview30.PreviewHash,
            preview30.IssuedAtUtc,
            preview30.ExpiresAtUtc,
            baseNow.AddSeconds(10),
            SourceMessageId: userMsgId,
            CallbackDigest: null
        );
        clock30.Now = baseNow.AddSeconds(10);
        var commit30 = await repo30.RecordIngredientUsageAsync(
            ownerId,
            cmd30NoHash with
            {
                ConfirmedPreviewHash = preview30.PreviewHash,
            }
        );
        Assert.True(commit30.IsSuccess, $"commit30 failed: {commit30.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, commit30.Value!.Status);
        Assert.Null(commit30.Value.ReservationImpactPreview);
        Assert.Null(commit30.Value.TargetPlanClarification);
        Assert.Equal(70m, session30.Packages.Single(p => p.Id == package1Id).CurrentAmount);
        Assert.Equal(
            20m,
            session30.Reservations.Single(r => r.PlanIngredientId == planIngId).FulfilledAmount
        );
        Assert.Equal(
            0m,
            session30.Reservations.Single(r => r.PlanIngredientId == planIngId).ReservedAmount
        );
        Assert.Equal(
            30m,
            session30.Reservations.Single(r => r.PlanIngredientId == futureLineId30).ReservedAmount
        );
        Assert.Equal(
            40m,
            session30.Reservations.Single(r => r.PlanIngredientId == line2Id30).ReservedAmount
        );
        var op30 = Assert.Single(session30.Operations);
        Assert.Equal(preview30.PreviewHash, op30.ConfirmedPreviewHash);
        Assert.Equal(userMsgId, op30.ConfirmationSourceMessageId);
        Assert.Null(op30.ConfirmationCallbackDigest);
        Assert.Equal(baseNow.AddSeconds(10), op30.ConfirmedAt);
        var imp30 = Assert.Single(session30.PlanImpacts);
        Assert.Equal(10m, imp30.ReservedReduction);
        Assert.Equal(10m, imp30.ResultingDeficit);

        // Replay after expiry (+45min) with NULL confirmation context succeeds from v2 audit
        clock30.Now = baseNow.AddMinutes(45);
        confirmCtx30.Current = null;
        var replay30 = await repo30.RecordIngredientUsageAsync(
            ownerId,
            cmd30NoHash with
            {
                ConfirmedPreviewHash = preview30.PreviewHash,
            }
        );
        Assert.True(replay30.IsSuccess, $"replay30 failed: {replay30.Error}");
        Assert.True(replay30.Value!.WasReplayed);
        Assert.Equal(commit30.Value.OperationId, replay30.Value.OperationId);
        Assert.Single(replay30.Value.AffectedPlans);
        Assert.Single(session30.Operations);
        Assert.Equal(70m, session30.Packages.Single(p => p.Id == package1Id).CurrentAmount);

        // --- Case 2: 100g example, 70g => other (-40 future) AND sibling (-10 own line); separate flags ---
        var (session70, futurePlanId70, _, line2Id70, futureLineId70) = Create100gDecisionSession();
        var confirmCtx70 = new TestUsageConfirmationContext();
        var clock70 = new MutableTimeProvider(baseNow);
        using var db70 = CreateDummyDbContext(baseNow);
        var repo70 = CreateRecordImpactRepo(session70, db70, confirmCtx70, clock70);

        var cmd70Base = CreateRecordCmd(
            "rec-70",
            expectedSessionVersion: 1L,
            stockMode: "Tracked",
            inventoryItemId: package1Id,
            originalName: null,
            amount: 70m
        ) with
        {
            PlanIngredientId = planIngId,
        };
        var p70 = await repo70.RecordIngredientUsageAsync(ownerId, cmd70Base);
        Assert.True(p70.IsSuccess);
        Assert.Equal(BrewIngredientUsageOperationStatus.ConfirmationRequired, p70.Value!.Status);
        Assert.True(p70.Value.RequiresCrossPlanConfirmation);
        Assert.True(p70.Value.RequiresSiblingConfirmation);
        var preview70 = p70.Value.ReservationImpactPreview!;
        Assert.Equal(2, p70.Value.AffectedPlans.Count);
        Assert.Equal(
            40m,
            p70.Value.AffectedPlans.Single(a =>
                a.BrewPlanId == futurePlanId70
            ).ProposedReductionAmount
        );
        Assert.Equal(
            10m,
            p70.Value.AffectedPlans.Single(a => a.BrewPlanId == planId).ProposedReductionAmount
        );

        // Only other-plan consent + proof => still ConfirmationRequired, zero writes
        var digest70 = Enumerable.Repeat((byte)0xAB, 32).ToArray();
        confirmCtx70.Current = new BrewSessionUsageConfirmation(
            ownerId,
            "RecordBrewIngredientUsage",
            "rec-70",
            sessionId,
            preview70.PreviewHash,
            preview70.IssuedAtUtc,
            preview70.ExpiresAtUtc,
            baseNow,
            SourceMessageId: null,
            CallbackDigest: digest70
        );
        var onlyOther = await repo70.RecordIngredientUsageAsync(
            ownerId,
            cmd70Base with
            {
                ConfirmCrossPlanReservationImpact = true,
                ConfirmSiblingReservationImpact = false,
                ConfirmedPreviewHash = preview70.PreviewHash,
            }
        );
        Assert.True(onlyOther.IsSuccess);
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            onlyOther.Value!.Status
        );
        AssertZeroWrites(session70, expectedSessionVersion: 1L, expectedPkgAmount: 100m);

        // Only sibling consent + proof => still ConfirmationRequired, zero writes
        var onlySib = await repo70.RecordIngredientUsageAsync(
            ownerId,
            cmd70Base with
            {
                ConfirmCrossPlanReservationImpact = false,
                ConfirmSiblingReservationImpact = true,
                ConfirmedPreviewHash = preview70.PreviewHash,
            }
        );
        Assert.True(onlySib.IsSuccess);
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            onlySib.Value!.Status
        );
        AssertZeroWrites(session70, expectedSessionVersion: 1L, expectedPkgAmount: 100m);

        // Both flags + trusted callback digest => Committed with grouped AffectedPlans incl. own sibling reduction
        // Check the stored digest after changing the original buffer.
        confirmCtx70.Current = confirmCtx70.Current with
        {
            CallbackDigest = Enumerable.Repeat((byte)0xCD, 32).ToArray(),
        };
        var commit70 = await repo70.RecordIngredientUsageAsync(
            ownerId,
            cmd70Base with
            {
                ConfirmCrossPlanReservationImpact = true,
                ConfirmSiblingReservationImpact = true,
                ConfirmedPreviewHash = preview70.PreviewHash,
            }
        );
        Assert.True(commit70.IsSuccess, $"commit70 failed: {commit70.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, commit70.Value!.Status);
        Assert.Equal(30m, session70.Packages.Single(p => p.Id == package1Id).CurrentAmount);
        Assert.Equal(
            0m,
            session70.Reservations.Single(r => r.PlanIngredientId == futureLineId70).ReservedAmount
        );
        Assert.Equal(
            30m,
            session70.Reservations.Single(r => r.PlanIngredientId == line2Id70).ReservedAmount
        );
        confirmCtx70.Current!.CallbackDigest![0] = 0;
        Assert.Equal(
            (byte)0xCD,
            Assert.Single(session70.Operations).ConfirmationCallbackDigest![0]
        );
        confirmCtx70.Current = null;
        clock70.Now = baseNow.AddHours(1);
        var replay70 = await repo70.RecordIngredientUsageAsync(
            ownerId,
            cmd70Base with
            {
                ConfirmCrossPlanReservationImpact = true,
                ConfirmSiblingReservationImpact = true,
            }
        );
        Assert.True(replay70.IsSuccess);
        Assert.True(replay70.Value!.WasReplayed);
        Assert.Equal(
            commit70.Value.AffectedPlans.ToArray(),
            replay70.Value.AffectedPlans.ToArray()
        );
        Assert.Equal(2, session70.PlanImpacts.Count);
        Assert.Equal(2, commit70.Value.AffectedPlans.Count);
        var sibPlanImpact70 = commit70.Value.AffectedPlans.Single(a => a.BrewPlanId == planId);
        Assert.Equal(10m, sibPlanImpact70.ProposedReductionAmount);
        Assert.Equal(10m, sibPlanImpact70.ResultingDeficitAmount);

        // --- Case 3: OutsidePlan = true with 30g still checks physical stock and cuts future plan without fulfilling own line ---
        var (sessionOut, _, _, _, futureLineIdOut) = Create100gDecisionSession();
        var confirmCtxOut = new TestUsageConfirmationContext();
        var clockOut = new MutableTimeProvider(baseNow);
        using var dbOut = CreateDummyDbContext(baseNow);
        var repoOut = CreateRecordImpactRepo(sessionOut, dbOut, confirmCtxOut, clockOut);
        var cmdOut = CreateRecordCmd(
            "rec-out",
            expectedSessionVersion: 1L,
            stockMode: "Tracked",
            inventoryItemId: package1Id,
            originalName: null,
            amount: 30m
        ) with
        {
            PlanIngredientId = null,
            OutsidePlan = true,
        };
        var pOut = await repoOut.RecordIngredientUsageAsync(ownerId, cmdOut);
        Assert.True(pOut.IsSuccess);
        Assert.Equal(BrewIngredientUsageOperationStatus.ConfirmationRequired, pOut.Value!.Status);
        Assert.True(pOut.Value.RequiresCrossPlanConfirmation);
        Assert.False(pOut.Value.RequiresSiblingConfirmation); // 100 demand, 70 left => 30 cut fits inside 40 future
        Assert.Equal(
            30m,
            pOut.Value.AffectedPlans.Single(a =>
                a.BrewPlanId == futurePlanId70
            ).ProposedReductionAmount
        );
        Assert.Equal(
            0m,
            sessionOut.Reservations.Single(r => r.PlanIngredientId == planIngId).FulfilledAmount
        );
        AssertZeroWrites(sessionOut, expectedSessionVersion: 1L, expectedPkgAmount: 100m);
        Assert.Equal(
            40m,
            sessionOut
                .Reservations.Single(r => r.PlanIngredientId == futureLineIdOut)
                .ReservedAmount
        );
    }

    [Fact]
    public async Task Record_impact_handles_ties_unknown_dates_ordered_choices_legacy_target_and_two_lines_same_plan()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        var planAId = Guid.Parse("77777777-7777-7777-7777-777777777761");
        var revAId = Guid.Parse("77777777-7777-7777-7777-777777777762");
        var lineA1 = Guid.Parse("99999999-9999-9999-9999-999999999961");
        var lineA2 = Guid.Parse("99999999-9999-9999-9999-999999999962");
        var planBId = Guid.Parse("77777777-7777-7777-7777-777777777771");
        var revBId = Guid.Parse("77777777-7777-7777-7777-777777777772");
        var lineB1 = Guid.Parse("99999999-9999-9999-9999-999999999971");

        session.Packages.RemoveAll(p => p.Id == package2Id);
        session.Packages.Single(p => p.Id == package1Id).CurrentAmount = 50m;
        // Both plans have unknown dates (ScheduledAt=null, ScheduledOn=null) => tied clarification
        session.Plans.AddRange([
            new BrewPlanRow
            {
                Id = planAId,
                UserId = ownerId,
                CurrentRevisionId = revAId,
                ScheduledAt = null,
                ScheduledOn = null,
                Status = "Planned",
            },
            new BrewPlanRow
            {
                Id = planBId,
                UserId = ownerId,
                CurrentRevisionId = revBId,
                ScheduledAt = null,
                ScheduledOn = null,
                Status = "Planned",
            },
        ]);
        session.PlanRevisions.AddRange([
            new BrewPlanRevisionRow
            {
                Id = revAId,
                UserId = ownerId,
                BrewPlanId = planAId,
                RevisionNumber = 1,
                NameSnapshot = "Plan A (2 lines)",
            },
            new BrewPlanRevisionRow
            {
                Id = revBId,
                UserId = ownerId,
                BrewPlanId = planBId,
                RevisionNumber = 1,
                NameSnapshot = "Plan B (1 line)",
            },
        ]);
        session.Reservations.AddRange([
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planAId,
                PlanRevisionId = revAId,
                PlanIngredientId = lineA1,
                CanonicalIngredientId = canonicalHopId,
                RequiredAmount = 15m,
                FulfilledAmount = 0m,
                ReservedAmount = 15m,
                RequiredUnit = "g",
                Status = "Active",
                ConcurrencyVersion = 1L,
            },
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planAId,
                PlanRevisionId = revAId,
                PlanIngredientId = lineA2,
                CanonicalIngredientId = canonicalHopId,
                RequiredAmount = 15m,
                FulfilledAmount = 0m,
                ReservedAmount = 15m,
                RequiredUnit = "g",
                Status = "Active",
                ConcurrencyVersion = 1L,
            },
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planBId,
                PlanRevisionId = revBId,
                PlanIngredientId = lineB1,
                CanonicalIngredientId = canonicalHopId,
                RequiredAmount = 20m,
                FulfilledAmount = 0m,
                ReservedAmount = 20m,
                RequiredUnit = "g",
                Status = "Active",
                ConcurrencyVersion = 1L,
            },
        ]);

        var confirmCtx = new TestUsageConfirmationContext();
        var clock = new MutableTimeProvider(baseNow);
        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRecordImpactRepo(session, db, confirmCtx, clock);

        // 1. Even with all flags true, tied unknown dates return clarification (no preview hash, no writes)
        var cmdBase = CreateRecordCmd(
            "tie-1",
            expectedSessionVersion: 1L,
            stockMode: "Tracked",
            inventoryItemId: package1Id,
            originalName: null,
            amount: 25m
        ) with
        {
            PlanIngredientId = null,
            OutsidePlan = true,
            ConfirmCrossPlanReservationImpact = true,
            ConfirmSiblingReservationImpact = true,
        };
        var clarRes = await repo.RecordIngredientUsageAsync(ownerId, cmdBase);
        Assert.True(clarRes.IsSuccess, $"clarRes failed: {clarRes.Error}");
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            clarRes.Value!.Status
        );
        Assert.True(clarRes.Value.RequiresTargetPlanClarification);
        Assert.Null(clarRes.Value.ReservationImpactPreview);
        Assert.Empty(clarRes.Value.AffectedPlans);
        Assert.Equal([planAId, planBId], clarRes.Value.TargetPlanClarification!.CandidatePlanIds);
        AssertZeroWrites(session, expectedSessionVersion: 1L, expectedPkgAmount: 50m);

        // 2. Ordered ScopedPlanChoice picks Plan A => cuts BOTH lines of Plan A (15 + 10 = 25), leaving Plan B untouched!
        var hopPool = new BrewSessionUsageProjection.ReservationPoolKey(
            BrewSessionUsageProjection.UsageReservationPoolScope.CanonicalPool,
            canonicalHopId,
            "g"
        );
        var choiceCmd = cmdBase with { ExplicitAffectedPlanChoices = [new(hopPool, planAId)] };
        var previewA = await repo.RecordIngredientUsageAsync(ownerId, choiceCmd);
        Assert.True(previewA.IsSuccess, $"previewA failed: {previewA.Error}");
        Assert.NotNull(previewA.Value!.ReservationImpactPreview);
        var groupedA = Assert.Single(previewA.Value.AffectedPlans);
        Assert.Equal(planAId, groupedA.BrewPlanId);
        Assert.Equal(30m, groupedA.CurrentReservedAmount);
        Assert.Equal(25m, groupedA.ProposedReductionAmount);
        Assert.Equal(25m, groupedA.ResultingDeficitAmount);

        // 3. Legacy TargetAffectedPlanId resolves the single ambiguous scope to Plan A
        var legacyA = await repo.RecordIngredientUsageAsync(
            ownerId,
            cmdBase with
            {
                TargetAffectedPlanId = planAId,
            }
        );
        Assert.True(legacyA.IsSuccess, $"legacyA failed: {legacyA.Error}");
        Assert.Equal(planAId, Assert.Single(legacyA.Value!.AffectedPlans).BrewPlanId);

        // Legacy TargetAffectedPlanId pointing to non-candidate plan fails closed with InvalidRequest
        var badLegacy = await repo.RecordIngredientUsageAsync(
            ownerId,
            cmdBase with
            {
                TargetAffectedPlanId = Guid.NewGuid(),
            }
        );
        Assert.False(badLegacy.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, badLegacy.Error!.Kind);
        AssertZeroWrites(session, expectedSessionVersion: 1L, expectedPkgAmount: 50m);

        // Commit with Plan A choice + trusted proof
        var pA = previewA.Value.ReservationImpactPreview!;
        confirmCtx.Current = new BrewSessionUsageConfirmation(
            ownerId,
            "RecordBrewIngredientUsage",
            "tie-1",
            sessionId,
            pA.PreviewHash,
            pA.IssuedAtUtc,
            pA.ExpiresAtUtc,
            baseNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x55, 32).ToArray()
        );
        var committed = await repo.RecordIngredientUsageAsync(
            ownerId,
            choiceCmd with
            {
                ConfirmedPreviewHash = pA.PreviewHash,
            }
        );
        Assert.True(committed.IsSuccess, $"committed failed: {committed.Error}");
        Assert.Equal(
            0m,
            session.Reservations.Single(r => r.PlanIngredientId == lineA1).ReservedAmount
        );
        Assert.Equal(
            5m,
            session.Reservations.Single(r => r.PlanIngredientId == lineA2).ReservedAmount
        );
        Assert.Equal(
            20m,
            session.Reservations.Single(r => r.PlanIngredientId == lineB1).ReservedAmount
        );
        Assert.Equal(2, session.PlanImpacts.Count);
    }

    [Fact]
    public async Task Record_impact_rejects_untrusted_wrong_binding_changed_impacts_removed_demand_and_post_flush_expiry()
    {
        var (session, futurePlanId, _, _, futureLineId) = Create100gDecisionSession();
        var confirmCtx = new TestUsageConfirmationContext();
        var clock = new MutableTimeProvider(baseNow);
        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRecordImpactRepo(session, db, confirmCtx, clock);

        var cmd = CreateRecordCmd(
            "gate-1",
            expectedSessionVersion: 1L,
            stockMode: "Tracked",
            inventoryItemId: package1Id,
            originalName: null,
            amount: 30m
        ) with
        {
            PlanIngredientId = planIngId,
            ConfirmCrossPlanReservationImpact = true,
        };

        var pRes = await repo.RecordIngredientUsageAsync(ownerId, cmd);
        Assert.True(pRes.IsSuccess);
        var preview = pRes.Value!.ReservationImpactPreview!;
        var cmdWithHash = cmd with { ConfirmedPreviewHash = preview.PreviewHash };

        // 1. Missing confirmation context => PermissionDenied
        var noCtx = await repo.RecordIngredientUsageAsync(ownerId, cmdWithHash);
        Assert.False(noCtx.IsSuccess);
        Assert.Equal(CommandFailureKind.PermissionDenied, noCtx.Error!.Kind);

        // 2. Wrong actor => PermissionDenied
        confirmCtx.Current = new BrewSessionUsageConfirmation(
            otherOwnerId,
            "RecordBrewIngredientUsage",
            "gate-1",
            sessionId,
            preview.PreviewHash,
            preview.IssuedAtUtc,
            preview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x11, 32).ToArray()
        );
        var wrongActor = await repo.RecordIngredientUsageAsync(ownerId, cmdWithHash);
        Assert.False(wrongActor.IsSuccess);
        Assert.Equal(CommandFailureKind.PermissionDenied, wrongActor.Error!.Kind);

        // 3. Untrusted source message (wrong session / Assistant role) => PermissionDenied
        var badMsgId = Guid.NewGuid();
        session.Messages.Add(
            new ConversationMessageRow
            {
                Id = badMsgId,
                UserId = ownerId,
                BrewSessionId = Guid.NewGuid(),
                Role = "User",
                Kind = "Text",
                Text = "Wrong session",
                CreatedAt = baseNow,
            }
        );
        confirmCtx.Current = confirmCtx.Current with
        {
            UserId = ownerId,
            SourceMessageId = badMsgId,
            CallbackDigest = null,
        };
        var wrongMsg = await repo.RecordIngredientUsageAsync(ownerId, cmdWithHash);
        Assert.False(wrongMsg.IsSuccess);
        Assert.Equal(CommandFailureKind.PermissionDenied, wrongMsg.Error!.Kind);

        session.Messages.Single(m => m.Id == badMsgId).BrewSessionId = null;
        var unbound = await repo.RecordIngredientUsageAsync(ownerId, cmdWithHash);
        Assert.False(unbound.IsSuccess);
        Assert.Equal(CommandFailureKind.PermissionDenied, unbound.Error!.Kind);
        AssertZeroWrites(session, expectedSessionVersion: 1L, expectedPkgAmount: 100m);

        // 4. Wrong idempotency key binding => Conflict
        confirmCtx.Current = new BrewSessionUsageConfirmation(
            ownerId,
            "RecordBrewIngredientUsage",
            "wrong-key",
            sessionId,
            preview.PreviewHash,
            preview.IssuedAtUtc,
            preview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x11, 32).ToArray()
        );
        var wrongKey = await repo.RecordIngredientUsageAsync(ownerId, cmdWithHash);
        Assert.False(wrongKey.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, wrongKey.Error!.Kind);

        // 5. Expired (now == expiresAtUtc, exclusive) => Conflict
        confirmCtx.Current = confirmCtx.Current with
        {
            IdempotencyKey = "gate-1",
        };
        clock.Now = preview.ExpiresAtUtc;
        var expired = await repo.RecordIngredientUsageAsync(ownerId, cmdWithHash);
        Assert.False(expired.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, expired.Error!.Kind);
        clock.Now = baseNow;

        var changedAmount = await repo.RecordIngredientUsageAsync(
            ownerId,
            cmdWithHash with
            {
                Amount = 31m,
            }
        );
        Assert.True(changedAmount.IsSuccess);
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            changedAmount.Value!.Status
        );
        Assert.Equal(11m, Assert.Single(changedAmount.Value.AffectedPlans).ProposedReductionAmount);
        Assert.NotEqual(
            preview.PreviewHash,
            changedAmount.Value.ReservationImpactPreview!.PreviewHash
        );
        var future = session.Reservations.Single(r => r.PlanIngredientId == futureLineId);
        future.ConcurrencyVersion++;
        var changedVersion = await repo.RecordIngredientUsageAsync(ownerId, cmdWithHash);
        Assert.True(changedVersion.IsSuccess);
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            changedVersion.Value!.Status
        );
        Assert.NotEqual(
            preview.PreviewHash,
            changedVersion.Value.ReservationImpactPreview!.PreviewHash
        );
        future.ConcurrencyVersion--;
        AssertZeroWrites(session, expectedSessionVersion: 1L, expectedPkgAmount: 100m);

        // 6. Changed plan schedule => returns refreshed preview (new hash) with zero writes
        session.Plans.Single(p => p.Id == futurePlanId).ScheduledAt = baseNow.AddDays(20);
        var changed = await repo.RecordIngredientUsageAsync(ownerId, cmdWithHash);
        Assert.True(changed.IsSuccess, $"changed failed: {changed.Error}");
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            changed.Value!.Status
        );
        Assert.NotNull(changed.Value.ReservationImpactPreview);
        Assert.NotEqual(preview.PreviewHash, changed.Value.ReservationImpactPreview!.PreviewHash);
        AssertZeroWrites(session, expectedSessionVersion: 1L, expectedPkgAmount: 100m);

        // 7. Removed demand (no cuts left) with stale ConfirmedPreviewHash => Conflict
        session.Reservations.Single(r => r.PlanIngredientId == futureLineId).Status = "Released";
        session.Reservations.Single(r => r.PlanIngredientId == futureLineId).ReservedAmount = 0m;
        var removedDemand = await repo.RecordIngredientUsageAsync(ownerId, cmdWithHash);
        Assert.False(removedDemand.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, removedDemand.Error!.Kind);
        AssertZeroWrites(session, expectedSessionVersion: 1L, expectedPkgAmount: 100m);

        // 8. Post-flush expiry (clock jumps past expiresAtUtc during recalculation before CommitAsync) => Conflict, CommitCount==0
        var (sessionExp, _, _, _, _) = Create100gDecisionSession();
        var confirmCtxExp = new TestUsageConfirmationContext();
        var clockExp = new MutableTimeProvider(baseNow);
        using var dbExp = CreateDummyDbContext(baseNow);
        var expiryRecalc = new ClockAdvancingAutoRecalculator(clockExp, baseNow.AddMinutes(31));
        var repoExp = CreateRecordImpactRepo(
            sessionExp,
            dbExp,
            confirmCtxExp,
            clockExp,
            recalcOverride: expiryRecalc
        );
        var pExp = (await repoExp.RecordIngredientUsageAsync(ownerId, cmd))
            .Value!
            .ReservationImpactPreview!;
        confirmCtxExp.Current = new BrewSessionUsageConfirmation(
            ownerId,
            "RecordBrewIngredientUsage",
            "gate-1",
            sessionId,
            pExp.PreviewHash,
            pExp.IssuedAtUtc,
            pExp.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x99, 32).ToArray()
        );
        var postFlushExpired = await repoExp.RecordIngredientUsageAsync(
            ownerId,
            cmd with
            {
                ConfirmedPreviewHash = pExp.PreviewHash,
            }
        );
        Assert.False(postFlushExpired.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, postFlushExpired.Error!.Kind);
        Assert.Equal(0, sessionExp.CommitCount);
        Assert.True(sessionExp.FlushCount >= 1);
    }

    [Fact]
    public async Task Record_impact_aborts_before_provider_commit_when_clock_expires_during_implicit_final_flush()
    {
        var (session, _, _, _, _) = Create100gDecisionSession();
        var confirmCtx = new TestUsageConfirmationContext();
        var clock = new MutableTimeProvider(baseNow);
        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRecordImpactRepo(session, db, confirmCtx, clock);
        var cmd = CreateRecordCmd(
            "rec-ef-final-flush-exp",
            1L,
            "Tracked",
            package1Id,
            amount: 70m,
            alphaAcid: 12m,
            occurredAt: boilStart
        ) with
        {
            ConfirmCrossPlanReservationImpact = true,
            ConfirmSiblingReservationImpact = true,
        };

        var preview = (await repo.RecordIngredientUsageAsync(ownerId, cmd))
            .Value!
            .ReservationImpactPreview!;

        // RecordIngredientUsageAsync performs 2 explicit SaveChangesAsync flushes (+1 recalc flush) before
        // EfUnitOfWork.TryCommitBeforeAsync performs the final implicit flush. Expire on that final flush!
        var flushesBeforeCommit = 0;
        var probeSession = Create100gDecisionSession().Session;
        var probeCtx = new TestUsageConfirmationContext();
        var probeClock = new MutableTimeProvider(baseNow);
        using var probeDb = CreateDummyDbContext(baseNow);
        var probeRepo = CreateRecordImpactRepo(probeSession, probeDb, probeCtx, probeClock);
        var probePreview = (await probeRepo.RecordIngredientUsageAsync(ownerId, cmd))
            .Value!
            .ReservationImpactPreview!;
        probeCtx.Current = new BrewSessionUsageConfirmation(
            ownerId,
            "RecordBrewIngredientUsage",
            "rec-ef-final-flush-exp",
            sessionId,
            probePreview.PreviewHash,
            probePreview.IssuedAtUtc,
            probePreview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x51, 32).ToArray()
        );
        var probeRes = await probeRepo.RecordIngredientUsageAsync(
            ownerId,
            cmd with
            {
                ConfirmedPreviewHash = probePreview.PreviewHash,
            }
        );
        Assert.True(probeRes.IsSuccess);
        flushesBeforeCommit = probeSession.FlushCount;

        // Now expire ONLY on the exact final implicit flush (flushesBeforeCommit) of a fresh confirmed run.
        session.OnFlush = count =>
        {
            if (count == flushesBeforeCommit)
            {
                clock.Now = preview.ExpiresAtUtc;
            }
        };
        confirmCtx.Current = new BrewSessionUsageConfirmation(
            ownerId,
            "RecordBrewIngredientUsage",
            "rec-ef-final-flush-exp",
            sessionId,
            preview.PreviewHash,
            preview.IssuedAtUtc,
            preview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x51, 32).ToArray()
        );

        var expired = await repo.RecordIngredientUsageAsync(
            ownerId,
            cmd with
            {
                ConfirmedPreviewHash = preview.PreviewHash,
            }
        );

        Assert.False(expired.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, expired.Error!.Kind);
        Assert.Equal("ConfirmedPreviewHash", expired.Error.Field);
        Assert.Equal(flushesBeforeCommit, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
    }

    private static BrewSessionUsageWriteRepository CreateRecordImpactRepo(
        UsageAutoRecalcTestSession session,
        BrewBotDbContext db,
        IBrewSessionUsageConfirmationContext confirmationContext,
        TimeProvider timeProvider,
        IBrewActualResultAutoRecalculator? recalcOverride = null
    )
    {
        var uow = new EfUnitOfWork(session, timeProvider);
        session.TrackedContext = db;
        var writer = new BrewActualResultWriter(
            uow,
            new BrewActualResultCalculator(
                new BrewMeasurementCorrectionService(
                    new MeasurementCorrectionCalculator(),
                    new UnitConversionCalculator()
                ),
                new MeasurementCorrectionCalculator(),
                new BrewRecipeAndBatchCalculator()
            )
        );
        var recalc = recalcOverride ?? new BrewActualResultAutoRecalculator(uow, db, writer);
        return new BrewSessionUsageWriteRepository(
            uow,
            db,
            recalc,
            timeProvider,
            confirmationContext
        );
    }

    private static void AssertZeroWrites(
        UsageAutoRecalcTestSession session,
        long expectedSessionVersion,
        decimal expectedPkgAmount
    )
    {
        Assert.Equal(expectedSessionVersion, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(
            expectedPkgAmount,
            session.Packages.Single(p => p.Id == package1Id).CurrentAmount
        );
        Assert.Empty(session.Operations);
        Assert.Empty(session.Audits);
        Assert.Empty(session.Usages);
        Assert.Empty(session.UsageRevisions);
        Assert.Empty(session.Transactions);
        Assert.Empty(session.Allocations);
        Assert.Empty(session.ReservationEvents);
        Assert.Empty(session.PlanImpacts);
        Assert.Empty(session.Calculations);
        Assert.Equal(0, session.CommitCount);
    }

    [Fact]
    public async Task Record_sibling_donor_100g_25_15_requires_choice_commits_15_15_or_25_5_and_guards_replay_and_legacy()
    {
        var sibALineId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var sibBLineId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var pool = new BrewSessionUsageProjection.ReservationPoolKey(
            BrewSessionUsageProjection.UsageReservationPoolScope.CanonicalPool,
            canonicalHopId,
            "g"
        );

        (
            UsageAutoRecalcTestSession Session,
            InventoryReservationRow SibA,
            InventoryReservationRow SibB,
            InventoryReservationRow Fut
        ) CreateTwoSiblingSession()
        {
            var (s, _, _, line2Id, futureLineId) = Create100gDecisionSession();
            // Replace single 40g sibling with two siblings: 25g (sibALineId) and 15g (sibBLineId)
            var sib1 = s.Reservations.Single(r => r.PlanIngredientId == line2Id);
            var fut = s.Reservations.Single(r => r.PlanIngredientId == futureLineId);
            sib1.PlanIngredientId = sibALineId;
            sib1.RequiredAmount = 25m;
            sib1.ReservedAmount = 25m;
            var sib2 = new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = sibBLineId,
                CanonicalIngredientId = canonicalHopId,
                RequiredAmount = 15m,
                FulfilledAmount = 0m,
                ReservedAmount = 15m,
                RequiredUnit = "g",
                Status = "Active",
                ConcurrencyVersion = 1L,
                UpdatedAt = baseNow,
            };
            s.Reservations.Add(sib2);
            return (s, sib1, sib2, fut);
        }

        // Branch A: choose sibA (25g) -> 15g / 15g
        {
            var (session, sibA, sibB, fut) = CreateTwoSiblingSession();
            var confirmCtx = new TestUsageConfirmationContext();
            var clock = new MutableTimeProvider(baseNow);
            using var db = CreateDummyDbContext(baseNow);
            var repo = CreateRecordImpactRepo(session, db, confirmCtx, clock);

            // Even with both category flags true, 70g asks for sibling donor choice with zero writes
            var baseCmd = new PreparedRecordBrewIngredientUsage(
                "rec-sib-a",
                validHash,
                sessionId,
                1L,
                "Tracked",
                package1Id,
                null,
                null,
                null,
                planIngId,
                70m,
                "g",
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
                null,
                null,
                null,
                ConfirmCrossPlanReservationImpact: true,
                TargetAffectedPlanId: null,
                ConfirmTerminalSessionMutation: false,
                OutsidePlan: false,
                ConfirmSiblingReservationImpact: true
            );
            var ask = await repo.RecordIngredientUsageAsync(ownerId, baseCmd);
            Assert.True(ask.IsSuccess, $"ask failed: {ask.Error}");
            Assert.Equal(
                BrewIngredientUsageOperationStatus.ConfirmationRequired,
                ask.Value!.Status
            );
            Assert.True(ask.Value.RequiresTargetPlanClarification);
            Assert.Null(ask.Value.ReservationImpactPreview);
            var clar = ask.Value.TargetPlanClarification!;
            Assert.True(clar.IsSiblingPool);
            Assert.Equal(10m, clar.RemainingShortageAmount);
            Assert.Empty(clar.CandidatePlanIds);
            Assert.Equal(2, clar.CandidateSiblingLines.Count);
            AssertZeroWrites(session, 1L, 100m);

            // Feeding sibling line ID via legacy TargetAffectedPlanId is rejected
            var badLegacy = await repo.RecordIngredientUsageAsync(
                ownerId,
                baseCmd with
                {
                    TargetAffectedPlanId = sibALineId,
                }
            );
            Assert.False(badLegacy.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidRequest, badLegacy.Error!.Kind);
            Assert.Equal("TargetAffectedPlanId", badLegacy.Error.Field);
            AssertZeroWrites(session, 1L, 100m);

            // Provide sibling choice A -> preview with exact lines
            var cmdA = baseCmd with
            {
                ExplicitSiblingLineChoices = [new(pool, sibALineId)],
            };
            var prevRes = await repo.RecordIngredientUsageAsync(ownerId, cmdA);
            Assert.True(prevRes.IsSuccess, $"previewA failed: {prevRes.Error}");
            Assert.Equal(
                BrewIngredientUsageOperationStatus.ConfirmationRequired,
                prevRes.Value!.Status
            );
            Assert.False(prevRes.Value.RequiresTargetPlanClarification);
            var previewA = prevRes.Value.ReservationImpactPreview!;
            Assert.Single(previewA.ResolvedSiblingChoices, c => c.PlanIngredientId == sibALineId);
            Assert.Contains(
                previewA.Changes,
                c =>
                    c.PlanIngredientId == sibALineId
                    && c.Kind
                        == BrewSessionUsageProjection.UsageReservationChangeKind.SiblingReduction
                    && c.ProposedReductionAmount == 10m
                    && c.NewReservedAmount == 15m
            );
            AssertZeroWrites(session, 1L, 100m);

            // Confirm and commit -> sibA=15, sibB=15, fut=0
            confirmCtx.Current = new BrewSessionUsageConfirmation(
                ownerId,
                "RecordBrewIngredientUsage",
                "rec-sib-a",
                sessionId,
                previewA.PreviewHash,
                previewA.IssuedAtUtc,
                previewA.ExpiresAtUtc,
                baseNow,
                null,
                Enumerable.Repeat((byte)0x71, 32).ToArray()
            );
            var committed = await repo.RecordIngredientUsageAsync(
                ownerId,
                cmdA with
                {
                    ConfirmedPreviewHash = previewA.PreviewHash,
                }
            );
            Assert.True(committed.IsSuccess, $"commitA failed: {committed.Error}");
            Assert.Equal(BrewIngredientUsageOperationStatus.Committed, committed.Value!.Status);
            Assert.Equal(15m, sibA.ReservedAmount);
            Assert.Equal(15m, sibB.ReservedAmount);
            Assert.Equal(0m, fut.ReservedAmount);

            // Replay with identical key and identical donor succeeds (even without confirmation context)
            confirmCtx.Current = null;
            var replaySame = await repo.RecordIngredientUsageAsync(ownerId, cmdA);
            Assert.True(replaySame.IsSuccess, $"replaySame failed: {replaySame.Error}");
            Assert.True(replaySame.Value!.WasReplayed);
            Assert.Equal(committed.Value.OperationId, replaySame.Value.OperationId);

            // Replay with identical key but changed donor (different request hash) fails with Conflict("IdempotencyKey")
            var replayChangedDonor = await repo.RecordIngredientUsageAsync(
                ownerId,
                cmdA with
                {
                    RequestHash = new string('c', 64),
                    ExplicitSiblingLineChoices = [new(pool, sibBLineId)],
                }
            );
            Assert.False(replayChangedDonor.IsSuccess);
            Assert.Equal(CommandFailureKind.Conflict, replayChangedDonor.Error!.Kind);
            Assert.Equal("IdempotencyKey", replayChangedDonor.Error.Field);
        }

        // Branch B: choose sibB (15g) -> 25g / 5g; also verify stale proposal refreshes without mutation
        {
            var (session, sibA, sibB, fut) = CreateTwoSiblingSession();
            var confirmCtx = new TestUsageConfirmationContext();
            var clock = new MutableTimeProvider(baseNow);
            using var db = CreateDummyDbContext(baseNow);
            var repo = CreateRecordImpactRepo(session, db, confirmCtx, clock);

            var cmdB = new PreparedRecordBrewIngredientUsage(
                "rec-sib-b",
                validHash,
                sessionId,
                1L,
                "Tracked",
                package1Id,
                null,
                null,
                null,
                planIngId,
                70m,
                "g",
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
                null,
                null,
                null,
                ConfirmCrossPlanReservationImpact: true,
                TargetAffectedPlanId: null,
                ConfirmTerminalSessionMutation: false,
                OutsidePlan: false,
                ConfirmSiblingReservationImpact: true,
                ExplicitSiblingLineChoices: [new(pool, sibBLineId)]
            );
            var previewB = (await repo.RecordIngredientUsageAsync(ownerId, cmdB))
                .Value!
                .ReservationImpactPreview!;

            // Mutate sibling reservation after preview -> stale hash returns refreshed preview, zero writes
            sibB.ConcurrencyVersion = 2L;
            confirmCtx.Current = new BrewSessionUsageConfirmation(
                ownerId,
                "RecordBrewIngredientUsage",
                "rec-sib-b",
                sessionId,
                previewB.PreviewHash,
                previewB.IssuedAtUtc,
                previewB.ExpiresAtUtc,
                baseNow,
                null,
                Enumerable.Repeat((byte)0x72, 32).ToArray()
            );
            var staleRes = await repo.RecordIngredientUsageAsync(
                ownerId,
                cmdB with
                {
                    ConfirmedPreviewHash = previewB.PreviewHash,
                }
            );
            Assert.True(staleRes.IsSuccess, $"staleRes failed: {staleRes.Error}");
            Assert.Equal(
                BrewIngredientUsageOperationStatus.ConfirmationRequired,
                staleRes.Value!.Status
            );
            var refreshedB = staleRes.Value.ReservationImpactPreview!;
            Assert.NotEqual(previewB.PreviewHash, refreshedB.PreviewHash);
            AssertZeroWrites(session, 1L, 100m);

            // Confirm refreshed preview -> commits 25g / 5g
            confirmCtx.Current = new BrewSessionUsageConfirmation(
                ownerId,
                "RecordBrewIngredientUsage",
                "rec-sib-b",
                sessionId,
                refreshedB.PreviewHash,
                refreshedB.IssuedAtUtc,
                refreshedB.ExpiresAtUtc,
                baseNow,
                null,
                Enumerable.Repeat((byte)0x72, 32).ToArray()
            );
            var committed = await repo.RecordIngredientUsageAsync(
                ownerId,
                cmdB with
                {
                    ConfirmedPreviewHash = refreshedB.PreviewHash,
                }
            );
            Assert.True(committed.IsSuccess, $"commitB failed: {committed.Error}");
            Assert.Equal(25m, sibA.ReservedAmount);
            Assert.Equal(5m, sibB.ReservedAmount);
            Assert.Equal(0m, fut.ReservedAmount);

            // AssumedAvailable rejects ExplicitSiblingLineChoices
            session.StockPolicies.Add(
                new IngredientStockPolicyRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    CanonicalIngredientId = canonicalHopId,
                    Mode = "AssumedAvailable",
                }
            );
            var assumedBad = await repo.RecordIngredientUsageAsync(
                ownerId,
                new PreparedRecordBrewIngredientUsage(
                    "rec-sib-assumed",
                    validHash,
                    sessionId,
                    2L,
                    "AssumedAvailable",
                    null,
                    null,
                    canonicalHopId,
                    "Water",
                    null,
                    10m,
                    "ml",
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
                    null,
                    null,
                    null,
                    false,
                    null,
                    false,
                    ExplicitSiblingLineChoices: [new(pool, sibALineId)]
                )
            );
            Assert.False(assumedBad.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidRequest, assumedBad.Error!.Kind);
            Assert.Equal("ExplicitSiblingLineChoices", assumedBad.Error.Field);
        }
    }

    private sealed class TestUsageConfirmationContext : IBrewSessionUsageConfirmationContext
    {
        public BrewSessionUsageConfirmation? Current { get; set; }
    }

    private sealed class MutableTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = initialUtc;

        public override DateTimeOffset GetUtcNow() => this.Now;
    }

    private sealed class ClockAdvancingAutoRecalculator(
        MutableTimeProvider clock,
        DateTimeOffset advanceToUtc
    ) : IBrewActualResultAutoRecalculator
    {
        public Task<
            CommandResult<BrewActualResultAutoRecalculationResult>
        > ApplyAfterDomainFlushAsync(
            BrewSessionRow session,
            BrewActualResultWriteContext context,
            CancellationToken cancellationToken = default
        )
        {
            clock.Now = advanceToUtc;
            return Task.FromResult(
                CommandResult<BrewActualResultAutoRecalculationResult>.Success(
                    new BrewActualResultAutoRecalculationResult(null)
                )
            );
        }
    }
}
