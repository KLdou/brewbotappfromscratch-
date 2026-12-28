using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionUsageWriteReplayTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid otherOwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    private static readonly Guid planId = Guid.Parse("77777777-7777-7777-7777-777777777701");
    private static readonly Guid otherPlanId = Guid.Parse("77777777-7777-7777-7777-777777777709");
    private static readonly Guid revisionId = Guid.Parse("77777777-7777-7777-7777-777777777702");
    private static readonly Guid otherRevisionId = Guid.Parse(
        "77777777-7777-7777-7777-777777777708"
    );
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly Guid canonicalHopId = Guid.Parse(
        "eeeeeeee-eeee-eeee-eeee-eeeeeeeeeee1"
    );
    private static readonly Guid planIngId = Guid.Parse("99999999-9999-9999-9999-999999999901");
    private static readonly Guid packageId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc1");
    private static readonly Guid package2Id = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc2");
    private static readonly DateTimeOffset fixedNow = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly string validHash = new('a', 64);
    private static readonly string otherHash = new('b', 64);

    [Fact]
    public async Task Boundary_guards_reject_null_deps_empty_owner_and_cancellation()
    {
        var uow = new UsageCapturingUnitOfWork();
        var db = CreateDummyDbContext(fixedNow);
        var recalc = new NoOpAutoRecalculator();
        var time = new FixedTimeProvider(fixedNow);

        Assert.Throws<ArgumentNullException>(() =>
            new BrewSessionUsageWriteRepository(null!, db, recalc, time)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewSessionUsageWriteRepository(uow, null!, recalc, time)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewSessionUsageWriteRepository(uow, db, null!, time)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewSessionUsageWriteRepository(uow, db, recalc, null!)
        );

        var repo = new BrewSessionUsageWriteRepository(uow, db, recalc, time);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var cmd = CreateRecordCmd("k1", 20m);
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.RecordIngredientUsageAsync(ownerId, cmd, cts.Token)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.RecordIngredientUsageAsync(Guid.Empty, cmd)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.RecordIngredientUsageAsync(ownerId, null!)
        );
    }

    [Fact]
    public async Task RecordIngredientUsageAsync_tracked_enforces_lock_order_two_phase_fk_fulfills_own_reservation_and_replays()
    {
        var capturedLocks = new List<long>();
        var uow = new UsageCapturingUnitOfWork();
        SeedSessionAndPlan(uow, "Brewing");
        SeedPackage(uow, packageId, "Magnum", canonicalHopId, 100m, "g", "Hop", alphaAcid: null);

        var ownRes = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = revisionId,
            PlanIngredientId = planIngId,
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 20m,
            RequiredUnit = "g",
            FulfilledAmount = 0m,
            ReservedAmount = 20m,
            Status = "Active",
            ConcurrencyVersion = 1L,
        };
        uow.Reservations.Add(ownRes);

        var db = CreateDummyDbContext(fixedNow, capturedLocks);
        var repo = new BrewSessionUsageWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );

        var cmd = CreateRecordCmd("rec-1", 20m, planIngredientId: planIngId);
        var result = await repo.RecordIngredientUsageAsync(ownerId, cmd);

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, result.Value!.Status);
        Assert.False(result.Value.WasReplayed);
        Assert.Equal(80m, result.Value.RemainingPackageAmount);
        Assert.Equal(-20m, result.Value.StockDeltaAmount);
        Assert.Equal("Fulfilled", ownRes.Status);
        Assert.Equal(20m, ownRes.FulfilledAmount);
        Assert.Equal(0m, ownRes.ReservedAmount);

        // Two-phase FK: SaveChanges called twice; on phase 1 CurrentRevisionId was null
        Assert.Equal(2, uow.SaveChangesCallCount);
        Assert.Single(uow.Usages);
        Assert.NotNull(uow.Usages[0].CurrentRevisionId);
        Assert.Single(uow.Transactions);
        Assert.Equal("BrewUsage", uow.Transactions[0].Kind);
        Assert.Equal(-20m, uow.Transactions[0].AmountDelta);
        Assert.Single(uow.Allocations);
        Assert.Equal("StockEffect", uow.Allocations[0].Kind);

        // Warning for unknown hop alpha acid
        Assert.Contains(result.Value.Warnings, w => w.Code == "UnknownHopAlphaAcid");

        // Lock order: Idempotency -> OwnerStock -> OwnerPlan -> OwnerSession
        Assert.Equal(4, capturedLocks.Count);
        Assert.Equal(
            InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "rec-1"),
            capturedLocks[0]
        );
        Assert.Equal(InventoryWriteLocks.ComputeOwnerStockLockKey(ownerId), capturedLocks[1]);
        Assert.Equal(BrewSessionWriteLocks.ComputeOwnerSessionLockKey(ownerId), capturedLocks[3]);

        // Idempotent replay with same hash
        var replay = await repo.RecordIngredientUsageAsync(ownerId, cmd);
        Assert.True(replay.IsSuccess);
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(result.Value.OperationId, replay.Value.OperationId);
        Assert.Single(uow.Transactions);

        // Conflicting hash on same IdempotencyKey
        var conflict = await repo.RecordIngredientUsageAsync(
            ownerId,
            cmd with
            {
                RequestHash = otherHash,
            }
        );
        Assert.False(conflict.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, conflict.Error!.Kind);
        Assert.Equal("IdempotencyKey", conflict.Error.Field);
        Assert.True(uow.LastTransaction!.RolledBackCleanly);
    }

    [Fact]
    public async Task RecordIngredientUsageAsync_shortage_and_cross_plan_gates_rollback_cleanly_then_commit_when_confirmed()
    {
        var uow = new UsageCapturingUnitOfWork();
        SeedSessionAndPlan(uow, "Brewing");
        SeedPackage(uow, packageId, "Pilsner", canonicalHopId, 100m, "g", "Malt");

        // Other plan reserves 80g
        uow.Plans.Add(
            new BrewPlanRow
            {
                Id = otherPlanId,
                UserId = ownerId,
                CurrentRevisionId = otherRevisionId,
                ScheduledAt = fixedNow.AddDays(5),
                Status = "Planned",
            }
        );
        uow.PlanRevisions.Add(
            new BrewPlanRevisionRow
            {
                Id = otherRevisionId,
                UserId = ownerId,
                BrewPlanId = otherPlanId,
                RevisionNumber = 1,
                NameSnapshot = "Future Pilsner",
                TargetVolumeMl = 25000m,
                TargetVolumeBasis = "IntoFermenter",
            }
        );
        var otherRes = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = otherPlanId,
            PlanRevisionId = otherRevisionId,
            PlanIngredientId = Guid.NewGuid(),
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 80m,
            RequiredUnit = "g",
            FulfilledAmount = 0m,
            ReservedAmount = 80m,
            Status = "Active",
            ConcurrencyVersion = 1L,
        };
        uow.Reservations.Add(otherRes);

        var db = CreateDummyDbContext(fixedNow);
        var confirmationCtx = new MutableUsageConfirmationContext();
        var repo = new BrewSessionUsageWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow),
            confirmationCtx
        );

        // 1. Physical shortage (150 > 100) -> InsufficientPhysicalStock + RollbackCleanAsync
        var shortage = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd("short-1", 150m)
        );
        Assert.True(shortage.IsSuccess);
        Assert.Equal(
            BrewIngredientUsageOperationStatus.InsufficientPhysicalStock,
            shortage.Value!.Status
        );
        Assert.Equal(50m, shortage.Value.MissingPhysicalAmount);
        Assert.True(uow.LastTransaction!.RolledBackCleanly);

        // 2. Cross-plan impact (50g out of 100g leaves 50g for 80g reserve -> 30g impact) -> ConfirmationRequired
        var unconfirmed = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd("cross-1", 50m, confirmCrossPlan: false)
        );
        Assert.True(unconfirmed.IsSuccess);
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            unconfirmed.Value!.Status
        );
        Assert.True(unconfirmed.Value.RequiresCrossPlanConfirmation);
        Assert.Equal(otherPlanId, unconfirmed.Value.ProposedAffectedPlanId);
        var impactDto = Assert.Single(unconfirmed.Value.AffectedPlans);
        Assert.Equal(30m, impactDto.ProposedReductionAmount);
        Assert.Equal(30m, impactDto.ResultingDeficitAmount);
        Assert.NotNull(unconfirmed.Value.ReservationImpactPreview);
        Assert.True(uow.LastTransaction.RolledBackCleanly);

        // 3. Confirmed with trusted proof -> commits, keeps otherRes Active with Reserved=50, adds OperationPlanImpactRow
        var preview = unconfirmed.Value.ReservationImpactPreview!;
        confirmationCtx.Current = new BrewSessionUsageConfirmation(
            ownerId,
            "RecordBrewIngredientUsage",
            "cross-1",
            sessionId,
            preview.PreviewHash,
            preview.IssuedAtUtc,
            preview.ExpiresAtUtc,
            fixedNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x42, 32).ToArray()
        );
        var confirmed = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd("cross-1", 50m, confirmCrossPlan: true) with
            {
                ConfirmedPreviewHash = preview.PreviewHash,
            }
        );
        Assert.True(confirmed.IsSuccess, $"Confirmed record failed: {confirmed.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, confirmed.Value!.Status);
        Assert.Equal("Active", otherRes.Status);
        Assert.Equal(50m, otherRes.ReservedAmount);
        Assert.Single(uow.PlanImpacts);
        Assert.Equal(30m, uow.PlanImpacts[0].ReservedReduction);
        Assert.Equal(30m, uow.PlanImpacts[0].ResultingDeficit);
    }

    [Fact]
    public async Task CorrectIngredientUsageAsync_handles_example_e_and_package_swap_and_terminal_gate()
    {
        var uow = new UsageCapturingUnitOfWork();
        SeedSessionAndPlan(uow, "Completed");
        SeedPackage(uow, packageId, "Magnum A", canonicalHopId, 80m, "g", "Hop", alphaAcid: 12m);
        SeedPackage(uow, package2Id, "Magnum B", canonicalHopId, 100m, "g", "Hop", alphaAcid: 14m);

        var usageId = Guid.NewGuid();
        var revId = Guid.NewGuid();
        var origTxId = Guid.NewGuid();
        var origOpId = Guid.NewGuid();

        uow.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = usageId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                InventoryItemId = packageId,
                CanonicalIngredientId = canonicalHopId,
                StockMode = "Tracked",
                CurrentRevisionId = revId,
                ConcurrencyVersion = 1L,
            }
        );
        uow.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                UsageId = usageId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = origOpId,
                OriginalName = "Magnum A",
                CanonicalAtUseId = canonicalHopId,
                Amount = 20m,
                Unit = "g",
                IngredientKind = "Hop",
                AlphaAcidPercent = 12m,
                IsVoid = false,
            }
        );
        uow.Transactions.Add(
            new InventoryTransactionRow
            {
                Id = origTxId,
                UserId = ownerId,
                InventoryItemId = packageId,
                OperationId = origOpId,
                LineNumber = 0,
                Kind = "BrewUsage",
                AmountDelta = -20m,
                Reason = "Brew session usage: Magnum A",
                CreatedAt = fixedNow.AddMinutes(-10),
            }
        );
        uow.Allocations.Add(
            new UsageLedgerAllocationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                UsageId = usageId,
                InventoryItemId = packageId,
                TransactionId = origTxId,
                OperationId = origOpId,
                LineNumber = 0,
                ConsumedDelta = 20m,
                Kind = "StockEffect",
                CreatedAt = fixedNow.AddMinutes(-10),
            }
        );

        var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewSessionUsageWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );

        // 1. Terminal session gate without confirmation
        var gated = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("corr-gate", usageId, newAmount: 15m, confirmTerminal: false)
        );
        Assert.Equal(BrewIngredientUsageOperationStatus.ConfirmationRequired, gated.Value!.Status);
        Assert.True(gated.Value.RequiresTerminalSessionConfirmation);
        Assert.True(uow.LastTransaction!.RolledBackCleanly);

        // 2. Confirmed Example E: 20g -> 15g returns 5g to packageA, preserves Completed status
        var exampleE = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd(
                "corr-e",
                usageId,
                newAmount: 15m,
                reason: "Actually used 15g",
                confirmTerminal: true
            )
        );
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, exampleE.Value!.Status);
        Assert.Equal("Completed", exampleE.Value.SessionStatus);
        Assert.Equal(85m, exampleE.Value.RemainingPackageAmount);
        Assert.Equal(5m, exampleE.Value.StockDeltaAmount);
        Assert.Equal(2, exampleE.Value.Usage!.RevisionNumber);

        // 3. Package swap: void old usage (returns remaining 15g to packageA -> 100g) + deduct 15g from packageB (-> 85g)
        var swap = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd(
                "corr-swap",
                usageId,
                replacementPackageId: package2Id,
                confirmTerminal: true,
                expectedSessionVersion: 2L
            )
        );
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, swap.Value!.Status);
        Assert.Equal(usageId, swap.Value.VoidedUsageId);
        Assert.Equal(package2Id, swap.Value.InventoryItemId);
        Assert.Equal(85m, swap.Value.RemainingPackageAmount);
        Assert.Equal(100m, uow.Packages.Single(p => p.Id == packageId).CurrentAmount);
        Assert.Equal(85m, uow.Packages.Single(p => p.Id == package2Id).CurrentAmount);
    }

    [Fact]
    public async Task AssociateStandaloneTransactionAsync_and_subsequent_void_never_mutate_or_return_stock()
    {
        var uow = new UsageCapturingUnitOfWork();
        SeedSessionAndPlan(uow, "Brewing");
        SeedPackage(uow, packageId, "Dextrose", null, 500m, "g", "Adjunct");

        var standaloneTxId = Guid.NewGuid();
        uow.Transactions.Add(
            new InventoryTransactionRow
            {
                Id = standaloneTxId,
                UserId = ownerId,
                InventoryItemId = packageId,
                OperationId = Guid.NewGuid(),
                LineNumber = 0,
                Kind = "Waste",
                AmountDelta = -100m,
                Reason = "Used earlier",
                OccurredAt = fixedNow.AddHours(-1),
                CreatedAt = fixedNow.AddHours(-1),
            }
        );

        var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewSessionUsageWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );

        // 1. Preview gate when ConfirmAssociation = false
        var preview = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "assoc-1",
                validHash,
                sessionId,
                1L,
                standaloneTxId,
                60m,
                null,
                null,
                ConfirmAssociation: false,
                ConfirmTerminalSessionMutation: false
            )
        );
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            preview.Value!.Status
        );
        Assert.True(preview.Value.RequiresAssociationConfirmation);
        Assert.Equal(100m, preview.Value.AssociationPreview!.RemainingAllocatableAmount);
        Assert.True(uow.LastTransaction!.RolledBackCleanly);

        // 2. Confirmed association -> creates Associate allocation, stock stays 500m, tx count stays 1
        var associated = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "assoc-2",
                validHash,
                sessionId,
                1L,
                standaloneTxId,
                60m,
                null,
                "Linked to boil",
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: false
            )
        );
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, associated.Value!.Status);
        Assert.Equal(0m, associated.Value.StockDeltaAmount);
        Assert.Equal(500m, uow.Packages.Single().CurrentAmount);
        Assert.Single(uow.Transactions);
        var assocAlloc = Assert.Single(uow.Allocations);
        Assert.Equal("Associate", assocAlloc.Kind);
        Assert.Equal(60m, assocAlloc.ConsumedDelta);

        // 3. Voiding that usage emits ReverseAssociation and NEVER returns stock
        var voided = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd(
                "void-assoc",
                associated.Value.Usage!.UsageId,
                voidUsage: true,
                expectedSessionVersion: 2L
            )
        );
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, voided.Value!.Status);
        Assert.Equal(500m, uow.Packages.Single().CurrentAmount);
        Assert.Single(uow.Transactions);
        var reverseAlloc = uow.Allocations.Last();
        Assert.Equal("ReverseAssociation", reverseAlloc.Kind);
        Assert.Equal(assocAlloc.Id, reverseAlloc.ReversesId);
        Assert.Equal(-60m, reverseAlloc.ConsumedDelta);
    }

    [Fact]
    public async Task AssociateStandaloneTransactionAsync_replay_preserves_original_full_preview_after_subsequent_allocation()
    {
        var uow = new UsageCapturingUnitOfWork();
        SeedSessionAndPlan(uow, "Brewing");
        SeedPackage(uow, packageId, "Dextrose", null, 500m, "g", "Adjunct");

        var txOccurredAt = fixedNow.AddHours(-1);
        var standaloneTxId = Guid.NewGuid();
        uow.Transactions.Add(
            new InventoryTransactionRow
            {
                Id = standaloneTxId,
                UserId = ownerId,
                InventoryItemId = packageId,
                OperationId = Guid.NewGuid(),
                LineNumber = 0,
                Kind = "Waste",
                AmountDelta = -100m,
                Reason = "Used earlier",
                OccurredAt = txOccurredAt,
                CreatedAt = txOccurredAt,
            }
        );

        var recalc = new NoOpAutoRecalculator();
        var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewSessionUsageWriteRepository(
            uow,
            db,
            recalc,
            new FixedTimeProvider(fixedNow)
        );

        var firstCmd = new PreparedAssociateBrewUsageTransaction(
            "assoc-bre06-1",
            validHash,
            sessionId,
            1L,
            standaloneTxId,
            60m,
            null,
            "First 60g",
            ConfirmAssociation: true,
            ConfirmTerminalSessionMutation: false
        );
        var first = await repo.AssociateStandaloneTransactionAsync(ownerId, firstCmd);
        Assert.True(first.IsSuccess, $"First associate failed: {first.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, first.Value!.Status);
        var origPreview = first.Value.AssociationPreview!;
        Assert.Equal(standaloneTxId, origPreview.InventoryTransactionId);
        Assert.Equal(packageId, origPreview.InventoryItemId);
        Assert.Equal("Dextrose", origPreview.PackageOriginalName);
        Assert.Equal("Waste", origPreview.TransactionKind);
        Assert.Equal(100m, origPreview.TotalOutgoingAmount);
        Assert.Equal(0m, origPreview.AlreadyAllocatedAmount);
        Assert.Equal(100m, origPreview.RemainingAllocatableAmount);
        Assert.Equal("g", origPreview.Unit);
        Assert.Equal(txOccurredAt, origPreview.OccurredAt);

        // Second allocation under a different key moves live alreadyAllocated to 60 and remaining to 40
        var secondCmd = new PreparedAssociateBrewUsageTransaction(
            "assoc-bre06-2",
            validHash,
            sessionId,
            2L,
            standaloneTxId,
            20m,
            null,
            "Second 20g",
            ConfirmAssociation: true,
            ConfirmTerminalSessionMutation: false
        );
        var second = await repo.AssociateStandaloneTransactionAsync(ownerId, secondCmd);
        Assert.True(second.IsSuccess, $"Second associate failed: {second.Error}");
        Assert.Equal(60m, second.Value!.AssociationPreview!.AlreadyAllocatedAmount);
        Assert.Equal(40m, second.Value.AssociationPreview.RemainingAllocatableAmount);

        var saveCountBeforeReplay = uow.SaveChangesCallCount;
        var recalcCountBeforeReplay = recalc.CallCount;
        var usageCountBeforeReplay = uow.Usages.Count;
        var revCountBeforeReplay = uow.UsageRevisions.Count;
        var allocCountBeforeReplay = uow.Allocations.Count;
        var txCountBeforeReplay = uow.Transactions.Count;
        var auditCountBeforeReplay = uow.Audits.Count;
        var eventCountBeforeReplay = uow.Events.Count;

        // Verify persisted audit uses schemaVersion 2 with all 9 preview fields
        var firstAuditId = uow.Audits.Single(a => a.OperationId == first.Value.OperationId).Id;
        using (var storedDoc = JsonDocument.Parse(uow.GetCapturedAuditJson(firstAuditId)))
        {
            Assert.Equal(2, storedDoc.RootElement.GetProperty("schemaVersion").GetInt32());
            Assert.True(storedDoc.RootElement.TryGetProperty("associationPreview", out var pEl));
            Assert.Equal(JsonValueKind.Object, pEl.ValueKind);
            Assert.Equal("0", pEl.GetProperty("alreadyAllocatedAmount").GetString());
            Assert.Equal("100", pEl.GetProperty("remainingAllocatableAmount").GetString());
        }

        // Replay first command with original session version -> exact original preview & usage, zero writes/recalcs
        var replay = await repo.AssociateStandaloneTransactionAsync(ownerId, firstCmd);
        Assert.True(replay.IsSuccess, $"Replay failed: {replay.Error}");
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(first.Value.OperationId, replay.Value.OperationId);
        Assert.Equal(first.Value.Usage, replay.Value.Usage);
        Assert.Equal(origPreview, replay.Value.AssociationPreview);
        Assert.Equal(saveCountBeforeReplay, uow.SaveChangesCallCount);
        Assert.Equal(recalcCountBeforeReplay, recalc.CallCount);
        Assert.Equal(usageCountBeforeReplay, uow.Usages.Count);
        Assert.Equal(revCountBeforeReplay, uow.UsageRevisions.Count);
        Assert.Equal(allocCountBeforeReplay, uow.Allocations.Count);
        Assert.Equal(txCountBeforeReplay, uow.Transactions.Count);
        Assert.Equal(auditCountBeforeReplay, uow.Audits.Count);
        Assert.Equal(eventCountBeforeReplay, uow.Events.Count);
        Assert.Equal(500m, uow.Packages.Single().CurrentAmount);
        Assert.True(uow.LastTransaction!.RolledBackCleanly);
    }

    [Fact]
    public async Task Replay_fails_closed_as_InvalidData_without_exception_or_writes_on_malformed_or_non_committed_audits()
    {
        var uow = new UsageCapturingUnitOfWork();
        SeedSessionAndPlan(uow, "Brewing");
        SeedPackage(uow, packageId, "Magnum", canonicalHopId, 100m, "g", "Hop", alphaAcid: 10m);

        var recalc = new NoOpAutoRecalculator();
        var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewSessionUsageWriteRepository(
            uow,
            db,
            recalc,
            new FixedTimeProvider(fixedNow)
        );

        var cmd = CreateRecordCmd("rec-bad-audit", 10m);
        var committed = await repo.RecordIngredientUsageAsync(ownerId, cmd);
        Assert.True(committed.IsSuccess);
        var auditId = uow.Audits.Single(a => a.OperationId == committed.Value!.OperationId).Id;
        var originalJson = uow.GetCapturedAuditJson(auditId);

        var corruptMutations = new Func<string, string>[]
        {
            _ => "[]",
            json => ReplaceRootProperty(json, "schemaVersion", "3"),
            json => ReplaceRootProperty(json, "status", "0"),
            json => ReplaceRootProperty(json, "status", "\"0\""),
            json => ReplaceRootProperty(json, "status", "\"ConfirmationRequired\""),
            json => ReplaceRootProperty(json, "associationPreview", "{}"),
            RemoveAssociationPreview,
        };

        foreach (var mutate in corruptMutations)
        {
            uow.SetCapturedAuditJson(auditId, mutate(originalJson));
            var saveBefore = uow.SaveChangesCallCount;
            var recalcBefore = recalc.CallCount;

            var replay = await repo.RecordIngredientUsageAsync(ownerId, cmd);
            Assert.False(replay.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, replay.Error!.Kind);
            Assert.Equal("IdempotencyKey", replay.Error.Field);
            Assert.Equal(saveBefore, uow.SaveChangesCallCount);
            Assert.Equal(recalcBefore, recalc.CallCount);
            Assert.True(uow.LastTransaction!.RolledBackCleanly);
        }

        // Legacy v1 fixture (no associationPreview property) remains replayable
        uow.SetCapturedAuditJson(
            auditId,
            RemoveAssociationPreview(ReplaceRootProperty(originalJson, "schemaVersion", "1"))
        );
        var legacyReplay = await repo.RecordIngredientUsageAsync(ownerId, cmd);
        Assert.True(legacyReplay.IsSuccess, $"Legacy v1 replay failed: {legacyReplay.Error}");
        Assert.True(legacyReplay.Value!.WasReplayed);
        Assert.Null(legacyReplay.Value.AssociationPreview);
        Assert.Equal(committed.Value!.Usage, legacyReplay.Value.Usage);
    }

    [Fact]
    public async Task Legacy_v1_associate_replay_returns_null_preview_without_synthesizing_from_live_state()
    {
        var uow = new UsageCapturingUnitOfWork();
        SeedSessionAndPlan(uow, "Brewing");
        SeedPackage(uow, packageId, "Dextrose", null, 500m, "g", "Adjunct");

        var standaloneTxId = Guid.NewGuid();
        uow.Transactions.Add(
            new InventoryTransactionRow
            {
                Id = standaloneTxId,
                UserId = ownerId,
                InventoryItemId = packageId,
                OperationId = Guid.NewGuid(),
                LineNumber = 0,
                Kind = "Waste",
                AmountDelta = -100m,
                Reason = "Used earlier",
                OccurredAt = fixedNow.AddHours(-1),
                CreatedAt = fixedNow.AddHours(-1),
            }
        );

        var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewSessionUsageWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );

        var cmd = new PreparedAssociateBrewUsageTransaction(
            "assoc-v1-legacy",
            validHash,
            sessionId,
            1L,
            standaloneTxId,
            40m,
            null,
            "Legacy associate",
            ConfirmAssociation: true,
            ConfirmTerminalSessionMutation: false
        );
        var committed = await repo.AssociateStandaloneTransactionAsync(ownerId, cmd);
        Assert.True(committed.IsSuccess);
        var auditId = uow.Audits.Single(a => a.OperationId == committed.Value!.OperationId).Id;
        var v1Json = RemoveAssociationPreview(
            ReplaceRootProperty(uow.GetCapturedAuditJson(auditId), "schemaVersion", "1")
        );
        uow.SetCapturedAuditJson(auditId, v1Json);

        var replay = await repo.AssociateStandaloneTransactionAsync(ownerId, cmd);
        Assert.True(replay.IsSuccess, $"Legacy v1 associate replay failed: {replay.Error}");
        Assert.True(replay.Value!.WasReplayed);
        Assert.Null(replay.Value.AssociationPreview);
        Assert.Equal(committed.Value!.Usage, replay.Value.Usage);
        Assert.True(uow.LastTransaction!.RolledBackCleanly);
    }

    [Theory]
    [InlineData("transactionId")]
    [InlineData("amount")]
    public async Task AssociateStandaloneTransactionAsync_v2_replay_rejects_mismatched_transaction_id_or_amount_without_writes(
        string mutationKind
    )
    {
        var uow = new UsageCapturingUnitOfWork();
        SeedSessionAndPlan(uow, "Brewing");
        SeedPackage(uow, packageId, "Dextrose", null, 500m, "g", "Adjunct");

        var standaloneTxId = Guid.NewGuid();
        var otherTxId = Guid.NewGuid();
        uow.Transactions.Add(
            new InventoryTransactionRow
            {
                Id = standaloneTxId,
                UserId = ownerId,
                InventoryItemId = packageId,
                OperationId = Guid.NewGuid(),
                LineNumber = 0,
                Kind = "Waste",
                AmountDelta = -100m,
                Reason = "Used earlier",
                OccurredAt = fixedNow.AddHours(-1),
                CreatedAt = fixedNow.AddHours(-1),
            }
        );

        var recalc = new NoOpAutoRecalculator();
        var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewSessionUsageWriteRepository(
            uow,
            db,
            recalc,
            new FixedTimeProvider(fixedNow)
        );

        var cmd = new PreparedAssociateBrewUsageTransaction(
            $"assoc-v2-mismatch-{mutationKind}",
            validHash,
            sessionId,
            1L,
            standaloneTxId,
            60m,
            null,
            "Associate 60g",
            ConfirmAssociation: true,
            ConfirmTerminalSessionMutation: false
        );
        var committed = await repo.AssociateStandaloneTransactionAsync(ownerId, cmd);
        Assert.True(committed.IsSuccess, $"Initial associate failed: {committed.Error}");

        var auditId = uow.Audits.Single(a => a.OperationId == committed.Value!.OperationId).Id;
        var originalJson = uow.GetCapturedAuditJson(auditId);
        var mutatedJson = mutationKind switch
        {
            "transactionId" => ReplaceNestedProperty(
                originalJson,
                "associationPreview",
                "inventoryTransactionId",
                $"\"{otherTxId:D}\""
            ),
            "amount" => ReplaceNestedProperty(originalJson, "usage", "amount", "\"59\""),
            _ => throw new ArgumentOutOfRangeException(nameof(mutationKind)),
        };
        uow.SetCapturedAuditJson(auditId, mutatedJson);

        var saveBefore = uow.SaveChangesCallCount;
        var recalcBefore = recalc.CallCount;
        var usageCountBefore = uow.Usages.Count;
        var revCountBefore = uow.UsageRevisions.Count;
        var allocCountBefore = uow.Allocations.Count;
        var txCountBefore = uow.Transactions.Count;
        var auditCountBefore = uow.Audits.Count;
        var eventCountBefore = uow.Events.Count;
        var sessionVerBefore = uow.Sessions.Single().ConcurrencyVersion;
        var pkgBefore = uow.Packages.Single();
        var pkgAmountBefore = pkgBefore.CurrentAmount;
        var pkgVerBefore = pkgBefore.ConcurrencyVersion;

        var replay = await repo.AssociateStandaloneTransactionAsync(ownerId, cmd);

        Assert.False(replay.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, replay.Error!.Kind);
        Assert.Equal("IdempotencyKey", replay.Error.Field);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
        Assert.Equal(saveBefore, uow.SaveChangesCallCount);
        Assert.Equal(recalcBefore, recalc.CallCount);
        Assert.Equal(usageCountBefore, uow.Usages.Count);
        Assert.Equal(revCountBefore, uow.UsageRevisions.Count);
        Assert.Equal(allocCountBefore, uow.Allocations.Count);
        Assert.Equal(txCountBefore, uow.Transactions.Count);
        Assert.Equal(auditCountBefore, uow.Audits.Count);
        Assert.Equal(eventCountBefore, uow.Events.Count);
        Assert.Equal(sessionVerBefore, uow.Sessions.Single().ConcurrencyVersion);
        Assert.Equal(pkgAmountBefore, uow.Packages.Single().CurrentAmount);
        Assert.Equal(pkgVerBefore, uow.Packages.Single().ConcurrencyVersion);

        // Hash mismatch on the same key must still return Conflict/IdempotencyKey.
        var conflict = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            cmd with
            {
                RequestHash = new string('b', 64),
            }
        );
        Assert.False(conflict.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, conflict.Error!.Kind);
        Assert.Equal("IdempotencyKey", conflict.Error.Field);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
        Assert.Equal(saveBefore, uow.SaveChangesCallCount);
    }

    private static string ReplaceNestedProperty(
        string json,
        string parentPropertyName,
        string childPropertyName,
        string rawJsonValue
    )
    {
        using var doc = JsonDocument.Parse(json);
        using var ms = new MemoryStream();
        using (var writer = new Utf8JsonWriter(ms))
        {
            writer.WriteStartObject();
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Name == parentPropertyName && prop.Value.ValueKind == JsonValueKind.Object)
                {
                    writer.WritePropertyName(parentPropertyName);
                    writer.WriteStartObject();
                    var replaced = false;
                    foreach (var child in prop.Value.EnumerateObject())
                    {
                        if (child.Name == childPropertyName)
                        {
                            writer.WritePropertyName(childPropertyName);
                            using var valDoc = JsonDocument.Parse(rawJsonValue);
                            valDoc.RootElement.WriteTo(writer);
                            replaced = true;
                        }
                        else
                        {
                            child.WriteTo(writer);
                        }
                    }

                    if (!replaced)
                    {
                        writer.WritePropertyName(childPropertyName);
                        using var valDoc = JsonDocument.Parse(rawJsonValue);
                        valDoc.RootElement.WriteTo(writer);
                    }

                    writer.WriteEndObject();
                }
                else
                {
                    prop.WriteTo(writer);
                }
            }

            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(ms.ToArray());
    }

    private static string ReplaceRootProperty(string json, string propertyName, string rawJsonValue)
    {
        using var doc = JsonDocument.Parse(json);
        using var ms = new MemoryStream();
        using (var writer = new Utf8JsonWriter(ms))
        {
            writer.WriteStartObject();
            var replaced = false;
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Name == propertyName)
                {
                    writer.WritePropertyName(propertyName);
                    using var valDoc = JsonDocument.Parse(rawJsonValue);
                    valDoc.RootElement.WriteTo(writer);
                    replaced = true;
                }
                else
                {
                    prop.WriteTo(writer);
                }
            }

            if (!replaced)
            {
                writer.WritePropertyName(propertyName);
                using var valDoc = JsonDocument.Parse(rawJsonValue);
                valDoc.RootElement.WriteTo(writer);
            }

            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(ms.ToArray());
    }

    private static string RemoveAssociationPreview(string json)
    {
        using var doc = JsonDocument.Parse(json);
        using var ms = new MemoryStream();
        using (var writer = new Utf8JsonWriter(ms))
        {
            writer.WriteStartObject();
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Name != "associationPreview")
                {
                    prop.WriteTo(writer);
                }
            }

            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(ms.ToArray());
    }

    private static PreparedRecordBrewIngredientUsage CreateRecordCmd(
        string key,
        decimal amount,
        Guid? planIngredientId = null,
        bool confirmCrossPlan = false
    ) =>
        new(
            key,
            validHash,
            sessionId,
            1L,
            "Tracked",
            packageId,
            null,
            null,
            null,
            planIngredientId,
            amount,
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
            confirmCrossPlan,
            null,
            false
        );

    private static PreparedCorrectBrewIngredientUsage CreateCorrectCmd(
        string key,
        Guid usageId,
        decimal? newAmount = null,
        bool voidUsage = false,
        Guid? replacementPackageId = null,
        string? reason = null,
        bool confirmTerminal = false,
        long expectedSessionVersion = 1L
    ) =>
        new(
            key,
            validHash,
            sessionId,
            usageId,
            expectedSessionVersion,
            null,
            null,
            voidUsage,
            newAmount,
            replacementPackageId,
            null,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            reason,
            false,
            null,
            confirmTerminal
        );

    private static void SeedSessionAndPlan(UsageCapturingUnitOfWork uow, string status)
    {
        uow.Sessions.Add(
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                Status = status,
                StartedAt = fixedNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
        uow.PlanIngredients.Add(
            new BrewPlanIngredientRow
            {
                Id = planIngId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                CanonicalIngredientId = canonicalHopId,
                OriginalName = "Magnum",
                Amount = 20m,
                Unit = "g",
                StockMode = "Tracked",
                Stage = "Boil",
            }
        );
        uow.CanonicalIngredients.Add(
            new CanonicalIngredientRow
            {
                Id = canonicalHopId,
                CanonicalKey = "magnum",
                Kind = "Hop",
                Name = "Magnum",
                Aliases = [],
                DefaultStockMode = "Tracked",
            }
        );
    }

    private static void SeedPackage(
        UsageCapturingUnitOfWork uow,
        Guid id,
        string name,
        Guid? canonicalId,
        decimal amount,
        string unit,
        string kind,
        decimal? alphaAcid = null
    )
    {
        uow.Packages.Add(
            new InventoryItemRow
            {
                Id = id,
                UserId = ownerId,
                OriginalName = name,
                CanonicalIngredientId = canonicalId,
                InitialAmount = amount,
                CurrentAmount = amount,
                InitialUnit = unit,
                IngredientKind = kind,
                AlphaAcidPercent = alphaAcid,
                PackageState = "Open",
                ConcurrencyVersion = 1L,
            }
        );
    }

    private sealed class UsageCapturingUnitOfWork : IUnitOfWork
    {
        private readonly Dictionary<Guid, string> capturedAuditJson = [];

        public List<DomainOperationRow> Operations { get; } = [];
        public List<DomainAuditRow> Audits { get; } = [];
        public List<BrewSessionRow> Sessions { get; } = [];
        public List<BrewPlanRow> Plans { get; } = [];
        public List<BrewPlanRevisionRow> PlanRevisions { get; } = [];
        public List<BrewPlanIngredientRow> PlanIngredients { get; } = [];
        public List<BrewIngredientUsageRow> Usages { get; } = [];
        public List<BrewUsageRevisionRow> UsageRevisions { get; } = [];
        public List<UsageLedgerAllocationRow> Allocations { get; } = [];
        public List<BrewEventRow> Events { get; } = [];
        public List<InventoryItemRow> Packages { get; } = [];
        public List<InventoryTransactionRow> Transactions { get; } = [];
        public List<InventoryReservationRow> Reservations { get; } = [];
        public List<ReservationEventRow> ReservationEvents { get; } = [];
        public List<OperationPlanImpactRow> PlanImpacts { get; } = [];
        public List<InventoryValuationRow> Valuations { get; } = [];
        public List<IngredientStockPolicyRow> StockPolicies { get; } = [];
        public List<CanonicalIngredientRow> CanonicalIngredients { get; } = [];
        public int SaveChangesCallCount { get; private set; }
        public CapturingTransaction? LastTransaction { get; private set; }

        public string GetCapturedAuditJson(Guid auditId) => this.capturedAuditJson[auditId];

        public void SetCapturedAuditJson(Guid auditId, string json) =>
            this.capturedAuditJson[auditId] = json;

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (typeof(T) == typeof(DomainOperationRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<DomainOperationRow>(this.Operations);
            }

            if (typeof(T) == typeof(DomainAuditRow))
            {
                foreach (var audit in this.Audits)
                {
                    if (this.capturedAuditJson.TryGetValue(audit.Id, out var json))
                    {
                        audit.Details = JsonDocument.Parse(json);
                    }
                }

                return (IQueryable<T>)new TestAsyncEnumerable<DomainAuditRow>(this.Audits);
            }

            if (typeof(T) == typeof(BrewSessionRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewSessionRow>(this.Sessions);
            }

            if (typeof(T) == typeof(BrewPlanRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewPlanRow>(this.Plans);
            }

            if (typeof(T) == typeof(BrewPlanRevisionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewPlanRevisionRow>(this.PlanRevisions);
            }

            if (typeof(T) == typeof(BrewPlanIngredientRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewPlanIngredientRow>(this.PlanIngredients);
            }

            if (typeof(T) == typeof(BrewIngredientUsageRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewIngredientUsageRow>(this.Usages);
            }

            if (typeof(T) == typeof(BrewUsageRevisionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewUsageRevisionRow>(this.UsageRevisions);
            }

            if (typeof(T) == typeof(UsageLedgerAllocationRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<UsageLedgerAllocationRow>(this.Allocations);
            }

            if (typeof(T) == typeof(BrewEventRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewEventRow>(this.Events);
            }

            if (typeof(T) == typeof(InventoryItemRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<InventoryItemRow>(this.Packages);
            }

            if (typeof(T) == typeof(InventoryTransactionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<InventoryTransactionRow>(this.Transactions);
            }

            if (typeof(T) == typeof(InventoryReservationRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<InventoryReservationRow>(this.Reservations);
            }

            if (typeof(T) == typeof(ReservationEventRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<ReservationEventRow>(this.ReservationEvents);
            }

            if (typeof(T) == typeof(OperationPlanImpactRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<OperationPlanImpactRow>(this.PlanImpacts);
            }

            if (typeof(T) == typeof(InventoryValuationRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<InventoryValuationRow>(this.Valuations);
            }

            if (typeof(T) == typeof(IngredientStockPolicyRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<IngredientStockPolicyRow>(this.StockPolicies);
            }

            if (typeof(T) == typeof(CanonicalIngredientRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<CanonicalIngredientRow>(this.CanonicalIngredients);
            }

            throw new NotSupportedException($"Unexpected table {typeof(T).Name}");
        }

        public void Add<T>(T entity)
            where T : class
        {
            switch (entity)
            {
                case DomainOperationRow op:
                    this.Operations.Add(op);
                    break;
                case DomainAuditRow a:
                    this.Audits.Add(a);
                    break;
                case BrewIngredientUsageRow u:
                    this.Usages.Add(u);
                    break;
                case BrewUsageRevisionRow r:
                    this.UsageRevisions.Add(r);
                    break;
                case UsageLedgerAllocationRow al:
                    this.Allocations.Add(al);
                    break;
                case BrewEventRow ev:
                    this.Events.Add(ev);
                    break;
                case InventoryTransactionRow tx:
                    this.Transactions.Add(tx);
                    break;
                case ReservationEventRow re:
                    this.ReservationEvents.Add(re);
                    break;
                case OperationPlanImpactRow imp:
                    this.PlanImpacts.Add(imp);
                    break;
                default:
                    throw new NotSupportedException($"Unexpected entity {typeof(T).Name}");
            }
        }

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class
        {
            foreach (var entity in entities)
            {
                this.Add(entity);
            }
        }

        public void Remove<T>(T entity)
            where T : class => throw new NotSupportedException();

        public void RemoveRange<T>(IEnumerable<T> entities)
            where T : class => throw new NotSupportedException();

        public IRepository<T> GetRepository<T>()
            where T : class => throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            this.SaveChangesCallCount++;
            foreach (var audit in this.Audits)
            {
                if (!this.capturedAuditJson.ContainsKey(audit.Id) && audit.Details is not null)
                {
                    this.capturedAuditJson[audit.Id] = JsonSerializer.Serialize(
                        audit.Details.RootElement
                    );
                }
            }

            return Task.CompletedTask;
        }

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        )
        {
            var tx = new CapturingTransaction();
            this.LastTransaction = tx;
            return Task.FromResult<IUnitOfWorkTransaction>(tx);
        }

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class CapturingTransaction : IUnitOfWorkTransaction
    {
        public bool Committed { get; private set; }
        public bool RolledBackCleanly { get; private set; }

        public Task CommitAsync(CancellationToken cancellationToken = default)
        {
            this.Committed = true;
            return Task.CompletedTask;
        }

        public Task RollbackCleanAsync(CancellationToken cancellationToken = default)
        {
            this.RolledBackCleanly = true;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static BrewBotDbContext CreateDummyDbContext(
        DateTimeOffset now,
        List<long>? capturedLocks = null
    )
    {
        var conn = new SuppressDbConnection();
        var builder = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(conn)
            .AddInterceptors(new LockCaptureInterceptor(capturedLocks));
        return OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(builder.Options, new FixedTimeProvider(now))
        );
    }

    private sealed class LockCaptureInterceptor(List<long>? capturedLocks) : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (
                capturedLocks is not null
                && command.CommandText.Contains("pg_advisory_xact_lock", StringComparison.Ordinal)
                && command.Parameters.Count > 0
                && command.Parameters[0].Value is long lockKey
            )
            {
                capturedLocks.Add(lockKey);
            }

            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));
        }
    }

    private sealed class SuppressDbConnection : DbConnection
    {
        [AllowNull]
        public override string ConnectionString { get; set; } = string.Empty;
        public override string Database => "dummy";
        public override string DataSource => "dummy";
        public override string ServerVersion => "18.6";
        public override System.Data.ConnectionState State => System.Data.ConnectionState.Open;

        public override void ChangeDatabase(string databaseName) { }

        public override void Close() { }

        public override void Open() { }

        protected override DbTransaction BeginDbTransaction(
            System.Data.IsolationLevel isolationLevel
        ) => throw new NotSupportedException();

        protected override DbCommand CreateDbCommand() => new SuppressDbCommand(this);
    }

    private sealed class SuppressDbCommand(DbConnection connection) : DbCommand
    {
        private readonly SuppressParameterCollection parameters = new();

        [AllowNull]
        public override string CommandText { get; set; } = string.Empty;
        public override int CommandTimeout { get; set; }
        public override System.Data.CommandType CommandType { get; set; }
        public override bool DesignTimeVisible { get; set; }
        public override System.Data.UpdateRowSource UpdatedRowSource { get; set; }

        [AllowNull]
        protected override DbConnection DbConnection { get; set; } = connection;
        protected override DbParameterCollection DbParameterCollection => this.parameters;
        protected override DbTransaction? DbTransaction { get; set; }

        public override void Cancel() { }

        public override int ExecuteNonQuery() => 0;

        public override object? ExecuteScalar() => null;

        public override void Prepare() { }

        protected override DbParameter CreateDbParameter() => new SuppressDbParameter();

        protected override DbDataReader ExecuteDbDataReader(System.Data.CommandBehavior behavior) =>
            throw new NotSupportedException();
    }

    private sealed class SuppressDbParameter : DbParameter
    {
        public override System.Data.DbType DbType { get; set; }
        public override System.Data.ParameterDirection Direction { get; set; }
        public override bool IsNullable { get; set; }

        [AllowNull]
        public override string ParameterName { get; set; } = string.Empty;

        [AllowNull]
        public override string SourceColumn { get; set; } = string.Empty;
        public override object? Value { get; set; }
        public override bool SourceColumnNullMapping { get; set; }
        public override int Size { get; set; }

        public override void ResetDbType() { }
    }

    private sealed class SuppressParameterCollection : DbParameterCollection
    {
        private readonly List<object> items = [];
        public override int Count => this.items.Count;
        public override object SyncRoot => this.items;

        public override int Add(object value)
        {
            this.items.Add(value);
            return this.items.Count - 1;
        }

        public override void AddRange(Array values)
        {
            foreach (var v in values)
            {
                this.items.Add(v!);
            }
        }

        public override void Clear() => this.items.Clear();

        public override bool Contains(object value) => this.items.Contains(value);

        public override bool Contains(string value) => false;

        public override void CopyTo(Array array, int index) =>
            this.items.ToArray().CopyTo(array, index);

        public override System.Collections.IEnumerator GetEnumerator() =>
            this.items.GetEnumerator();

        public override int IndexOf(object value) => this.items.IndexOf(value);

        public override int IndexOf(string parameterName) => -1;

        public override void Insert(int index, object value) => this.items.Insert(index, value);

        public override void Remove(object value) => this.items.Remove(value);

        public override void RemoveAt(int index) => this.items.RemoveAt(index);

        public override void RemoveAt(string parameterName) { }

        protected override DbParameter GetParameter(int index) => (DbParameter)this.items[index];

        protected override DbParameter GetParameter(string parameterName) =>
            throw new NotSupportedException();

        protected override void SetParameter(int index, DbParameter value) =>
            this.items[index] = value;

        protected override void SetParameter(string parameterName, DbParameter value) { }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class MutableUsageConfirmationContext : IBrewSessionUsageConfirmationContext
    {
        public BrewSessionUsageConfirmation? Current { get; set; }
    }

    private sealed class NoOpAutoRecalculator : IBrewActualResultAutoRecalculator
    {
        public int CallCount { get; private set; }

        public Task<
            CommandResult<BrewActualResultAutoRecalculationResult>
        > ApplyAfterDomainFlushAsync(
            BrewSessionRow session,
            BrewActualResultWriteContext context,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            return Task.FromResult(
                CommandResult<BrewActualResultAutoRecalculationResult>.Success(
                    new BrewActualResultAutoRecalculationResult(null)
                )
            );
        }
    }
}
