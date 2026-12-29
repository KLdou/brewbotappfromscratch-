using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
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
    public async Task Correction_swap_of_associated_usage_debits_only_replacement_and_replays()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        var replacement = session.Packages.Single(p => p.Id == package2Id);
        var pkg = session.Packages.Single(p => p.Id == package1Id);
        pkg.CurrentAmount = 5m; // only 5g left on package -> restoring reservation capped by supply!
        pkg.ConcurrencyVersion = 2L;
        var ownRes = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = planIngId,
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 20m,
            FulfilledAmount = 0m,
            ReservedAmount = 5m,
            RequiredUnit = "g",
            Status = "Active",
            ConcurrencyVersion = 1L,
            UpdatedAt = baseNow,
        };
        session.Reservations.Add(ownRes);
        var standaloneTxId = Guid.NewGuid();
        session.Transactions.Add(
            new InventoryTransactionRow
            {
                Id = standaloneTxId,
                UserId = ownerId,
                InventoryItemId = package1Id,
                OperationId = Guid.NewGuid(),
                LineNumber = 0,
                Kind = "ManualAdjustment",
                AmountDelta = -20m,
                CreatedAt = baseNow.AddMinutes(-5),
            }
        );

        var clock = new MutableTimeProvider(baseNow);
        var ctx = new TestUsageConfirmationContext();
        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRecordImpactRepo(session, db, ctx, clock);

        var assoc = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "assoc-20",
                validHash,
                sessionId,
                1L,
                standaloneTxId,
                20m,
                planIngId,
                null,
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: false,
                OutsidePlan: false
            )
        );
        Assert.True(assoc.IsSuccess, $"assoc failed: {assoc.Error}");
        var assocUsageId = assoc.Value!.Usage!.UsageId;
        Assert.Equal(20m, ownRes.FulfilledAmount);
        Assert.Equal(0m, ownRes.ReservedAmount);
        Assert.Equal("Fulfilled", ownRes.Status);
        Assert.Equal(2L, pkg.ConcurrencyVersion);

        var cmd = CreateCorrectCmd(
            "assoc-swap",
            assocUsageId,
            2L,
            replacementPackageId: package2Id
        );
        var result = await repo.CorrectIngredientUsageAsync(ownerId, cmd);
        Assert.True(result.IsSuccess, result.Error?.ToString());
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, result.Value!.Status);
        Assert.Equal(assocUsageId, result.Value.VoidedUsageId);
        Assert.Equal(-20m, result.Value.StockDeltaAmount);
        Assert.Equal(180m, replacement.CurrentAmount);
        Assert.Equal(5m, pkg.CurrentAmount);
        Assert.Equal(2L, pkg.ConcurrencyVersion);
        Assert.Equal(20m, ownRes.FulfilledAmount);
        var op = result.Value.OperationId;
        Assert.Equal(
            package2Id,
            Assert.Single(session.Transactions, t => t.OperationId == op).InventoryItemId
        );
        var reversal = Assert.Single(
            session.Allocations,
            a => a.OperationId == op && a.Kind == "ReverseAssociation"
        );
        Assert.Equal(-20m, reversal.ConsumedDelta);
        Assert.Equal(standaloneTxId, reversal.TransactionId);
        Assert.Equal(
            Assert.Single(session.Allocations, a => a.Kind == "Associate").Id,
            reversal.ReversesId
        );
        var replay = await repo.CorrectIngredientUsageAsync(ownerId, cmd);
        Assert.True(replay.IsSuccess, replay.Error?.ToString());
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(result.Value.Usage, replay.Value.Usage);
        Assert.Equal(result.Value.VoidedUsageId, replay.Value.VoidedUsageId);
        Assert.Equal(result.Value.StockDeltaAmount, replay.Value.StockDeltaAmount);
        Assert.Equal(180m, replacement.CurrentAmount);
    }

    [Fact]
    public async Task Correction_assumed_decrease_replays_without_touching_inventory()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);
        session.StockPolicies.Add(
            new IngredientStockPolicyRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                CanonicalIngredientId = canonicalHopId,
                Mode = "AssumedAvailable",
            }
        );
        var record = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "assumed-init",
                1L,
                "AssumedAvailable",
                null,
                canonicalHopId,
                "Cascade Assumed",
                amount: 30m,
                alphaAcid: 12m,
                occurredAt: boilStart
            )
        );
        Assert.True(record.IsSuccess, record.Error?.ToString());
        var before = session
            .Packages.Select(p => (p.Id, p.CurrentAmount, p.ConcurrencyVersion))
            .ToArray();
        var cmd = CreateCorrectCmd(
            "assumed-down",
            record.Value!.Usage!.UsageId,
            2L,
            newAmount: 10m
        );
        var result = await repo.CorrectIngredientUsageAsync(ownerId, cmd);
        Assert.True(result.IsSuccess, result.Error?.ToString());
        Assert.Equal(10m, result.Value!.Usage!.Amount);
        var replay = await repo.CorrectIngredientUsageAsync(ownerId, cmd);
        Assert.True(replay.IsSuccess);
        Assert.Equal(result.Value.OperationId, replay.Value!.OperationId);
        Assert.Equal(10m, replay.Value.Usage!.Amount);
        Assert.Equal(3L, session.Sessions.Single().ConcurrencyVersion);
        Assert.Equal(
            before,
            session.Packages.Select(p => (p.Id, p.CurrentAmount, p.ConcurrencyVersion))
        );
        Assert.Empty(session.Allocations);
        Assert.Empty(session.Transactions);
    }

    [Fact]
    public async Task Correction_swap_same_pool_avoids_false_cut_while_pinned_and_distinct_pools_require_confirmation()
    {
        // --- Subcase A: Same canonical pool, A=0, B=80, own fulfilled=20, future pooled=80 ---
        // Swap 20 A -> B => A=20, B=60, total pool still 80, own still fulfilled 20, zero cuts, no confirmation!
        var (sessionA, futurePlanA, _, futureLineA) = CreateSwapPoolSession(
            package1Amount: 20m,
            package2Amount: 80m,
            package2CanonicalId: canonicalHopId,
            futurePinToPackage2: false
        );
        var clockA = new MutableTimeProvider(baseNow);
        var ctxA = new TestUsageConfirmationContext();
        using var dbA = CreateDummyDbContext(baseNow);
        var repoA = CreateRecordImpactRepo(sessionA, dbA, ctxA, clockA);

        var recA = await repoA.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "sw-same-init",
                1L,
                "Tracked",
                package1Id,
                amount: 20m,
                alphaAcid: 12m,
                occurredAt: boilStart
            )
        );
        Assert.True(recA.IsSuccess, $"recA failed: {recA.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, recA.Value!.Status);
        var usageAId = recA.Value.Usage!.UsageId;
        Assert.Equal(0m, sessionA.Packages.Single(p => p.Id == package1Id).CurrentAmount);
        Assert.Equal(80m, sessionA.Packages.Single(p => p.Id == package2Id).CurrentAmount);
        Assert.Equal(
            20m,
            sessionA.Reservations.Single(r => r.PlanIngredientId == planIngId).FulfilledAmount
        );
        Assert.Equal(
            80m,
            sessionA.Reservations.Single(r => r.PlanIngredientId == futureLineA).ReservedAmount
        );

        var swapA = await repoA.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd(
                "sw-same-swap",
                usageAId,
                2L,
                newAmount: 20m,
                replacementPackageId: package2Id
            )
        );
        Assert.True(swapA.IsSuccess, $"swapA failed: {swapA.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, swapA.Value!.Status);
        Assert.Equal(20m, sessionA.Packages.Single(p => p.Id == package1Id).CurrentAmount);
        Assert.Equal(60m, sessionA.Packages.Single(p => p.Id == package2Id).CurrentAmount);
        Assert.Equal(
            20m,
            sessionA.Reservations.Single(r => r.PlanIngredientId == planIngId).FulfilledAmount
        );
        Assert.Equal(
            80m,
            sessionA.Reservations.Single(r => r.PlanIngredientId == futureLineA).ReservedAmount
        );
        Assert.Empty(sessionA.PlanImpacts);
        Assert.Empty(swapA.Value.AffectedPlans);
        // No spurious own reversal/re-fulfillment events on same-line swap at unchanged amount
        Assert.DoesNotContain(
            sessionA.ReservationEvents,
            e => e.OperationId == swapA.Value.OperationId
        );

        // --- Subcase B: Future reservation pinned to B=80 => swap 20 A -> B requires 20 cut on future ---
        var (sessionB, futurePlanB, _, futureLineB) = CreateSwapPoolSession(
            package1Amount: 20m,
            package2Amount: 80m,
            package2CanonicalId: canonicalHopId,
            futurePinToPackage2: true
        );
        var clockB = new MutableTimeProvider(baseNow);
        var ctxB = new TestUsageConfirmationContext();
        using var dbB = CreateDummyDbContext(baseNow);
        var repoB = CreateRecordImpactRepo(sessionB, dbB, ctxB, clockB);

        var recB = await repoB.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "sw-pin-init",
                1L,
                "Tracked",
                package1Id,
                amount: 20m,
                alphaAcid: 12m,
                occurredAt: boilStart
            )
        );
        Assert.True(recB.IsSuccess);
        var usageBId = recB.Value!.Usage!.UsageId;

        var swapBCmd = CreateCorrectCmd(
            "sw-pin-swap",
            usageBId,
            2L,
            newAmount: 20m,
            replacementPackageId: package2Id
        );
        var swapBPreviewRes = await repoB.CorrectIngredientUsageAsync(ownerId, swapBCmd);
        Assert.True(swapBPreviewRes.IsSuccess, $"swapBPreview failed: {swapBPreviewRes.Error}");
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            swapBPreviewRes.Value!.Status
        );
        Assert.True(swapBPreviewRes.Value.RequiresCrossPlanConfirmation);
        Assert.False(swapBPreviewRes.Value.RequiresSiblingConfirmation);
        var previewB = swapBPreviewRes.Value.ReservationImpactPreview!;
        Assert.NotNull(previewB);
        var impB = Assert.Single(swapBPreviewRes.Value.AffectedPlans);
        Assert.Equal(futurePlanB, impB.BrewPlanId);
        Assert.Equal(20m, impB.ProposedReductionAmount);
        Assert.Equal(20m, impB.ResultingDeficitAmount);
        // Zero writes on preview
        Assert.Equal(0m, sessionB.Packages.Single(p => p.Id == package1Id).CurrentAmount);
        Assert.Equal(80m, sessionB.Packages.Single(p => p.Id == package2Id).CurrentAmount);
        Assert.Single(sessionB.Operations);

        // Confirm with trusted callback digest
        ctxB.Current = new BrewSessionUsageConfirmation(
            ownerId,
            "CorrectBrewIngredientUsage",
            "sw-pin-swap",
            sessionId,
            previewB.PreviewHash,
            previewB.IssuedAtUtc,
            previewB.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x33, 32).ToArray()
        );
        var swapBCommit = await repoB.CorrectIngredientUsageAsync(
            ownerId,
            swapBCmd with
            {
                ConfirmCrossPlanReservationImpact = true,
                ConfirmedPreviewHash = previewB.PreviewHash,
            }
        );
        Assert.True(swapBCommit.IsSuccess, $"swapBCommit failed: {swapBCommit.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, swapBCommit.Value!.Status);
        Assert.Equal(20m, sessionB.Packages.Single(p => p.Id == package1Id).CurrentAmount);
        Assert.Equal(60m, sessionB.Packages.Single(p => p.Id == package2Id).CurrentAmount);
        Assert.Equal(
            60m,
            sessionB.Reservations.Single(r => r.PlanIngredientId == futureLineB).ReservedAmount
        );
        var persistedImpB = Assert.Single(sessionB.PlanImpacts);
        Assert.Equal(20m, persistedImpB.ReservedReduction);
        Assert.Equal(20m, persistedImpB.ResultingDeficit);

        // --- Subcase C: Distinct canonical pool on B => old return to A does NOT fund B ---
        var distinctCanonicalId = Guid.Parse("55555555-5555-5555-5555-555555555599");
        var (sessionC, futurePlanC, _, futureLineC) = CreateSwapPoolSession(
            package1Amount: 20m,
            package2Amount: 80m,
            package2CanonicalId: distinctCanonicalId,
            futurePinToPackage2: false
        );
        var clockC = new MutableTimeProvider(baseNow);
        var ctxC = new TestUsageConfirmationContext();
        using var dbC = CreateDummyDbContext(baseNow);
        var repoC = CreateRecordImpactRepo(sessionC, dbC, ctxC, clockC);

        var recC = await repoC.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "sw-dist-init",
                1L,
                "Tracked",
                package1Id,
                amount: 20m,
                alphaAcid: 12m,
                occurredAt: boilStart
            )
        );
        Assert.True(recC.IsSuccess);
        var usageCId = recC.Value!.Usage!.UsageId;

        var swapCPreview = await repoC.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd(
                "sw-dist-swap",
                usageCId,
                2L,
                newAmount: 20m,
                replacementPackageId: package2Id
            )
        );
        Assert.True(swapCPreview.IsSuccess);
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            swapCPreview.Value!.Status
        );
        Assert.True(swapCPreview.Value.RequiresCrossPlanConfirmation);
        var impC = Assert.Single(swapCPreview.Value.AffectedPlans);
        Assert.Equal(futurePlanC, impC.BrewPlanId);
        Assert.Equal(20m, impC.ProposedReductionAmount);
        Assert.Equal(20m, impC.ResultingDeficitAmount);
    }

    [Fact]
    public async Task Correction_handles_pure_associate_mixed_overuse_and_two_additions_void_excess()
    {
        // --- 1. Pure Associate 20 -> 15 -> void: -5 then -15 assoc, zero physical, fulfilled 20->15->0 ---
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        session.Packages.RemoveAll(p => p.Id == package2Id);
        var pkg = session.Packages.Single(p => p.Id == package1Id);
        pkg.CurrentAmount = 5m; // only 5g left on package -> restoring reservation capped by supply!
        pkg.ConcurrencyVersion = 2L;
        var ownRes = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = planIngId,
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 20m,
            FulfilledAmount = 0m,
            ReservedAmount = 5m,
            RequiredUnit = "g",
            Status = "Active",
            ConcurrencyVersion = 1L,
            UpdatedAt = baseNow,
        };
        session.Reservations.Add(ownRes);
        var standaloneTxId = Guid.NewGuid();
        session.Transactions.Add(
            new InventoryTransactionRow
            {
                Id = standaloneTxId,
                UserId = ownerId,
                InventoryItemId = package1Id,
                OperationId = Guid.NewGuid(),
                LineNumber = 0,
                Kind = "ManualAdjustment",
                AmountDelta = -20m,
                CreatedAt = baseNow.AddMinutes(-5),
            }
        );

        var clock = new MutableTimeProvider(baseNow);
        var ctx = new TestUsageConfirmationContext();
        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRecordImpactRepo(session, db, ctx, clock);

        var assoc = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "assoc-20",
                validHash,
                sessionId,
                1L,
                standaloneTxId,
                20m,
                planIngId,
                null,
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: false,
                OutsidePlan: false
            )
        );
        Assert.True(assoc.IsSuccess, $"assoc failed: {assoc.Error}");
        var assocUsageId = assoc.Value!.Usage!.UsageId;
        Assert.Equal(20m, ownRes.FulfilledAmount);
        Assert.Equal(0m, ownRes.ReservedAmount);
        Assert.Equal("Fulfilled", ownRes.Status);
        Assert.Equal(2L, pkg.ConcurrencyVersion);

        // Reduce 20 -> 15: -5 ReverseAssociation, zero physical, package version unchanged, fulfilled 20->15, reserved restores to 5 (supply=5)
        var red15 = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("assoc-red-15", assocUsageId, 2L, newAmount: 15m)
        );
        Assert.True(red15.IsSuccess, $"red15 failed: {red15.Error}");
        Assert.Equal(5m, pkg.CurrentAmount);
        Assert.Equal(2L, pkg.ConcurrencyVersion);
        Assert.Null(red15.Value!.StockDeltaAmount);
        Assert.Null(red15.Value.PackageConcurrencyVersion);
        Assert.Equal(15m, ownRes.FulfilledAmount);
        Assert.Equal(5m, ownRes.ReservedAmount);
        Assert.Equal("Active", ownRes.Status);
        var revAlloc1 = Assert.Single(
            session.Allocations,
            a => a.OperationId == red15.Value.OperationId
        );
        Assert.Equal("ReverseAssociation", revAlloc1.Kind);
        Assert.Equal(-5m, revAlloc1.ConsumedDelta);
        Assert.DoesNotContain(session.Transactions, t => t.OperationId == red15.Value.OperationId);

        // Void remaining 15: -15 ReverseAssociation, zero physical, pkg version unchanged, fulfilled 15->0, reserved STAYS 5 (capped by supply=5!)
        var voidAssoc = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("assoc-void", assocUsageId, 3L, voidUsage: true)
        );
        Assert.True(voidAssoc.IsSuccess, $"voidAssoc failed: {voidAssoc.Error}");
        Assert.Equal(5m, pkg.CurrentAmount);
        Assert.Equal(2L, pkg.ConcurrencyVersion);
        Assert.Null(voidAssoc.Value!.StockDeltaAmount);
        Assert.Equal(0m, ownRes.FulfilledAmount);
        Assert.Equal(5m, ownRes.ReservedAmount);
        Assert.Equal("Active", ownRes.Status);
        var revAlloc2 = Assert.Single(
            session.Allocations,
            a => a.OperationId == voidAssoc.Value.OperationId
        );
        Assert.Equal("ReverseAssociation", revAlloc2.Kind);
        Assert.Equal(-15m, revAlloc2.ConsumedDelta);
        Assert.DoesNotContain(
            session.Transactions,
            t => t.OperationId == voidAssoc.Value.OperationId
        );

        // --- 2. Mixed 20 Associate + 10 StockEffect (total 30) -> 15: return 10 physical first, reverse 5 associate ---
        var sessionMix = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        sessionMix.Packages.RemoveAll(p => p.Id == package2Id);
        var mixPkg = sessionMix.Packages.Single(p => p.Id == package1Id);
        mixPkg.CurrentAmount = 50m;
        mixPkg.ConcurrencyVersion = 1L;
        var mixUsageId = Guid.NewGuid();
        var mixRevId = Guid.NewGuid();
        var mixAssocTxId = Guid.NewGuid();
        var mixStockTxId = Guid.NewGuid();
        var mixAssocAllocId = Guid.NewGuid();
        sessionMix.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = mixUsageId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = planIngId,
                InventoryItemId = package1Id,
                CanonicalIngredientId = canonicalHopId,
                StockMode = "Tracked",
                CurrentRevisionId = mixRevId,
                ConcurrencyVersion = 1L,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
            }
        );
        sessionMix.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = mixRevId,
                UserId = ownerId,
                UsageId = mixUsageId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                OriginalName = "Cascade A",
                CanonicalAtUseId = canonicalHopId,
                Amount = 30m,
                Unit = "g",
                IngredientKind = "Hop",
                AlphaAcidPercent = 12m,
                IsVoid = false,
                CreatedAt = baseNow,
            }
        );
        var mixStockOpId = Guid.NewGuid();
        sessionMix.Transactions.Add(
            new InventoryTransactionRow
            {
                Id = mixStockTxId,
                UserId = ownerId,
                InventoryItemId = package1Id,
                OperationId = mixStockOpId,
                LineNumber = 0,
                Kind = "BrewUsage",
                AmountDelta = -10m,
                Reason = "Brew session usage: Cascade A",
                CreatedAt = baseNow.AddMinutes(-1),
            }
        );
        sessionMix.Allocations.AddRange([
            new UsageLedgerAllocationRow
            {
                Id = mixAssocAllocId,
                UserId = ownerId,
                UsageId = mixUsageId,
                InventoryItemId = package1Id,
                TransactionId = mixAssocTxId,
                OperationId = Guid.NewGuid(),
                LineNumber = 0,
                ConsumedDelta = 20m,
                Kind = "Associate",
                CreatedAt = baseNow.AddMinutes(-2),
            },
            new UsageLedgerAllocationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                UsageId = mixUsageId,
                InventoryItemId = package1Id,
                TransactionId = mixStockTxId,
                OperationId = mixStockOpId,
                LineNumber = 0,
                ConsumedDelta = 10m,
                Kind = "StockEffect",
                CreatedAt = baseNow.AddMinutes(-1),
            },
        ]);
        var mixRes = new InventoryReservationRow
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
        sessionMix.Reservations.Add(mixRes);

        using var dbMix = CreateDummyDbContext(baseNow);
        var repoMix = CreateRecordImpactRepo(
            sessionMix,
            dbMix,
            new TestUsageConfirmationContext(),
            new MutableTimeProvider(baseNow)
        );

        // 30 -> 15: return 10 physical, reverse 5 associate, fulfilled 20 -> 15 (overuse 30->25->15 also verified below)
        var mixRed = await repoMix.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("mix-red", mixUsageId, 1L, newAmount: 15m)
        );
        Assert.True(mixRed.IsSuccess, $"mixRed failed: {mixRed.Error}");
        Assert.Equal(60m, mixPkg.CurrentAmount);
        Assert.Equal(2L, mixRed.Value!.PackageConcurrencyVersion);
        Assert.Equal(10m, mixRed.Value.StockDeltaAmount);
        var mixOpAllocs = sessionMix
            .Allocations.Where(a => a.OperationId == mixRed.Value.OperationId)
            .ToList();
        Assert.Equal(2, mixOpAllocs.Count);
        Assert.Contains(mixOpAllocs, a => a.Kind == "StockEffect" && a.ConsumedDelta == -10m);
        Assert.Contains(
            mixOpAllocs,
            a =>
                a.Kind == "ReverseAssociation"
                && a.ConsumedDelta == -5m
                && a.ReversesId == mixAssocAllocId
        );
        Assert.Equal(15m, mixRes.FulfilledAmount);
        Assert.Equal(5m, mixRes.ReservedAmount);

        // --- 3. Overuse 30 -> 25 -> 15 means 20 -> 20 -> 15 fulfilled ---
        var sessionOv = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        sessionOv.Packages.RemoveAll(p => p.Id == package2Id);
        sessionOv.Packages.Single(p => p.Id == package1Id).CurrentAmount = 100m;
        var ovRes = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = planIngId,
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 20m,
            FulfilledAmount = 0m,
            ReservedAmount = 20m,
            RequiredUnit = "g",
            Status = "Active",
            ConcurrencyVersion = 1L,
            UpdatedAt = baseNow,
        };
        sessionOv.Reservations.Add(ovRes);
        using var dbOv = CreateDummyDbContext(baseNow);
        var repoOv = CreateRecordImpactRepo(
            sessionOv,
            dbOv,
            new TestUsageConfirmationContext(),
            new MutableTimeProvider(baseNow)
        );

        var recOv = await repoOv.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "ov-init",
                1L,
                "Tracked",
                package1Id,
                amount: 30m,
                alphaAcid: 12m,
                occurredAt: boilStart
            )
        );
        Assert.True(recOv.IsSuccess);
        Assert.Equal(20m, ovRes.FulfilledAmount);
        var ovUsageId = recOv.Value!.Usage!.UsageId;

        var ov25 = await repoOv.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("ov-25", ovUsageId, 2L, newAmount: 25m)
        );
        Assert.True(ov25.IsSuccess);
        Assert.Equal(20m, ovRes.FulfilledAmount);
        Assert.Equal(0m, ovRes.ReservedAmount);
        Assert.DoesNotContain(
            sessionOv.ReservationEvents,
            e => e.OperationId == ov25.Value!.OperationId
        );

        var ov15 = await repoOv.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("ov-15", ovUsageId, 3L, newAmount: 15m)
        );
        Assert.True(ov15.IsSuccess);
        Assert.Equal(15m, ovRes.FulfilledAmount);
        Assert.Equal(5m, ovRes.ReservedAmount);
        Assert.Equal("Active", ovRes.Status);

        // --- 4. Two additions (20 + 15 = 35 on req 20), void excess (15) => still 20 fulfilled ---
        var recOv2 = await repoOv.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "ov-add2",
                4L,
                "Tracked",
                package1Id,
                amount: 20m,
                alphaAcid: 12m,
                occurredAt: boilStart
            )
        );
        Assert.True(recOv2.IsSuccess);
        Assert.Equal(20m, ovRes.FulfilledAmount);
        var ovVoid = await repoOv.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("ov-void-excess", ovUsageId, 5L, voidUsage: true)
        );
        Assert.True(ovVoid.IsSuccess);
        Assert.Equal(20m, ovRes.FulfilledAmount);
        Assert.Equal(0m, ovRes.ReservedAmount);
        Assert.Equal("Fulfilled", ovRes.Status);
        Assert.DoesNotContain(
            sessionOv.ReservationEvents,
            e => e.OperationId == ovVoid.Value!.OperationId
        );
    }

    [Fact]
    public async Task Correction_handles_line_reassignment_explicit_null_no_resurrection_and_legacy_rev1_recovery()
    {
        var lineBId = Guid.Parse("99999999-9999-9999-9999-999999999922");
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        session.PlanIngredients.Add(
            new BrewPlanIngredientRow
            {
                Id = lineBId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                OriginalName = "Cascade B",
                CanonicalIngredientId = canonicalHopId,
                StockMode = "Tracked",
                Amount = 20m,
                Unit = "g",
                Position = 2,
                Stage = "Whirlpool",
            }
        );
        var resA = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = planIngId,
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 20m,
            FulfilledAmount = 0m,
            ReservedAmount = 20m,
            RequiredUnit = "g",
            Status = "Active",
            ConcurrencyVersion = 1L,
            UpdatedAt = baseNow,
        };
        var resB = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = lineBId,
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 20m,
            FulfilledAmount = 0m,
            ReservedAmount = 20m,
            RequiredUnit = "g",
            Status = "Active",
            ConcurrencyVersion = 1L,
            UpdatedAt = baseNow,
        };
        session.Reservations.AddRange([resA, resB]);

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRecordImpactRepo(
            session,
            db,
            new TestUsageConfirmationContext(),
            new MutableTimeProvider(baseNow)
        );

        // Record 20g on line A
        var rec = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "ln-init",
                1L,
                "Tracked",
                package1Id,
                amount: 20m,
                alphaAcid: 12m,
                occurredAt: boilStart
            )
        );
        Assert.True(rec.IsSuccess);
        var uId = rec.Value!.Usage!.UsageId;
        Assert.Equal(20m, resA.FulfilledAmount);
        Assert.Equal(0m, resB.FulfilledAmount);

        // 1. Metadata-only A -> B at unchanged quantity reprojects both A and B, updates result/audit/replay!
        var cmdAB = CreateCorrectCmd("ln-ab", uId, 2L) with
        {
            PlanIngredientId = BrewSessionFieldPatch<Guid?>.Of(lineBId),
        };
        var abRes = await repo.CorrectIngredientUsageAsync(ownerId, cmdAB);
        Assert.True(abRes.IsSuccess, $"abRes failed: {abRes.Error}");
        Assert.Equal(lineBId, abRes.Value!.Usage!.PlanIngredientId);
        Assert.Equal(lineBId, session.Usages.Single(u => u.Id == uId).PlanIngredientId);
        Assert.Equal(0m, resA.FulfilledAmount);
        Assert.Equal(20m, resA.ReservedAmount);
        Assert.Equal(20m, resB.FulfilledAmount);
        Assert.Equal(0m, resB.ReservedAmount);
        // Replay agrees on effective line!
        var abReplay = await repo.CorrectIngredientUsageAsync(ownerId, cmdAB);
        Assert.True(abReplay.IsSuccess);
        Assert.True(abReplay.Value!.WasReplayed);
        Assert.Equal(lineBId, abReplay.Value.Usage!.PlanIngredientId);

        Assert.DoesNotContain(session.Transactions, t => t.OperationId == abRes.Value.OperationId);

        // Move back with a simultaneous physical return; only the destination gets the new amount.
        var move = CreateCorrectCmd("ln-ba", uId, 3L, newAmount: 18m) with
        {
            PlanIngredientId = BrewSessionFieldPatch<Guid?>.Of(planIngId),
        };
        var moved = await repo.CorrectIngredientUsageAsync(ownerId, move);
        Assert.True(moved.IsSuccess, moved.Error?.ToString());
        Assert.Equal(2m, moved.Value!.StockDeltaAmount);
        Assert.Equal(planIngId, moved.Value.Usage!.PlanIngredientId);
        Assert.Equal(planIngId, session.Usages.Single(u => u.Id == uId).PlanIngredientId);
        Assert.Equal(18m, resA.FulfilledAmount);
        Assert.Equal(2m, resA.ReservedAmount);
        Assert.Equal(0m, resB.FulfilledAmount);
        Assert.Equal(20m, resB.ReservedAmount);
        var movedReplay = await repo.CorrectIngredientUsageAsync(ownerId, move);
        Assert.True(movedReplay.IsSuccess);
        Assert.True(movedReplay.Value!.WasReplayed);
        Assert.Equal(moved.Value.Usage, movedReplay.Value.Usage);
        Assert.Equal(2m, movedReplay.Value.StockDeltaAmount);

        // Explicit null (18 -> 15) detaches usage from A.
        var detachRes = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("ln-null", uId, 4L, newAmount: 15m) with
            {
                PlanIngredientId = BrewSessionFieldPatch<Guid?>.Of(null),
            }
        );
        Assert.True(detachRes.IsSuccess, $"detach failed: {detachRes.Error}");
        Assert.Null(detachRes.Value!.Usage!.PlanIngredientId);
        Assert.Equal(0m, resA.FulfilledAmount);
        Assert.Equal(20m, resA.ReservedAmount);
        var detachedReplay = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("ln-null", uId, 4L, newAmount: 15m) with
            {
                PlanIngredientId = BrewSessionFieldPatch<Guid?>.Of(null),
            }
        );
        Assert.True(detachedReplay.IsSuccess);
        Assert.True(detachedReplay.Value!.WasReplayed);
        Assert.Null(detachedReplay.Value.Usage!.PlanIngredientId);
        Assert.Null(session.Usages.Single(u => u.Id == uId).PlanIngredientId);
        Assert.Equal(0m, resB.FulfilledAmount);
        Assert.Equal(20m, resB.ReservedAmount);

        // 3. Legacy rev1 recovery: omitted patch recovers A from unique rev1 SessionUsageFulfillment and persists A on rev2!
        var legacySession = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        var legacyResA = new InventoryReservationRow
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
        legacySession.Reservations.Add(legacyResA);
        var legUsageId = Guid.NewGuid();
        var legRev1Id = Guid.NewGuid();
        var legOp1Id = Guid.NewGuid();
        var legTx1Id = Guid.NewGuid();
        legacySession.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = legUsageId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = null, // legacy null!
                InventoryItemId = package1Id,
                CanonicalIngredientId = canonicalHopId,
                StockMode = "Tracked",
                CurrentRevisionId = legRev1Id,
                ConcurrencyVersion = 1L,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
            }
        );
        legacySession.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = legRev1Id,
                UserId = ownerId,
                UsageId = legUsageId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = legOp1Id,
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
        legacySession.Transactions.Add(
            new InventoryTransactionRow
            {
                Id = legTx1Id,
                UserId = ownerId,
                InventoryItemId = package1Id,
                OperationId = legOp1Id,
                LineNumber = 0,
                Kind = "BrewUsage",
                AmountDelta = -20m,
                Reason = "Brew session usage: Cascade A",
                CreatedAt = baseNow,
            }
        );
        legacySession.Allocations.Add(
            new UsageLedgerAllocationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                UsageId = legUsageId,
                InventoryItemId = package1Id,
                TransactionId = legTx1Id,
                OperationId = legOp1Id,
                LineNumber = 0,
                ConsumedDelta = 20m,
                Kind = "StockEffect",
                CreatedAt = baseNow,
            }
        );
        legacySession.ReservationEvents.Add(
            new ReservationEventRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                ReservationId = legacyResA.Id,
                OperationId = legOp1Id,
                ReservedDelta = -20m,
                FulfilledDelta = 20m,
                Reason = "SessionUsageFulfillment",
                CreatedAt = baseNow,
            }
        );

        using var dbLeg = CreateDummyDbContext(baseNow);
        var repoLeg = CreateRecordImpactRepo(
            legacySession,
            dbLeg,
            new TestUsageConfirmationContext(),
            new MutableTimeProvider(baseNow)
        );

        var omitLeg = await repoLeg.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("leg-omit", legUsageId, 1L, newAmount: 15m)
        );
        Assert.True(omitLeg.IsSuccess, $"omitLeg failed: {omitLeg.Error}");
        Assert.Equal(planIngId, omitLeg.Value!.Usage!.PlanIngredientId);
        Assert.Equal(
            planIngId,
            legacySession.Usages.Single(u => u.Id == legUsageId).PlanIngredientId
        );
        Assert.Equal(15m, legacyResA.FulfilledAmount);
        Assert.Equal(5m, legacyResA.ReservedAmount);

        // Now explicitly detach rev2 -> rev3 (PlanIngredientId = null), THEN omitted patch rev3 -> rev4 must NOT resurrect A!
        var legDetach = await repoLeg.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("leg-detach", legUsageId, 2L) with
            {
                PlanIngredientId = BrewSessionFieldPatch<Guid?>.Of(null),
            }
        );
        Assert.True(legDetach.IsSuccess);
        Assert.Null(legDetach.Value!.Usage!.PlanIngredientId);
        Assert.Null(legacySession.Usages.Single(u => u.Id == legUsageId).PlanIngredientId);
        Assert.Equal(0m, legacyResA.FulfilledAmount);

        var legOmitAfterDetach = await repoLeg.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("leg-after-detach", legUsageId, 3L, newAmount: 10m)
        );
        Assert.True(legOmitAfterDetach.IsSuccess);
        Assert.Null(legOmitAfterDetach.Value!.Usage!.PlanIngredientId);
        Assert.Null(legacySession.Usages.Single(u => u.Id == legUsageId).PlanIngredientId);
        Assert.Equal(0m, legacyResA.FulfilledAmount);

        // Swap legacy rev1 with explicit null => new usage has NO own fulfillment event!
        var legSwapSession = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        var legSwapRes = new InventoryReservationRow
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
        legSwapSession.Reservations.Add(legSwapRes);
        var lsUsageId = Guid.NewGuid();
        var lsRevId = Guid.NewGuid();
        var lsOpId = Guid.NewGuid();
        legSwapSession.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = lsUsageId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = planIngId,
                InventoryItemId = package1Id,
                CanonicalIngredientId = canonicalHopId,
                StockMode = "Tracked",
                CurrentRevisionId = lsRevId,
                ConcurrencyVersion = 1L,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
            }
        );
        legSwapSession.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = lsRevId,
                UserId = ownerId,
                UsageId = lsUsageId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = lsOpId,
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
        var lsTxId = Guid.NewGuid();
        legSwapSession.Transactions.Add(
            new InventoryTransactionRow
            {
                Id = lsTxId,
                UserId = ownerId,
                InventoryItemId = package1Id,
                OperationId = lsOpId,
                LineNumber = 0,
                Kind = "BrewUsage",
                AmountDelta = -20m,
                Reason = "Brew session usage: Cascade A",
                CreatedAt = baseNow,
            }
        );
        legSwapSession.Allocations.Add(
            new UsageLedgerAllocationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                UsageId = lsUsageId,
                InventoryItemId = package1Id,
                TransactionId = lsTxId,
                OperationId = lsOpId,
                LineNumber = 0,
                ConsumedDelta = 20m,
                Kind = "StockEffect",
                CreatedAt = baseNow,
            }
        );
        using var dbLs = CreateDummyDbContext(baseNow);
        var repoLs = CreateRecordImpactRepo(
            legSwapSession,
            dbLs,
            new TestUsageConfirmationContext(),
            new MutableTimeProvider(baseNow)
        );
        var swapNull = await repoLs.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd(
                "swap-null",
                lsUsageId,
                1L,
                newAmount: 20m,
                replacementPackageId: package2Id
            ) with
            {
                PlanIngredientId = BrewSessionFieldPatch<Guid?>.Of(null),
            }
        );
        Assert.True(swapNull.IsSuccess, $"swapNull failed: {swapNull.Error}");
        Assert.Null(swapNull.Value!.Usage!.PlanIngredientId);
        Assert.Equal(0m, legSwapRes.FulfilledAmount);
        Assert.DoesNotContain(
            legSwapSession.ReservationEvents,
            e =>
                e.OperationId == swapNull.Value.OperationId && e.Reason == "SessionUsageFulfillment"
        );
    }

    [Fact]
    public async Task Correction_100g_20_40_40_increase_to_70_requires_both_flags_proof_and_replays_after_expiry()
    {
        var (session, futurePlanId, _, line2Id, futureLineId) = Create100gDecisionSession();
        var userMsgId = Guid.NewGuid();
        session.Messages.Add(
            new ConversationMessageRow
            {
                Id = userMsgId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "User",
                Kind = "Text",
                Text = "Confirm 70g correction.",
                CreatedAt = baseNow,
            }
        );
        var ctx = new TestUsageConfirmationContext();
        var clock = new MutableTimeProvider(baseNow);
        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRecordImpactRepo(session, db, ctx, clock);

        // Initial record 20g -> own fulfilled 20, future 40 reserved, sibling 40 reserved, package 80g left
        var rec20 = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "c70-init",
                1L,
                "Tracked",
                package1Id,
                amount: 20m,
                alphaAcid: 12m,
                occurredAt: boilStart
            )
        );
        Assert.True(rec20.IsSuccess);
        var usageId = rec20.Value!.Usage!.UsageId;
        Assert.Equal(80m, session.Packages.Single(p => p.Id == package1Id).CurrentAmount);

        // Correct 20 -> 70 (delta -50): future -40, sibling -10
        var cmd70 = CreateCorrectCmd("c70-corr", usageId, 2L, newAmount: 70m);
        var p70 = await repo.CorrectIngredientUsageAsync(ownerId, cmd70);
        Assert.True(p70.IsSuccess, $"p70 failed: {p70.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.ConfirmationRequired, p70.Value!.Status);
        Assert.True(p70.Value.RequiresCrossPlanConfirmation);
        Assert.True(p70.Value.RequiresSiblingConfirmation);
        var preview = p70.Value.ReservationImpactPreview!;
        Assert.Equal(2, p70.Value.AffectedPlans.Count);
        Assert.Equal(
            40m,
            p70.Value.AffectedPlans.Single(a =>
                a.BrewPlanId == futurePlanId
            ).ProposedReductionAmount
        );
        Assert.Equal(
            10m,
            p70.Value.AffectedPlans.Single(a => a.BrewPlanId == planId).ProposedReductionAmount
        );

        ctx.Current = new BrewSessionUsageConfirmation(
            ownerId,
            "CorrectBrewIngredientUsage",
            "c70-corr",
            sessionId,
            preview.PreviewHash,
            preview.IssuedAtUtc,
            preview.ExpiresAtUtc,
            baseNow.AddSeconds(5),
            SourceMessageId: userMsgId,
            CallbackDigest: null
        );
        clock.Now = baseNow.AddSeconds(5);

        // Only cross-plan flag => still ConfirmationRequired, zero writes
        var onlyOther = await repo.CorrectIngredientUsageAsync(
            ownerId,
            cmd70 with
            {
                ConfirmCrossPlanReservationImpact = true,
                ConfirmSiblingReservationImpact = false,
                ConfirmedPreviewHash = preview.PreviewHash,
            }
        );
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            onlyOther.Value!.Status
        );
        Assert.Single(session.Operations);
        Assert.Equal(80m, session.Packages.Single(p => p.Id == package1Id).CurrentAmount);

        // Only sibling flag => still ConfirmationRequired, zero writes
        var onlySib = await repo.CorrectIngredientUsageAsync(
            ownerId,
            cmd70 with
            {
                ConfirmCrossPlanReservationImpact = false,
                ConfirmSiblingReservationImpact = true,
                ConfirmedPreviewHash = preview.PreviewHash,
            }
        );
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            onlySib.Value!.Status
        );
        Assert.Single(session.Operations);
        Assert.Equal(80m, session.Packages.Single(p => p.Id == package1Id).CurrentAmount);

        // Both flags + trusted proof => Committed!
        var commit70 = await repo.CorrectIngredientUsageAsync(
            ownerId,
            cmd70 with
            {
                ConfirmCrossPlanReservationImpact = true,
                ConfirmSiblingReservationImpact = true,
                ConfirmedPreviewHash = preview.PreviewHash,
            }
        );
        Assert.True(commit70.IsSuccess, $"commit70 failed: {commit70.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, commit70.Value!.Status);
        Assert.Equal(30m, session.Packages.Single(p => p.Id == package1Id).CurrentAmount);
        Assert.Equal(
            0m,
            session.Reservations.Single(r => r.PlanIngredientId == futureLineId).ReservedAmount
        );
        Assert.Equal(
            30m,
            session.Reservations.Single(r => r.PlanIngredientId == line2Id).ReservedAmount
        );
        Assert.Equal(2, session.PlanImpacts.Count);
        Assert.Equal(2, commit70.Value.AffectedPlans.Count);
        var op70 = session.Operations.Single(o => o.Id == commit70.Value.OperationId);
        Assert.Equal(preview.PreviewHash, op70.ConfirmedPreviewHash);
        Assert.Equal(userMsgId, op70.ConfirmationSourceMessageId);

        // Replay after expiry (+45min, null context) matches committed result (except WasReplayed)!
        clock.Now = baseNow.AddMinutes(45);
        ctx.Current = null;
        var replay = await repo.CorrectIngredientUsageAsync(
            ownerId,
            cmd70 with
            {
                ConfirmCrossPlanReservationImpact = true,
                ConfirmSiblingReservationImpact = true,
                ConfirmedPreviewHash = preview.PreviewHash,
            }
        );
        Assert.True(replay.IsSuccess, $"replay failed: {replay.Error}");
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(commit70.Value.OperationId, replay.Value.OperationId);
        Assert.Equal(commit70.Value.StockDeltaAmount, replay.Value.StockDeltaAmount);
        Assert.Equal(commit70.Value.RemainingPackageAmount, replay.Value.RemainingPackageAmount);
        Assert.Equal(commit70.Value.AffectedPlans, replay.Value.AffectedPlans);
        Assert.Equal(2, session.Operations.Count);
    }

    [Fact]
    public async Task Correction_rejects_bad_allocations_unresolved_ties_stale_or_expired_proof_and_expiry_during_recalc()
    {
        // --- 1. Post-flush expiry rolls back standard correction commit path ---
        var (sessionExp, _, _, _, _) = Create100gDecisionSession();
        var ctxExp = new TestUsageConfirmationContext();
        var clockExp = new MutableTimeProvider(baseNow);
        using var dbExpInit = CreateDummyDbContext(baseNow);
        var repoExpInit = CreateRecordImpactRepo(sessionExp, dbExpInit, ctxExp, clockExp);
        var init20 = await repoExpInit.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "exp-init",
                1L,
                "Tracked",
                package1Id,
                amount: 20m,
                alphaAcid: 12m,
                occurredAt: boilStart
            )
        );
        Assert.True(init20.IsSuccess);
        var expUsageId = init20.Value!.Usage!.UsageId;

        var recalcAdv = new ClockAdvancingAutoRecalculator(clockExp, baseNow.AddMinutes(30));
        using var dbExp = CreateDummyDbContext(baseNow);
        var repoExp = CreateRecordImpactRepo(sessionExp, dbExp, ctxExp, clockExp, recalcAdv);
        var expCmd = CreateCorrectCmd("exp-corr", expUsageId, 2L, newAmount: 70m) with
        {
            ConfirmCrossPlanReservationImpact = true,
            ConfirmSiblingReservationImpact = true,
        };
        var pExp = (await repoExp.CorrectIngredientUsageAsync(ownerId, expCmd))
            .Value!
            .ReservationImpactPreview!;
        ctxExp.Current = new BrewSessionUsageConfirmation(
            ownerId,
            "CorrectBrewIngredientUsage",
            "exp-corr",
            sessionId,
            pExp.PreviewHash,
            pExp.IssuedAtUtc,
            pExp.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x55, 32).ToArray()
        );
        var commitsBefore = sessionExp.CommitCount;
        var expiredCommit = await repoExp.CorrectIngredientUsageAsync(
            ownerId,
            expCmd with
            {
                ConfirmedPreviewHash = pExp.PreviewHash,
            }
        );
        Assert.False(expiredCommit.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, expiredCommit.Error!.Kind);
        Assert.Equal("ConfirmedPreviewHash", expiredCommit.Error.Field);
        Assert.Equal(commitsBefore, sessionExp.CommitCount);

        // --- 2. Post-flush expiry rolls back PackageSwap commit path ---
        var (sessionSwapExp, _, _, _) = CreateSwapPoolSession(
            20m,
            80m,
            canonicalHopId,
            futurePinToPackage2: true
        );
        var clockSwapExp = new MutableTimeProvider(baseNow);
        var ctxSwapExp = new TestUsageConfirmationContext();
        using var dbSwapInit = CreateDummyDbContext(baseNow);
        var repoSwapInit = CreateRecordImpactRepo(
            sessionSwapExp,
            dbSwapInit,
            ctxSwapExp,
            clockSwapExp
        );
        var initSwap = await repoSwapInit.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "sw-exp-init",
                1L,
                "Tracked",
                package1Id,
                amount: 20m,
                alphaAcid: 12m,
                occurredAt: boilStart
            )
        );
        Assert.True(initSwap.IsSuccess);
        var recalcSwapAdv = new ClockAdvancingAutoRecalculator(
            clockSwapExp,
            baseNow.AddMinutes(30)
        );
        using var dbSwapExp = CreateDummyDbContext(baseNow);
        var repoSwapExp = CreateRecordImpactRepo(
            sessionSwapExp,
            dbSwapExp,
            ctxSwapExp,
            clockSwapExp,
            recalcSwapAdv
        );
        var swExpCmd = CreateCorrectCmd(
            "sw-exp-corr",
            initSwap.Value!.Usage!.UsageId,
            2L,
            newAmount: 20m,
            replacementPackageId: package2Id
        ) with
        {
            ConfirmCrossPlanReservationImpact = true,
        };
        var pSwExp = (await repoSwapExp.CorrectIngredientUsageAsync(ownerId, swExpCmd))
            .Value!
            .ReservationImpactPreview!;
        ctxSwapExp.Current = new BrewSessionUsageConfirmation(
            ownerId,
            "CorrectBrewIngredientUsage",
            "sw-exp-corr",
            sessionId,
            pSwExp.PreviewHash,
            pSwExp.IssuedAtUtc,
            pSwExp.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x66, 32).ToArray()
        );
        var swapCommitsBefore = sessionSwapExp.CommitCount;
        var swapExpRes = await repoSwapExp.CorrectIngredientUsageAsync(
            ownerId,
            swExpCmd with
            {
                ConfirmedPreviewHash = pSwExp.PreviewHash,
            }
        );
        Assert.False(swapExpRes.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, swapExpRes.Error!.Kind);
        Assert.Equal("ConfirmedPreviewHash", swapExpRes.Error.Field);
        Assert.Equal(swapCommitsBefore, sessionSwapExp.CommitCount);

        // --- 3. User message with null BrewSessionId denied ---
        var (sessionNullMsg, _, _, _, _) = Create100gDecisionSession();
        var badMsgId = Guid.NewGuid();
        sessionNullMsg.Messages.Add(
            new ConversationMessageRow
            {
                Id = badMsgId,
                UserId = ownerId,
                BrewSessionId = null, // unbound session must be rejected!
                Role = "User",
                Kind = "Text",
                Text = "Confirm",
                CreatedAt = baseNow,
            }
        );
        var ctxNullMsg = new TestUsageConfirmationContext();
        var clockNullMsg = new MutableTimeProvider(baseNow);
        using var dbNullMsg = CreateDummyDbContext(baseNow);
        var repoNullMsg = CreateRecordImpactRepo(
            sessionNullMsg,
            dbNullMsg,
            ctxNullMsg,
            clockNullMsg
        );
        var initNullMsg = await repoNullMsg.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "nm-init",
                1L,
                "Tracked",
                package1Id,
                amount: 20m,
                alphaAcid: 12m,
                occurredAt: boilStart
            )
        );
        var nmCmd = CreateCorrectCmd(
            "nm-corr",
            initNullMsg.Value!.Usage!.UsageId,
            2L,
            newAmount: 70m
        ) with
        {
            ConfirmCrossPlanReservationImpact = true,
            ConfirmSiblingReservationImpact = true,
        };
        var pNm = (await repoNullMsg.CorrectIngredientUsageAsync(ownerId, nmCmd))
            .Value!
            .ReservationImpactPreview!;
        ctxNullMsg.Current = new BrewSessionUsageConfirmation(
            ownerId,
            "CorrectBrewIngredientUsage",
            "nm-corr",
            sessionId,
            pNm.PreviewHash,
            pNm.IssuedAtUtc,
            pNm.ExpiresAtUtc,
            baseNow,
            SourceMessageId: badMsgId,
            CallbackDigest: null
        );
        var nmDenied = await repoNullMsg.CorrectIngredientUsageAsync(
            ownerId,
            nmCmd with
            {
                ConfirmedPreviewHash = pNm.PreviewHash,
            }
        );
        Assert.False(nmDenied.IsSuccess);
        Assert.Equal(CommandFailureKind.PermissionDenied, nmDenied.Error!.Kind);

        // --- 3b. Correction expiry during EfUnitOfWork implicit final flush (#56.2) -> Conflict, CommitCount==0 ---
        var (probeCorrSession, _, _, _, _) = Create100gDecisionSession();
        var probeCorrCtx = new TestUsageConfirmationContext();
        var probeCorrClock = new MutableTimeProvider(baseNow);
        using var probeCorrDb = CreateDummyDbContext(baseNow);
        var probeCorrRepo = CreateRecordImpactRepo(
            probeCorrSession,
            probeCorrDb,
            probeCorrCtx,
            probeCorrClock
        );
        var probeInit = await probeCorrRepo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "corr-ef-init-probe",
                1L,
                "Tracked",
                package1Id,
                amount: 20m,
                alphaAcid: 12m,
                occurredAt: boilStart
            )
        );
        var probeFlushesAfterInit = probeCorrSession.FlushCount;
        var probeCorrCmd = CreateCorrectCmd(
            "corr-ef-flush-exp",
            probeInit.Value!.Usage!.UsageId,
            2L,
            newAmount: 70m
        ) with
        {
            ConfirmCrossPlanReservationImpact = true,
            ConfirmSiblingReservationImpact = true,
        };
        var probeCorrPrev = (await probeCorrRepo.CorrectIngredientUsageAsync(ownerId, probeCorrCmd))
            .Value!
            .ReservationImpactPreview!;
        probeCorrCtx.Current = new BrewSessionUsageConfirmation(
            ownerId,
            "CorrectBrewIngredientUsage",
            "corr-ef-flush-exp",
            sessionId,
            probeCorrPrev.PreviewHash,
            probeCorrPrev.IssuedAtUtc,
            probeCorrPrev.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x52, 32).ToArray()
        );
        var probeCorrCommitted = await probeCorrRepo.CorrectIngredientUsageAsync(
            ownerId,
            probeCorrCmd with
            {
                ConfirmedPreviewHash = probeCorrPrev.PreviewHash,
            }
        );
        Assert.True(probeCorrCommitted.IsSuccess);
        var corrFinalFlushIndex = probeCorrSession.FlushCount;

        var (expCorrSession, _, _, _, _) = Create100gDecisionSession();
        var expCorrCtx = new TestUsageConfirmationContext();
        var expCorrClock = new MutableTimeProvider(baseNow);
        using var expCorrDb = CreateDummyDbContext(baseNow);
        var expCorrRepo = CreateRecordImpactRepo(
            expCorrSession,
            expCorrDb,
            expCorrCtx,
            expCorrClock
        );
        var expInit = await expCorrRepo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "corr-ef-init-exp",
                1L,
                "Tracked",
                package1Id,
                amount: 20m,
                alphaAcid: 12m,
                occurredAt: boilStart
            )
        );
        Assert.Equal(probeFlushesAfterInit, expCorrSession.FlushCount);
        var commitsAfterInit = expCorrSession.CommitCount;
        var expCorrCmd = CreateCorrectCmd(
            "corr-ef-flush-exp",
            expInit.Value!.Usage!.UsageId,
            2L,
            newAmount: 70m
        ) with
        {
            ConfirmCrossPlanReservationImpact = true,
            ConfirmSiblingReservationImpact = true,
        };
        var expCorrPrev = (await expCorrRepo.CorrectIngredientUsageAsync(ownerId, expCorrCmd))
            .Value!
            .ReservationImpactPreview!;
        expCorrSession.OnFlush = count =>
        {
            if (count == corrFinalFlushIndex)
            {
                expCorrClock.Now = expCorrPrev.ExpiresAtUtc;
            }
        };
        expCorrCtx.Current = new BrewSessionUsageConfirmation(
            ownerId,
            "CorrectBrewIngredientUsage",
            "corr-ef-flush-exp",
            sessionId,
            expCorrPrev.PreviewHash,
            expCorrPrev.IssuedAtUtc,
            expCorrPrev.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x52, 32).ToArray()
        );
        var expCorrRes = await expCorrRepo.CorrectIngredientUsageAsync(
            ownerId,
            expCorrCmd with
            {
                ConfirmedPreviewHash = expCorrPrev.PreviewHash,
            }
        );
        Assert.False(expCorrRes.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, expCorrRes.Error!.Kind);
        Assert.Equal("ConfirmedPreviewHash", expCorrRes.Error.Field);
        Assert.Equal(corrFinalFlushIndex, expCorrSession.FlushCount);
        Assert.Equal(commitsAfterInit, expCorrSession.CommitCount);

        // --- 4. Inconsistent allocations fail closed (InvalidData, zero writes) ---
        foreach (
            var badKind in new[]
            {
                "orphan",
                "dup",
                "wrong-pkg",
                "wrong-tx",
                "bad-sign",
                "over-rev",
                "neg-phys",
                "net-mismatch",
            }
        )
        {
            var badSession = CreateStandardSession("Brewing", concurrencyVersion: 1L);
            var uId = Guid.NewGuid();
            var rId = Guid.NewGuid();
            var aId = Guid.NewGuid();
            var tId = Guid.NewGuid();
            badSession.Usages.Add(
                new BrewIngredientUsageRow
                {
                    Id = uId,
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevisionId,
                    InventoryItemId = package1Id,
                    CanonicalIngredientId = canonicalHopId,
                    StockMode = "Tracked",
                    CurrentRevisionId = rId,
                    ConcurrencyVersion = 1L,
                    CreatedAt = baseNow,
                    UpdatedAt = baseNow,
                }
            );
            badSession.UsageRevisions.Add(
                new BrewUsageRevisionRow
                {
                    Id = rId,
                    UserId = ownerId,
                    UsageId = uId,
                    BrewSessionId = sessionId,
                    RevisionNumber = 1,
                    OperationId = Guid.NewGuid(),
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
            switch (badKind)
            {
                case "orphan":
                    badSession.Allocations.Add(
                        new UsageLedgerAllocationRow
                        {
                            Id = Guid.NewGuid(),
                            UserId = ownerId,
                            UsageId = uId,
                            InventoryItemId = package1Id,
                            TransactionId = tId,
                            OperationId = Guid.NewGuid(),
                            LineNumber = 0,
                            ConsumedDelta = -5m,
                            Kind = "ReverseAssociation",
                            ReversesId = Guid.NewGuid(),
                            CreatedAt = baseNow,
                        }
                    );
                    break;
                case "dup":
                    badSession.Allocations.Add(
                        new UsageLedgerAllocationRow
                        {
                            Id = aId,
                            UserId = ownerId,
                            UsageId = uId,
                            InventoryItemId = package1Id,
                            TransactionId = tId,
                            OperationId = Guid.NewGuid(),
                            LineNumber = 0,
                            ConsumedDelta = 10m,
                            Kind = "StockEffect",
                            CreatedAt = baseNow,
                        }
                    );
                    badSession.Allocations.Add(
                        new UsageLedgerAllocationRow
                        {
                            Id = aId,
                            UserId = ownerId,
                            UsageId = uId,
                            InventoryItemId = package1Id,
                            TransactionId = tId,
                            OperationId = Guid.NewGuid(),
                            LineNumber = 1,
                            ConsumedDelta = 10m,
                            Kind = "StockEffect",
                            CreatedAt = baseNow,
                        }
                    );
                    break;
                case "wrong-pkg":
                    badSession.Allocations.Add(
                        new UsageLedgerAllocationRow
                        {
                            Id = aId,
                            UserId = ownerId,
                            UsageId = uId,
                            InventoryItemId = package2Id,
                            TransactionId = tId,
                            OperationId = Guid.NewGuid(),
                            LineNumber = 0,
                            ConsumedDelta = 20m,
                            Kind = "Associate",
                            CreatedAt = baseNow,
                        }
                    );
                    break;
                case "wrong-tx":
                    badSession.Allocations.Add(
                        new UsageLedgerAllocationRow
                        {
                            Id = aId,
                            UserId = ownerId,
                            UsageId = uId,
                            InventoryItemId = package1Id,
                            TransactionId = tId,
                            OperationId = Guid.NewGuid(),
                            LineNumber = 0,
                            ConsumedDelta = 20m,
                            Kind = "Associate",
                            CreatedAt = baseNow,
                        }
                    );
                    badSession.Allocations.Add(
                        new UsageLedgerAllocationRow
                        {
                            Id = Guid.NewGuid(),
                            UserId = ownerId,
                            UsageId = uId,
                            InventoryItemId = package1Id,
                            TransactionId = Guid.NewGuid(),
                            OperationId = Guid.NewGuid(),
                            LineNumber = 0,
                            ConsumedDelta = -5m,
                            Kind = "ReverseAssociation",
                            ReversesId = aId,
                            CreatedAt = baseNow.AddSeconds(1),
                        }
                    );
                    break;
                case "bad-sign":
                    badSession.Allocations.Add(
                        new UsageLedgerAllocationRow
                        {
                            Id = aId,
                            UserId = ownerId,
                            UsageId = uId,
                            InventoryItemId = package1Id,
                            TransactionId = tId,
                            OperationId = Guid.NewGuid(),
                            LineNumber = 0,
                            ConsumedDelta = -20m,
                            Kind = "Associate",
                            CreatedAt = baseNow,
                        }
                    );
                    break;
                case "over-rev":
                    badSession.Allocations.Add(
                        new UsageLedgerAllocationRow
                        {
                            Id = aId,
                            UserId = ownerId,
                            UsageId = uId,
                            InventoryItemId = package1Id,
                            TransactionId = tId,
                            OperationId = Guid.NewGuid(),
                            LineNumber = 0,
                            ConsumedDelta = 20m,
                            Kind = "Associate",
                            CreatedAt = baseNow,
                        }
                    );
                    badSession.Allocations.Add(
                        new UsageLedgerAllocationRow
                        {
                            Id = Guid.NewGuid(),
                            UserId = ownerId,
                            UsageId = uId,
                            InventoryItemId = package1Id,
                            TransactionId = tId,
                            OperationId = Guid.NewGuid(),
                            LineNumber = 0,
                            ConsumedDelta = -25m,
                            Kind = "ReverseAssociation",
                            ReversesId = aId,
                            CreatedAt = baseNow.AddSeconds(1),
                        }
                    );
                    break;
                case "neg-phys":
                    badSession.Allocations.Add(
                        new UsageLedgerAllocationRow
                        {
                            Id = aId,
                            UserId = ownerId,
                            UsageId = uId,
                            InventoryItemId = package1Id,
                            TransactionId = tId,
                            OperationId = Guid.NewGuid(),
                            LineNumber = 0,
                            ConsumedDelta = -5m,
                            Kind = "StockEffect",
                            CreatedAt = baseNow,
                        }
                    );
                    break;
                case "net-mismatch":
                    badSession.Allocations.Add(
                        new UsageLedgerAllocationRow
                        {
                            Id = aId,
                            UserId = ownerId,
                            UsageId = uId,
                            InventoryItemId = package1Id,
                            TransactionId = tId,
                            OperationId = Guid.NewGuid(),
                            LineNumber = 0,
                            ConsumedDelta = 15m,
                            Kind = "StockEffect",
                            CreatedAt = baseNow,
                        }
                    );
                    break;
            }
            using var dbBad = CreateDummyDbContext(baseNow);
            var repoBad = CreateRecordImpactRepo(
                badSession,
                dbBad,
                new TestUsageConfirmationContext(),
                new MutableTimeProvider(baseNow)
            );
            var badRes = await repoBad.CorrectIngredientUsageAsync(
                ownerId,
                CreateCorrectCmd($"bad-{badKind}", uId, 1L, newAmount: 10m)
            );
            Assert.False(badRes.IsSuccess, $"Expected failure for {badKind}");
            Assert.Equal(CommandFailureKind.InvalidData, badRes.Error!.Kind);
            Assert.Equal(0, badSession.CommitCount);
        }

        // --- 5. Unresolved tie returns clarification with zero writes even with ALL flags true ---
        var tieSession = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        tieSession.Packages.RemoveAll(p => p.Id == package2Id);
        tieSession.Packages.Single(p => p.Id == package1Id).CurrentAmount = 50m;
        var tiePlan1 = Guid.Parse("77777777-7777-7777-7777-777777777761");
        var tieRev1 = Guid.Parse("77777777-7777-7777-7777-777777777762");
        var tiePlan2 = Guid.Parse("77777777-7777-7777-7777-777777777763");
        var tieRev2 = Guid.Parse("77777777-7777-7777-7777-777777777764");
        var sameDay = DateOnly.FromDateTime(baseNow.AddDays(5).UtcDateTime);
        tieSession.Plans.AddRange([
            new BrewPlanRow
            {
                Id = tiePlan1,
                UserId = ownerId,
                CurrentRevisionId = tieRev1,
                ScheduledOn = sameDay,
                Status = "Planned",
            },
            new BrewPlanRow
            {
                Id = tiePlan2,
                UserId = ownerId,
                CurrentRevisionId = tieRev2,
                ScheduledOn = sameDay,
                Status = "Planned",
            },
        ]);
        tieSession.PlanRevisions.AddRange([
            new BrewPlanRevisionRow
            {
                Id = tieRev1,
                UserId = ownerId,
                BrewPlanId = tiePlan1,
                RevisionNumber = 1,
                NameSnapshot = "Tie 1",
            },
            new BrewPlanRevisionRow
            {
                Id = tieRev2,
                UserId = ownerId,
                BrewPlanId = tiePlan2,
                RevisionNumber = 1,
                NameSnapshot = "Tie 2",
            },
        ]);
        tieSession.Reservations.AddRange([
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = tiePlan1,
                PlanRevisionId = tieRev1,
                PlanIngredientId = Guid.NewGuid(),
                CanonicalIngredientId = canonicalHopId,
                RequiredAmount = 20m,
                FulfilledAmount = 0m,
                ReservedAmount = 20m,
                RequiredUnit = "g",
                Status = "Active",
                ConcurrencyVersion = 1L,
                UpdatedAt = baseNow,
            },
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = tiePlan2,
                PlanRevisionId = tieRev2,
                PlanIngredientId = Guid.NewGuid(),
                CanonicalIngredientId = canonicalHopId,
                RequiredAmount = 20m,
                FulfilledAmount = 0m,
                ReservedAmount = 20m,
                RequiredUnit = "g",
                Status = "Active",
                ConcurrencyVersion = 1L,
                UpdatedAt = baseNow,
            },
        ]);
        using var dbTie = CreateDummyDbContext(baseNow);
        var repoTie = CreateRecordImpactRepo(
            tieSession,
            dbTie,
            new TestUsageConfirmationContext(),
            new MutableTimeProvider(baseNow)
        );
        var initTie = await repoTie.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "tie-init",
                1L,
                "Tracked",
                package1Id,
                amount: 10m,
                alphaAcid: 12m,
                occurredAt: boilStart
            )
        );
        Assert.True(initTie.IsSuccess);
        var tieRes = await repoTie.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("tie-corr", initTie.Value!.Usage!.UsageId, 2L, newAmount: 30m) with
            {
                ConfirmCrossPlanReservationImpact = true,
                ConfirmSiblingReservationImpact = true,
                ConfirmTerminalSessionMutation = true,
            }
        );
        Assert.True(tieRes.IsSuccess);
        Assert.Equal(BrewIngredientUsageOperationStatus.ConfirmationRequired, tieRes.Value!.Status);
        Assert.True(tieRes.Value.RequiresTargetPlanClarification);
        Assert.Null(tieRes.Value.ReservationImpactPreview);
        Assert.NotNull(tieRes.Value.TargetPlanClarification);
        Assert.Equal(2, tieRes.Value.TargetPlanClarification!.CandidatePlanIds.Count);
        Assert.Single(tieSession.Operations);

        // Invalid TargetAffectedPlanId (non-candidate on tie) rejected
        var badTieTarget = await repoTie.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("tie-bad-target", initTie.Value.Usage.UsageId, 2L, newAmount: 30m) with
            {
                TargetAffectedPlanId = Guid.NewGuid(),
                ConfirmCrossPlanReservationImpact = true,
            }
        );
        Assert.False(badTieTarget.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, badTieTarget.Error!.Kind);
        Assert.Equal("TargetAffectedPlanId", badTieTarget.Error.Field);
        Assert.Single(tieSession.Operations);

        // --- 6. Terminal gate independent, stale versions, wrong actor/op/expiry boundary, changed intent refreshes preview ---
        var (termSession, _, _, _, _) = Create100gDecisionSession();
        termSession.Sessions[0].Status = "Completed";
        termSession.Reservations.Clear(); // terminal session has no active own reservation
        using var dbTerm = CreateDummyDbContext(baseNow);
        var repoTerm = CreateRecordImpactRepo(
            termSession,
            dbTerm,
            new TestUsageConfirmationContext(),
            new MutableTimeProvider(baseNow)
        );
        var termInit = await repoTerm.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "term-init",
                1L,
                "Tracked",
                package1Id,
                amount: 20m,
                alphaAcid: 12m,
                occurredAt: boilStart,
                confirmTerminal: true
            )
        );
        Assert.True(termInit.IsSuccess);
        var termGate = await repoTerm.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd(
                "term-gate",
                termInit.Value!.Usage!.UsageId,
                2L,
                newAmount: 15m,
                confirmTerminal: false
            ) with
            {
                ConfirmCrossPlanReservationImpact = true,
                ConfirmSiblingReservationImpact = true,
            }
        );
        Assert.True(termGate.IsSuccess);
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            termGate.Value!.Status
        );
        Assert.True(termGate.Value.RequiresTerminalSessionConfirmation);
        Assert.Single(termSession.Operations);

        // Stale session/usage/package versions rejected with zero writes
        var staleSess = await repoTerm.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd(
                "stale-s",
                termInit.Value.Usage.UsageId,
                99L,
                newAmount: 15m,
                confirmTerminal: true
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, staleSess.Error!.Kind);
        Assert.Equal("ExpectedSessionConcurrencyVersion", staleSess.Error.Field);

        var staleUsage = await repoTerm.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd(
                "stale-u",
                termInit.Value.Usage.UsageId,
                2L,
                newAmount: 15m,
                confirmTerminal: true
            ) with
            {
                ExpectedUsageConcurrencyVersion = 99L,
            }
        );
        Assert.Equal(CommandFailureKind.Conflict, staleUsage.Error!.Kind);
        Assert.Equal("ExpectedUsageConcurrencyVersion", staleUsage.Error.Field);

        var stalePkg = await repoTerm.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd(
                "stale-p",
                termInit.Value.Usage.UsageId,
                2L,
                newAmount: 15m,
                confirmTerminal: true
            ) with
            {
                ExpectedPackageConcurrencyVersion = 99L,
            }
        );
        Assert.Equal(CommandFailureKind.Conflict, stalePkg.Error!.Kind);
        Assert.Equal("ExpectedPackageConcurrencyVersion", stalePkg.Error.Field);

        // Wrong actor, wrong op kind, exact now==expiresAtUtc, and changed intent (Reason) refresh
        var (secSession, _, _, _, _) = Create100gDecisionSession();
        var secCtx = new TestUsageConfirmationContext();
        var secClock = new MutableTimeProvider(baseNow);
        using var dbSec = CreateDummyDbContext(baseNow);
        var repoSec = CreateRecordImpactRepo(secSession, dbSec, secCtx, secClock);
        var secInit = await repoSec.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "sec-init",
                1L,
                "Tracked",
                package1Id,
                amount: 20m,
                alphaAcid: 12m,
                occurredAt: boilStart
            )
        );
        var secCmd = CreateCorrectCmd(
            "sec-corr",
            secInit.Value!.Usage!.UsageId,
            2L,
            newAmount: 70m
        ) with
        {
            ConfirmCrossPlanReservationImpact = true,
            ConfirmSiblingReservationImpact = true,
        };
        var secPreview = (await repoSec.CorrectIngredientUsageAsync(ownerId, secCmd))
            .Value!
            .ReservationImpactPreview!;

        // Wrong actor => PermissionDenied
        secCtx.Current = new BrewSessionUsageConfirmation(
            Guid.NewGuid(),
            "CorrectBrewIngredientUsage",
            "sec-corr",
            sessionId,
            secPreview.PreviewHash,
            secPreview.IssuedAtUtc,
            secPreview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x77, 32).ToArray()
        );
        var wrongActor = await repoSec.CorrectIngredientUsageAsync(
            ownerId,
            secCmd with
            {
                ConfirmedPreviewHash = secPreview.PreviewHash,
            }
        );
        Assert.Equal(CommandFailureKind.PermissionDenied, wrongActor.Error!.Kind);

        // Wrong operationKind => Conflict
        secCtx.Current = secCtx.Current with
        {
            UserId = ownerId,
            OperationKind = "RecordBrewIngredientUsage",
        };
        var wrongOp = await repoSec.CorrectIngredientUsageAsync(
            ownerId,
            secCmd with
            {
                ConfirmedPreviewHash = secPreview.PreviewHash,
            }
        );
        Assert.Equal(CommandFailureKind.Conflict, wrongOp.Error!.Kind);

        // Changed intent (Reason added) => refreshed preview, NO commit, NO consumption of prior consent
        secCtx.Current = secCtx.Current with
        {
            OperationKind = "CorrectBrewIngredientUsage",
        };
        var changedReason = await repoSec.CorrectIngredientUsageAsync(
            ownerId,
            secCmd with
            {
                Reason = "adjusted weight",
                ConfirmedPreviewHash = secPreview.PreviewHash,
            }
        );
        Assert.True(changedReason.IsSuccess);
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            changedReason.Value!.Status
        );
        Assert.NotNull(changedReason.Value.ReservationImpactPreview);
        Assert.NotEqual(
            secPreview.PreviewHash,
            changedReason.Value.ReservationImpactPreview!.PreviewHash
        );
        Assert.Single(secSession.Operations);

        // Exact boundary now == expiresAtUtc => Conflict
        secClock.Now = secPreview.ExpiresAtUtc;
        var exactExpiry = await repoSec.CorrectIngredientUsageAsync(
            ownerId,
            secCmd with
            {
                ConfirmedPreviewHash = secPreview.PreviewHash,
            }
        );
        Assert.False(exactExpiry.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, exactExpiry.Error!.Kind);
        Assert.Equal("ConfirmedPreviewHash", exactExpiry.Error.Field);
        Assert.Single(secSession.Operations);
    }

    [Fact]
    public async Task Correction_from_standalone_association_to_stock_deduction_requires_own_consent_rejects_wrong_consent_and_stale_evidence_then_commits_and_replays()
    {
        // Exact #53.1 scenario:
        // Single line C: required 20g, fulfilled 0g -> 10g via standalone association A (A now 0g), reserved 20g -> 10g.
        // Package B (same canonical): 10g.
        // Correct usage linked to standalone A -> actual stock deduction of 10g from B on same line C.
        // No physical refund of A; B 10 -> 0; fulfillment 10 -> 10; reserve 10 -> 0; deficit 10.
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        var pkgA = session.Packages.Single(p => p.Id == package1Id);
        var pkgB = session.Packages.Single(p => p.Id == package2Id);
        pkgA.CurrentAmount = 0m;
        pkgB.CurrentAmount = 10m;
        pkgB.CanonicalIngredientId = canonicalHopId;

        var ownRes = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = planIngId,
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 20m,
            FulfilledAmount = 0m,
            ReservedAmount = 20m,
            RequiredUnit = "g",
            Status = "Active",
            ConcurrencyVersion = 1L,
            UpdatedAt = baseNow,
        };
        session.Reservations.Add(ownRes);

        var standaloneTxId = Guid.NewGuid();
        session.Transactions.Add(
            new InventoryTransactionRow
            {
                Id = standaloneTxId,
                UserId = ownerId,
                InventoryItemId = package1Id,
                OperationId = Guid.NewGuid(),
                LineNumber = 0,
                Kind = "ManualAdjustment",
                AmountDelta = -10m,
                CreatedAt = baseNow.AddMinutes(-5),
            }
        );

        var clock = new MutableTimeProvider(baseNow);
        var ctx = new TestUsageConfirmationContext();
        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRecordImpactRepo(session, db, ctx, clock);

        var assoc = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "own53-assoc-10",
                validHash,
                sessionId,
                1L,
                standaloneTxId,
                10m,
                planIngId,
                null,
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: false,
                OutsidePlan: false
            )
        );
        Assert.True(assoc.IsSuccess, $"assoc failed: {assoc.Error}");
        var assocUsageId = assoc.Value!.Usage!.UsageId;
        Assert.Equal(10m, ownRes.FulfilledAmount);
        Assert.Equal(10m, ownRes.ReservedAmount);
        Assert.Equal("Active", ownRes.Status);
        var resVersionBefore = ownRes.ConcurrencyVersion;
        var opsBefore = session.Operations.Count;

        var baseCorrCmd = CreateCorrectCmd(
            "own53-corr-swap",
            assocUsageId,
            2L,
            replacementPackageId: package2Id
        );

        // 1. Preview without consent -> ConfirmationRequired for OWN reservation ONLY (not sibling, not cross-plan)
        var previewRes = await repo.CorrectIngredientUsageAsync(ownerId, baseCorrCmd);
        Assert.True(previewRes.IsSuccess, $"preview failed: {previewRes.Error}");
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            previewRes.Value!.Status
        );
        Assert.True(previewRes.Value.RequiresOwnReservationConfirmation);
        Assert.False(previewRes.Value.RequiresSiblingConfirmation);
        Assert.False(previewRes.Value.RequiresCrossPlanConfirmation);
        Assert.Null(previewRes.Value.ProposedAffectedPlanId);

        var preview = previewRes.Value.ReservationImpactPreview!;
        Assert.NotNull(preview);
        Assert.True(preview.RequiresOwnReservationConfirmation);
        Assert.False(preview.RequiresSiblingConfirmation);
        Assert.False(preview.RequiresOtherPlanConfirmation);
        var previewLine = Assert.Single(preview.Changes);
        Assert.Equal(
            BrewSessionUsageProjection.UsageReservationChangeKind.OwnReservationReduction,
            previewLine.Kind
        );
        Assert.Equal(ownRes.Id, previewLine.ReservationId);
        Assert.Equal(10m, previewLine.OldFulfilledAmount);
        Assert.Equal(10m, previewLine.NewFulfilledAmount);
        Assert.Equal(10m, previewLine.OldReservedAmount);
        Assert.Equal(0m, previewLine.NewReservedAmount);
        Assert.Equal(10m, previewLine.ProposedReductionAmount);
        Assert.Equal(10m, previewLine.ResultingDeficitAmount);

        var affectedPlan = Assert.Single(previewRes.Value.AffectedPlans);
        Assert.Equal(planId, affectedPlan.BrewPlanId);
        Assert.Equal(10m, affectedPlan.ProposedReductionAmount);
        Assert.Equal(10m, affectedPlan.ResultingDeficitAmount);

        // Zero writes on preview
        Assert.Equal(10m, pkgB.CurrentAmount);
        Assert.Equal(10m, ownRes.ReservedAmount);
        Assert.Equal(resVersionBefore, ownRes.ConcurrencyVersion);
        Assert.Equal(opsBefore, session.Operations.Count);

        // 2. Wrong consent category (sibling + cross-plan true, own false) with trusted hash -> STILL refused, zero writes
        ctx.Current = new BrewSessionUsageConfirmation(
            ownerId,
            "CorrectBrewIngredientUsage",
            "own53-corr-swap",
            sessionId,
            preview.PreviewHash,
            preview.IssuedAtUtc,
            preview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x53, 32).ToArray()
        );
        var wrongCategory = await repo.CorrectIngredientUsageAsync(
            ownerId,
            baseCorrCmd with
            {
                ConfirmCrossPlanReservationImpact = true,
                ConfirmSiblingReservationImpact = true,
                ConfirmOwnReservationImpact = false,
                ConfirmedPreviewHash = preview.PreviewHash,
            }
        );
        Assert.True(wrongCategory.IsSuccess);
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            wrongCategory.Value!.Status
        );
        Assert.True(wrongCategory.Value.RequiresOwnReservationConfirmation);
        Assert.Equal(10m, pkgB.CurrentAmount);
        Assert.Equal(opsBefore, session.Operations.Count);

        // 3. Missing trusted confirmation (even with ConfirmOwnReservationImpact=true + hash) -> PermissionDenied, zero writes
        ctx.Current = null;
        var missingTrusted = await repo.CorrectIngredientUsageAsync(
            ownerId,
            baseCorrCmd with
            {
                ConfirmOwnReservationImpact = true,
                ConfirmedPreviewHash = preview.PreviewHash,
            }
        );
        Assert.False(missingTrusted.IsSuccess);
        Assert.Equal(CommandFailureKind.PermissionDenied, missingTrusted.Error!.Kind);
        Assert.Equal(10m, pkgB.CurrentAmount);
        Assert.Equal(opsBefore, session.Operations.Count);

        // 4. Stale evidence (package B version bumps before commit) -> refreshed preview, zero writes
        pkgB.ConcurrencyVersion++;
        clock.Now = baseNow.AddMinutes(1);
        ctx.Current = new BrewSessionUsageConfirmation(
            ownerId,
            "CorrectBrewIngredientUsage",
            "own53-corr-swap",
            sessionId,
            preview.PreviewHash,
            preview.IssuedAtUtc,
            preview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x53, 32).ToArray()
        );
        var staleRes = await repo.CorrectIngredientUsageAsync(
            ownerId,
            baseCorrCmd with
            {
                ConfirmOwnReservationImpact = true,
                ConfirmedPreviewHash = preview.PreviewHash,
            }
        );
        Assert.True(staleRes.IsSuccess);
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            staleRes.Value!.Status
        );
        Assert.True(staleRes.Value.RequiresOwnReservationConfirmation);
        var refreshedPreview = staleRes.Value.ReservationImpactPreview!;
        Assert.NotNull(refreshedPreview);
        Assert.NotEqual(preview.PreviewHash, refreshedPreview.PreviewHash);
        Assert.Equal(10m, pkgB.CurrentAmount);
        Assert.Equal(opsBefore, session.Operations.Count);

        // 5. Verified commit with refreshed trusted preview + ConfirmOwnReservationImpact=true
        ctx.Current = new BrewSessionUsageConfirmation(
            ownerId,
            "CorrectBrewIngredientUsage",
            "own53-corr-swap",
            sessionId,
            refreshedPreview.PreviewHash,
            refreshedPreview.IssuedAtUtc,
            refreshedPreview.ExpiresAtUtc,
            clock.Now,
            null,
            Enumerable.Repeat((byte)0x54, 32).ToArray()
        );
        var commitCmd = baseCorrCmd with
        {
            ConfirmOwnReservationImpact = true,
            ConfirmedPreviewHash = refreshedPreview.PreviewHash,
        };
        var committed = await repo.CorrectIngredientUsageAsync(ownerId, commitCmd);
        Assert.True(committed.IsSuccess, $"commit failed: {committed.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, committed.Value!.Status);
        Assert.False(committed.Value.WasReplayed);
        Assert.Equal(0m, pkgA.CurrentAmount);
        Assert.Equal(0m, pkgB.CurrentAmount);
        Assert.Equal(10m, ownRes.FulfilledAmount);
        Assert.Equal(0m, ownRes.ReservedAmount);
        Assert.Equal("Active", ownRes.Status);
        Assert.Equal(resVersionBefore + 1L, ownRes.ConcurrencyVersion);

        var opId = committed.Value.OperationId!.Value;
        var cutEvent = Assert.Single(
            session.ReservationEvents,
            e => e.OperationId == opId && e.ReservationId == ownRes.Id
        );
        Assert.Equal("OwnReservationPoolImpact", cutEvent.Reason);
        Assert.Equal(0m, cutEvent.FulfilledDelta);
        Assert.Equal(-10m, cutEvent.ReservedDelta);

        var impact = Assert.Single(
            session.PlanImpacts,
            i => i.OperationId == opId && i.ReservationId == ownRes.Id
        );
        Assert.Equal(10m, impact.ReservedReduction);
        Assert.Equal(10m, impact.ResultingDeficit);

        // 6. Replay succeeds without re-mutating stock or reservations
        ctx.Current = null;
        var replay = await repo.CorrectIngredientUsageAsync(ownerId, commitCmd);
        Assert.True(replay.IsSuccess, $"replay failed: {replay.Error}");
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(opId, replay.Value.OperationId);
        Assert.Equal(0m, pkgB.CurrentAmount);
        Assert.Equal(resVersionBefore + 1L, ownRes.ConcurrencyVersion);
    }

    [Fact]
    public async Task Correction_affecting_other_plan_true_sibling_and_own_reservation_requires_all_three_independent_consents()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        var pkgA = session.Packages.Single(p => p.Id == package1Id);
        var pkgB = session.Packages.Single(p => p.Id == package2Id);
        pkgA.CurrentAmount = 0m;
        pkgB.CurrentAmount = 25m;
        pkgB.CanonicalIngredientId = canonicalHopId;

        var siblingLineId = Guid.Parse("99999999-9999-9999-9999-999999999953");
        var futurePlanId = Guid.Parse("77777777-7777-7777-7777-777777777753");
        var futureRevId = Guid.Parse("77777777-7777-7777-7777-777777777754");
        var futureLineId = Guid.Parse("99999999-9999-9999-9999-999999999954");

        session.Plans.Add(
            new BrewPlanRow
            {
                Id = futurePlanId,
                UserId = ownerId,
                CurrentRevisionId = futureRevId,
                ScheduledAt = baseNow.AddDays(3),
                ScheduledOn = DateOnly.FromDateTime(baseNow.AddDays(3).UtcDateTime),
                Status = "Planned",
            }
        );
        session.PlanRevisions.Add(
            new BrewPlanRevisionRow
            {
                Id = futureRevId,
                UserId = ownerId,
                BrewPlanId = futurePlanId,
                RevisionNumber = 1,
                NameSnapshot = "Future Brew 53",
            }
        );

        var ownRes = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = planIngId,
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 30m,
            FulfilledAmount = 0m,
            ReservedAmount = 30m,
            RequiredUnit = "g",
            Status = "Active",
            ConcurrencyVersion = 1L,
            UpdatedAt = baseNow,
        };
        var sibRes = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = siblingLineId,
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 10m,
            FulfilledAmount = 0m,
            ReservedAmount = 10m,
            RequiredUnit = "g",
            Status = "Active",
            ConcurrencyVersion = 1L,
            UpdatedAt = baseNow,
        };
        var futRes = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = futurePlanId,
            PlanRevisionId = futureRevId,
            PlanIngredientId = futureLineId,
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 5m,
            FulfilledAmount = 0m,
            ReservedAmount = 5m,
            RequiredUnit = "g",
            Status = "Active",
            ConcurrencyVersion = 1L,
            UpdatedAt = baseNow,
        };
        session.Reservations.AddRange([ownRes, sibRes, futRes]);

        var standaloneTxId = Guid.NewGuid();
        session.Transactions.Add(
            new InventoryTransactionRow
            {
                Id = standaloneTxId,
                UserId = ownerId,
                InventoryItemId = package1Id,
                OperationId = Guid.NewGuid(),
                LineNumber = 0,
                Kind = "ManualAdjustment",
                AmountDelta = -20m,
                CreatedAt = baseNow.AddMinutes(-5),
            }
        );

        var clock = new MutableTimeProvider(baseNow);
        var ctx = new TestUsageConfirmationContext();
        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRecordImpactRepo(session, db, ctx, clock);

        var assoc = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "own53-mix-assoc",
                validHash,
                sessionId,
                1L,
                standaloneTxId,
                20m,
                planIngId,
                null,
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: false,
                OutsidePlan: false
            )
        );
        Assert.True(assoc.IsSuccess, $"assoc failed: {assoc.Error}");
        var assocUsageId = assoc.Value!.Usage!.UsageId;
        Assert.Equal(20m, ownRes.FulfilledAmount);
        Assert.Equal(10m, ownRes.ReservedAmount);
        // Post-association: own(10) + sib(10) + fut(5) = 25g reserved on pkgB(25g).
        // Swap 20g to pkgB (25 -> 5g) => cutNeeded = 20g: fut(-5), then ambiguous 15g across own(10) and sib(10).
        var baseCmd = CreateCorrectCmd(
            "own53-mix-swap",
            assocUsageId,
            2L,
            replacementPackageId: package2Id
        );
        var clarRes = await repo.CorrectIngredientUsageAsync(ownerId, baseCmd);
        Assert.True(clarRes.IsSuccess, $"mix clarification failed: {clarRes.Error}");
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            clarRes.Value!.Status
        );
        Assert.True(clarRes.Value.RequiresTargetPlanClarification);
        Assert.True(clarRes.Value.TargetPlanClarification!.IsSiblingPool);
        Assert.Equal(15m, clarRes.Value.TargetPlanClarification.RemainingShortageAmount);

        var cmd = baseCmd with
        {
            ExplicitSiblingLineChoices =
            [
                new(clarRes.Value.TargetPlanClarification.PoolKey, planIngId),
            ],
        };
        var prevRes = await repo.CorrectIngredientUsageAsync(ownerId, cmd);
        Assert.True(prevRes.IsSuccess, $"mix preview failed: {prevRes.Error}");
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            prevRes.Value!.Status
        );
        Assert.True(prevRes.Value.RequiresCrossPlanConfirmation);
        Assert.True(prevRes.Value.RequiresSiblingConfirmation);
        Assert.True(prevRes.Value.RequiresOwnReservationConfirmation);

        var mixPreview = prevRes.Value.ReservationImpactPreview!;
        Assert.NotNull(mixPreview);
        Assert.True(mixPreview.RequiresOtherPlanConfirmation);
        Assert.True(mixPreview.RequiresSiblingConfirmation);
        Assert.True(mixPreview.RequiresOwnReservationConfirmation);
        Assert.Contains(
            mixPreview.Changes,
            c =>
                c.ReservationId == futRes.Id
                && c.Kind
                    == BrewSessionUsageProjection.UsageReservationChangeKind.OtherPlanReduction
                && c.ProposedReductionAmount == 5m
        );
        Assert.Contains(
            mixPreview.Changes,
            c =>
                c.ReservationId == ownRes.Id
                && c.Kind
                    == BrewSessionUsageProjection.UsageReservationChangeKind.OwnReservationReduction
                && c.ProposedReductionAmount == 10m
        );
        Assert.Contains(
            mixPreview.Changes,
            c =>
                c.ReservationId == sibRes.Id
                && c.Kind == BrewSessionUsageProjection.UsageReservationChangeKind.SiblingReduction
                && c.ProposedReductionAmount == 5m
        );

        ctx.Current = new BrewSessionUsageConfirmation(
            ownerId,
            "CorrectBrewIngredientUsage",
            "own53-mix-swap",
            sessionId,
            mixPreview.PreviewHash,
            mixPreview.IssuedAtUtc,
            mixPreview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x55, 32).ToArray()
        );

        // Missing any one of the 3 flags -> refused, zero writes
        var missingOwn = await repo.CorrectIngredientUsageAsync(
            ownerId,
            cmd with
            {
                ConfirmCrossPlanReservationImpact = true,
                ConfirmSiblingReservationImpact = true,
                ConfirmOwnReservationImpact = false,
                ConfirmedPreviewHash = mixPreview.PreviewHash,
            }
        );
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            missingOwn.Value!.Status
        );
        Assert.Equal(25m, pkgB.CurrentAmount);

        var missingSib = await repo.CorrectIngredientUsageAsync(
            ownerId,
            cmd with
            {
                ConfirmCrossPlanReservationImpact = true,
                ConfirmSiblingReservationImpact = false,
                ConfirmOwnReservationImpact = true,
                ConfirmedPreviewHash = mixPreview.PreviewHash,
            }
        );
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            missingSib.Value!.Status
        );
        Assert.Equal(25m, pkgB.CurrentAmount);

        var missingOther = await repo.CorrectIngredientUsageAsync(
            ownerId,
            cmd with
            {
                ConfirmCrossPlanReservationImpact = false,
                ConfirmSiblingReservationImpact = true,
                ConfirmOwnReservationImpact = true,
                ConfirmedPreviewHash = mixPreview.PreviewHash,
            }
        );
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            missingOther.Value!.Status
        );
        Assert.Equal(25m, pkgB.CurrentAmount);

        // All 3 confirmed + trusted preview hash -> commits cleanly
        var allConfirmed = cmd with
        {
            ConfirmCrossPlanReservationImpact = true,
            ConfirmSiblingReservationImpact = true,
            ConfirmOwnReservationImpact = true,
            ConfirmedPreviewHash = mixPreview.PreviewHash,
        };
        var ok = await repo.CorrectIngredientUsageAsync(ownerId, allConfirmed);
        Assert.True(ok.IsSuccess, $"mix commit failed: {ok.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, ok.Value!.Status);
        Assert.Equal(5m, pkgB.CurrentAmount);
        Assert.Equal(0m, futRes.ReservedAmount);
        Assert.Equal(0m, ownRes.ReservedAmount);
        Assert.Equal(5m, sibRes.ReservedAmount);

        var mixReplay = await repo.CorrectIngredientUsageAsync(ownerId, allConfirmed);
        Assert.True(mixReplay.IsSuccess);
        Assert.True(mixReplay.Value!.WasReplayed);
        Assert.Equal(ok.Value.OperationId, mixReplay.Value.OperationId);
    }

    private static (
        UsageAutoRecalcTestSession Session,
        Guid FuturePlanId,
        Guid FutureRevId,
        Guid FutureLineId
    ) CreateSwapPoolSession(
        decimal package1Amount,
        decimal package2Amount,
        Guid package2CanonicalId,
        bool futurePinToPackage2
    )
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        session.Packages.Single(p => p.Id == package1Id).CurrentAmount = package1Amount;
        var p2 = session.Packages.Single(p => p.Id == package2Id);
        p2.CurrentAmount = package2Amount;
        p2.CanonicalIngredientId = package2CanonicalId;

        var futurePlanId = Guid.Parse("77777777-7777-7777-7777-777777777781");
        var futureRevId = Guid.Parse("77777777-7777-7777-7777-777777777782");
        var futureLineId = Guid.Parse("99999999-9999-9999-9999-999999999981");

        session.Plans.Add(
            new BrewPlanRow
            {
                Id = futurePlanId,
                UserId = ownerId,
                CurrentRevisionId = futureRevId,
                ScheduledAt = baseNow.AddDays(5),
                ScheduledOn = DateOnly.FromDateTime(baseNow.AddDays(5).UtcDateTime),
                Status = "Planned",
            }
        );
        session.PlanRevisions.Add(
            new BrewPlanRevisionRow
            {
                Id = futureRevId,
                UserId = ownerId,
                BrewPlanId = futurePlanId,
                RevisionNumber = 1,
                NameSnapshot = "Future Swap Brew",
            }
        );
        session.Reservations.AddRange([
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = planIngId,
                CanonicalIngredientId = canonicalHopId,
                RequiredAmount = 20m,
                FulfilledAmount = 0m,
                ReservedAmount = 20m,
                RequiredUnit = "g",
                Status = "Active",
                ConcurrencyVersion = 1L,
                UpdatedAt = baseNow,
            },
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = futurePlanId,
                PlanRevisionId = futureRevId,
                PlanIngredientId = futureLineId,
                CanonicalIngredientId = package2CanonicalId,
                InventoryItemId = futurePinToPackage2 ? package2Id : null,
                RequiredAmount = 80m,
                FulfilledAmount = 0m,
                ReservedAmount = 80m,
                RequiredUnit = "g",
                Status = "Active",
                ConcurrencyVersion = 1L,
                UpdatedAt = baseNow,
            },
        ]);

        return (session, futurePlanId, futureRevId, futureLineId);
    }

    [Fact]
    public async Task Correction_sibling_donor_100g_25_15_requires_choice_and_commits_25_5_after_exact_confirmation()
    {
        var sibALineId = Guid.Parse("31111111-1111-1111-1111-111111111111");
        var sibBLineId = Guid.Parse("42222222-2222-2222-2222-222222222222");
        var pool = new BrewSessionUsageProjection.ReservationPoolKey(
            BrewSessionUsageProjection.UsageReservationPoolScope.CanonicalPool,
            canonicalHopId,
            "g"
        );

        var (session, _, _, line2Id, futureLineId) = Create100gDecisionSession();
        var sibA = session.Reservations.Single(r => r.PlanIngredientId == line2Id);
        var fut = session.Reservations.Single(r => r.PlanIngredientId == futureLineId);
        sibA.PlanIngredientId = sibALineId;
        sibA.RequiredAmount = 25m;
        sibA.ReservedAmount = 25m;
        var sibB = new InventoryReservationRow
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
        session.Reservations.Add(sibB);

        var ctx = new TestUsageConfirmationContext();
        var clock = new MutableTimeProvider(baseNow);
        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRecordImpactRepo(session, db, ctx, clock);

        // Record initial 20g (fits own reservation, no cuts)
        var rec = await repo.RecordIngredientUsageAsync(
            ownerId,
            new PreparedRecordBrewIngredientUsage(
                "cor-sib-init",
                validHash,
                sessionId,
                1L,
                "Tracked",
                package1Id,
                null,
                null,
                null,
                planIngId,
                20m,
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
                false,
                null,
                false
            )
        );
        Assert.True(rec.IsSuccess, $"init record failed: {rec.Error}");
        var usageId = rec.Value!.Usage!.UsageId;

        // Correct 20g -> 70g without sibling choice -> asks for sibling donor
        var corBase = CreateCorrectCmd("cor-sib-70", usageId, 2L, newAmount: 70m) with
        {
            ConfirmCrossPlanReservationImpact = true,
            ConfirmSiblingReservationImpact = true,
        };
        var ask = await repo.CorrectIngredientUsageAsync(ownerId, corBase);
        Assert.True(ask.IsSuccess, $"cor ask failed: {ask.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.ConfirmationRequired, ask.Value!.Status);
        Assert.True(ask.Value.RequiresTargetPlanClarification);
        Assert.True(ask.Value.TargetPlanClarification!.IsSiblingPool);
        Assert.Equal(10m, ask.Value.TargetPlanClarification.RemainingShortageAmount);
        Assert.Equal(2, ask.Value.TargetPlanClarification.CandidateSiblingLines.Count);

        // Choose sibB (15g) -> preview -> commit -> sibA=25, sibB=5, fut=0
        var corB = corBase with
        {
            ExplicitSiblingLineChoices = [new(pool, sibBLineId)],
        };
        var prevRes = await repo.CorrectIngredientUsageAsync(ownerId, corB);
        Assert.True(prevRes.IsSuccess, $"cor preview failed: {prevRes.Error}");
        var preview = prevRes.Value!.ReservationImpactPreview!;
        Assert.Single(preview.ResolvedSiblingChoices, c => c.PlanIngredientId == sibBLineId);

        ctx.Current = new BrewSessionUsageConfirmation(
            ownerId,
            "CorrectBrewIngredientUsage",
            "cor-sib-70",
            sessionId,
            preview.PreviewHash,
            preview.IssuedAtUtc,
            preview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x73, 32).ToArray()
        );
        var committed = await repo.CorrectIngredientUsageAsync(
            ownerId,
            corB with
            {
                ConfirmedPreviewHash = preview.PreviewHash,
            }
        );
        Assert.True(committed.IsSuccess, $"cor commit failed: {committed.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, committed.Value!.Status);
        Assert.Equal(25m, sibA.ReservedAmount);
        Assert.Equal(5m, sibB.ReservedAmount);
        Assert.Equal(0m, fut.ReservedAmount);
    }
}
