using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed partial class BrewSessionUsageAutoRecalculationTests
{
    [Fact]
    public async Task Association_zero_delta_allows_0g_package_reverse_reassociate_and_replays_original_9_preview_fields()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        session.Packages.RemoveAll(p => p.Id == package2Id);
        var pkg = session.Packages.Single(p => p.Id == package1Id);
        pkg.CurrentAmount = 0m;
        pkg.ConcurrencyVersion = 7L;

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
            ReservedAmount = 0m,
            RequiredUnit = "g",
            Status = "Active",
            ConcurrencyVersion = 1L,
            UpdatedAt = baseNow,
        };
        session.Reservations.Add(ownRes);

        var txOccurredAt = baseNow.AddMinutes(-15);
        var txId = Guid.NewGuid();
        session.Transactions.Add(
            new InventoryTransactionRow
            {
                Id = txId,
                UserId = ownerId,
                InventoryItemId = package1Id,
                OperationId = Guid.NewGuid(),
                LineNumber = 0,
                Kind = "ManualAdjustment",
                AmountDelta = -20m,
                OccurredAt = txOccurredAt,
                CreatedAt = baseNow.AddMinutes(-10),
            }
        );

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRecordImpactRepo(
            session,
            db,
            new TestUsageConfirmationContext(),
            new MutableTimeProvider(baseNow)
        );

        // 1. Preview first 15g (unconfirmed) => zero writes, exact 9 preview fields
        var cmd15 = new PreparedAssociateBrewUsageTransaction(
            "a0-15",
            validHash,
            sessionId,
            1L,
            txId,
            15m,
            planIngId,
            "first portion",
            ConfirmAssociation: false,
            ConfirmTerminalSessionMutation: false,
            OutsidePlan: false
        );
        var preview15 = await repo.AssociateStandaloneTransactionAsync(ownerId, cmd15);
        Assert.True(preview15.IsSuccess, $"preview15 failed: {preview15.Error}");
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            preview15.Value!.Status
        );
        Assert.True(preview15.Value.RequiresAssociationConfirmation);
        var p1 = preview15.Value.AssociationPreview!;
        Assert.Equal(txId, p1.InventoryTransactionId);
        Assert.Equal(package1Id, p1.InventoryItemId);
        Assert.Equal("Cascade A", p1.PackageOriginalName);
        Assert.Equal("ManualAdjustment", p1.TransactionKind);
        Assert.Equal(20m, p1.TotalOutgoingAmount);
        Assert.Equal(0m, p1.AlreadyAllocatedAmount);
        Assert.Equal(20m, p1.RemainingAllocatableAmount);
        Assert.Equal("g", p1.Unit);
        Assert.Equal(txOccurredAt, p1.OccurredAt);
        Assert.Equal(1L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(0m, pkg.CurrentAmount);
        Assert.Single(session.Transactions);
        Assert.Empty(session.Operations);
        Assert.Empty(session.Usages);
        Assert.Empty(session.Allocations);
        Assert.Empty(session.ReservationEvents);
        Assert.Equal(0, session.CommitCount);

        // 2. Commit 15g on 0g package => zero physical delta, pkg version stays 7, own fulfilled 0->15
        var c15 = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            cmd15 with
            {
                ConfirmAssociation = true,
            }
        );
        Assert.True(c15.IsSuccess, $"c15 failed: {c15.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, c15.Value!.Status);
        var u15Id = c15.Value.Usage!.UsageId;
        Assert.Equal(0m, pkg.CurrentAmount);
        Assert.Equal(7L, pkg.ConcurrencyVersion);
        Assert.Equal(7L, c15.Value.PackageConcurrencyVersion);
        Assert.Equal(0m, c15.Value.StockDeltaAmount);
        Assert.Equal(15m, ownRes.FulfilledAmount);
        Assert.Equal(0m, ownRes.ReservedAmount);
        Assert.Equal("Active", ownRes.Status);
        Assert.Single(session.Transactions);
        var ev15 = Assert.Single(
            session.ReservationEvents,
            e => e.OperationId == c15.Value.OperationId
        );
        Assert.Equal(15m, ev15.FulfilledDelta);
        Assert.Equal(0m, ev15.ReservedDelta);

        // 3. Commit remaining 5g => own fulfilled 15->20, Fulfilled, still zero physical tx
        var c5 = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "a0-5",
                validHash,
                sessionId,
                2L,
                txId,
                5m,
                planIngId,
                null,
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: false,
                OutsidePlan: false
            )
        );
        Assert.True(c5.IsSuccess, $"c5 failed: {c5.Error}");
        Assert.Equal(20m, ownRes.FulfilledAmount);
        Assert.Equal("Fulfilled", ownRes.Status);
        Assert.Equal(7L, pkg.ConcurrencyVersion);
        Assert.Single(session.Transactions);
        Assert.Equal(5m, c5.Value!.AssociationPreview!.RemainingAllocatableAmount);
        Assert.Equal(15m, c5.Value.AssociationPreview.AlreadyAllocatedAmount);

        // 4. Extra 1g rejected with Conflict("Amount"), zero writes
        var extra1 = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "a0-extra",
                validHash,
                sessionId,
                3L,
                txId,
                1m,
                planIngId,
                null,
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: false,
                OutsidePlan: false
            )
        );
        Assert.False(extra1.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, extra1.Error!.Kind);
        Assert.Equal("Amount", extra1.Error.Field);
        Assert.Equal(2, session.Operations.Count);

        // 5. Reverse 5g via BRE-05 (15 -> 10) then re-associate 5g with NO physical return
        var rev5 = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("a0-rev5", u15Id, 3L, newAmount: 10m)
        );
        Assert.True(rev5.IsSuccess, $"rev5 failed: {rev5.Error}");
        Assert.Equal(0m, pkg.CurrentAmount);
        Assert.Equal(7L, pkg.ConcurrencyVersion);
        Assert.Equal(15m, ownRes.FulfilledAmount);
        Assert.Equal("Active", ownRes.Status);
        Assert.Single(session.Transactions);

        var reAssoc5 = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "a0-re5",
                validHash,
                sessionId,
                4L,
                txId,
                5m,
                planIngId,
                null,
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: false,
                OutsidePlan: false
            )
        );
        Assert.True(reAssoc5.IsSuccess, $"reAssoc5 failed: {reAssoc5.Error}");
        Assert.Equal(15m, reAssoc5.Value!.AssociationPreview!.AlreadyAllocatedAmount);
        Assert.Equal(5m, reAssoc5.Value.AssociationPreview.RemainingAllocatableAmount);
        Assert.Equal(20m, ownRes.FulfilledAmount);
        Assert.Equal("Fulfilled", ownRes.Status);
        Assert.Equal(0m, pkg.CurrentAmount);
        Assert.Equal(7L, pkg.ConcurrencyVersion);
        Assert.Single(session.Transactions);

        // 6. Replay original "a0-15" after subsequent allocations & reversal returns original 9 preview fields
        var replay15 = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            cmd15 with
            {
                ConfirmAssociation = true,
            }
        );
        Assert.True(replay15.IsSuccess, $"replay15 failed: {replay15.Error}");
        Assert.True(replay15.Value!.WasReplayed);
        Assert.Equal(c15.Value.OperationId, replay15.Value.OperationId);
        Assert.Equal(p1, replay15.Value.AssociationPreview);
        Assert.Equal(4, session.Operations.Count);
    }

    [Fact]
    public async Task Association_rejects_corrupt_source_ledger_stock_effect_and_preserves_valid_excess_conflict()
    {
        var cases = new[]
        {
            "orphan-reversal",
            "wrong-usage-reversal",
            "wrong-item-reversal",
            "duplicate-id",
            "over-reversal",
            "over-allocated",
            "bad-sign-associate",
            "bad-sign-reversal",
            "unknown-kind",
            "stock-effect",
            "each-fractional-ledger",
            "each-split-fractions",
            "each-fractional-source",
        };

        foreach (var kind in cases)
        {
            var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
            var pkg = session.Packages.Single(p => p.Id == package1Id);
            if (kind.StartsWith("each-", StringComparison.Ordinal))
            {
                pkg.InitialUnit = "each";
                session.PlanIngredients[0].Unit = "each";
            }

            var txId = Guid.NewGuid();
            session.Transactions.Add(
                new InventoryTransactionRow
                {
                    Id = txId,
                    UserId = ownerId,
                    InventoryItemId = package1Id,
                    OperationId = Guid.NewGuid(),
                    LineNumber = 0,
                    Kind = kind == "stock-effect" ? "Correction" : "ManualAdjustment",
                    AmountDelta = kind == "each-fractional-source" ? -20.5m : -20m,
                    CreatedAt = baseNow.AddMinutes(-5),
                }
            );

            var u1 = Guid.NewGuid();
            var u2 = Guid.NewGuid();
            var a1 = Guid.NewGuid();
            var op1 = Guid.NewGuid();

            switch (kind)
            {
                case "orphan-reversal":
                    // Previously SumAsync returned -30, allowing associating 50g on a 20g tx!
                    session.Allocations.Add(
                        new UsageLedgerAllocationRow
                        {
                            Id = Guid.NewGuid(),
                            UserId = ownerId,
                            UsageId = u1,
                            InventoryItemId = package1Id,
                            TransactionId = txId,
                            OperationId = op1,
                            LineNumber = 0,
                            ConsumedDelta = -30m,
                            Kind = "ReverseAssociation",
                            ReversesId = Guid.NewGuid(),
                            CreatedAt = baseNow,
                        }
                    );
                    break;
                case "wrong-usage-reversal":
                    session.Allocations.AddRange([
                        new UsageLedgerAllocationRow
                        {
                            Id = a1,
                            UserId = ownerId,
                            UsageId = u1,
                            InventoryItemId = package1Id,
                            TransactionId = txId,
                            OperationId = op1,
                            LineNumber = 0,
                            ConsumedDelta = 15m,
                            Kind = "Associate",
                            CreatedAt = baseNow.AddMinutes(-2),
                        },
                        new UsageLedgerAllocationRow
                        {
                            Id = Guid.NewGuid(),
                            UserId = ownerId,
                            UsageId = u2,
                            InventoryItemId = package1Id,
                            TransactionId = txId,
                            OperationId = Guid.NewGuid(),
                            LineNumber = 0,
                            ConsumedDelta = -5m,
                            Kind = "ReverseAssociation",
                            ReversesId = a1,
                            CreatedAt = baseNow.AddMinutes(-1),
                        },
                    ]);
                    break;
                case "wrong-item-reversal":
                    session.Allocations.AddRange([
                        new UsageLedgerAllocationRow
                        {
                            Id = a1,
                            UserId = ownerId,
                            UsageId = u1,
                            InventoryItemId = package1Id,
                            TransactionId = txId,
                            OperationId = op1,
                            LineNumber = 0,
                            ConsumedDelta = 15m,
                            Kind = "Associate",
                            CreatedAt = baseNow.AddMinutes(-2),
                        },
                        new UsageLedgerAllocationRow
                        {
                            Id = Guid.NewGuid(),
                            UserId = ownerId,
                            UsageId = u1,
                            InventoryItemId = package2Id,
                            TransactionId = txId,
                            OperationId = Guid.NewGuid(),
                            LineNumber = 0,
                            ConsumedDelta = -5m,
                            Kind = "ReverseAssociation",
                            ReversesId = a1,
                            CreatedAt = baseNow.AddMinutes(-1),
                        },
                    ]);
                    break;
                case "duplicate-id":
                    session.Allocations.AddRange([
                        new UsageLedgerAllocationRow
                        {
                            Id = a1,
                            UserId = ownerId,
                            UsageId = u1,
                            InventoryItemId = package1Id,
                            TransactionId = txId,
                            OperationId = op1,
                            LineNumber = 0,
                            ConsumedDelta = 5m,
                            Kind = "Associate",
                            CreatedAt = baseNow,
                        },
                        new UsageLedgerAllocationRow
                        {
                            Id = a1,
                            UserId = ownerId,
                            UsageId = u1,
                            InventoryItemId = package1Id,
                            TransactionId = txId,
                            OperationId = op1,
                            LineNumber = 1,
                            ConsumedDelta = 5m,
                            Kind = "Associate",
                            CreatedAt = baseNow,
                        },
                    ]);
                    break;
                case "over-reversal":
                    session.Allocations.AddRange([
                        new UsageLedgerAllocationRow
                        {
                            Id = a1,
                            UserId = ownerId,
                            UsageId = u1,
                            InventoryItemId = package1Id,
                            TransactionId = txId,
                            OperationId = op1,
                            LineNumber = 0,
                            ConsumedDelta = 10m,
                            Kind = "Associate",
                            CreatedAt = baseNow.AddMinutes(-2),
                        },
                        new UsageLedgerAllocationRow
                        {
                            Id = Guid.NewGuid(),
                            UserId = ownerId,
                            UsageId = u1,
                            InventoryItemId = package1Id,
                            TransactionId = txId,
                            OperationId = Guid.NewGuid(),
                            LineNumber = 0,
                            ConsumedDelta = -12m,
                            Kind = "ReverseAssociation",
                            ReversesId = a1,
                            CreatedAt = baseNow.AddMinutes(-1),
                        },
                    ]);
                    break;
                case "over-allocated":
                    session.Allocations.Add(
                        new UsageLedgerAllocationRow
                        {
                            Id = a1,
                            UserId = ownerId,
                            UsageId = u1,
                            InventoryItemId = package1Id,
                            TransactionId = txId,
                            OperationId = op1,
                            LineNumber = 0,
                            ConsumedDelta = 25m,
                            Kind = "Associate",
                            CreatedAt = baseNow,
                        }
                    );
                    break;
                case "bad-sign-associate":
                    session.Allocations.Add(
                        new UsageLedgerAllocationRow
                        {
                            Id = a1,
                            UserId = ownerId,
                            UsageId = u1,
                            InventoryItemId = package1Id,
                            TransactionId = txId,
                            OperationId = op1,
                            LineNumber = 0,
                            ConsumedDelta = -5m,
                            Kind = "Associate",
                            CreatedAt = baseNow,
                        }
                    );
                    break;
                case "bad-sign-reversal":
                    session.Allocations.AddRange([
                        new UsageLedgerAllocationRow
                        {
                            Id = a1,
                            UserId = ownerId,
                            UsageId = u1,
                            InventoryItemId = package1Id,
                            TransactionId = txId,
                            OperationId = op1,
                            LineNumber = 0,
                            ConsumedDelta = 10m,
                            Kind = "Associate",
                            CreatedAt = baseNow.AddMinutes(-2),
                        },
                        new UsageLedgerAllocationRow
                        {
                            Id = Guid.NewGuid(),
                            UserId = ownerId,
                            UsageId = u1,
                            InventoryItemId = package1Id,
                            TransactionId = txId,
                            OperationId = Guid.NewGuid(),
                            LineNumber = 0,
                            ConsumedDelta = 5m,
                            Kind = "ReverseAssociation",
                            ReversesId = a1,
                            CreatedAt = baseNow.AddMinutes(-1),
                        },
                    ]);
                    break;
                case "unknown-kind":
                    session.Allocations.Add(
                        new UsageLedgerAllocationRow
                        {
                            Id = a1,
                            UserId = ownerId,
                            UsageId = u1,
                            InventoryItemId = package1Id,
                            TransactionId = txId,
                            OperationId = op1,
                            LineNumber = 0,
                            ConsumedDelta = 5m,
                            Kind = "LegacyMystery",
                            CreatedAt = baseNow,
                        }
                    );
                    break;
                case "stock-effect":
                    session.Allocations.Add(
                        new UsageLedgerAllocationRow
                        {
                            Id = a1,
                            UserId = ownerId,
                            UsageId = u1,
                            InventoryItemId = package1Id,
                            TransactionId = txId,
                            OperationId = op1,
                            LineNumber = 0,
                            ConsumedDelta = 10m,
                            Kind = "StockEffect",
                            CreatedAt = baseNow,
                        }
                    );
                    break;
                case "each-fractional-ledger":
                case "each-split-fractions":
                    if (kind == "each-split-fractions")
                    {
                        session.Allocations.Add(
                            new UsageLedgerAllocationRow
                            {
                                Id = Guid.NewGuid(),
                                UserId = ownerId,
                                UsageId = u2,
                                InventoryItemId = package1Id,
                                TransactionId = txId,
                                OperationId = Guid.NewGuid(),
                                LineNumber = 0,
                                ConsumedDelta = 0.5m,
                                Kind = "Associate",
                                CreatedAt = baseNow,
                            }
                        );
                    }
                    session.Allocations.Add(
                        new UsageLedgerAllocationRow
                        {
                            Id = a1,
                            UserId = ownerId,
                            UsageId = u1,
                            InventoryItemId = package1Id,
                            TransactionId = txId,
                            OperationId = op1,
                            LineNumber = 0,
                            ConsumedDelta = 1.5m,
                            Kind = "Associate",
                            CreatedAt = baseNow,
                        }
                    );
                    break;
            }

            using var db = CreateDummyDbContext(baseNow);
            var repo = CreateRecordImpactRepo(
                session,
                db,
                new TestUsageConfirmationContext(),
                new MutableTimeProvider(baseNow)
            );
            var res = await repo.AssociateStandaloneTransactionAsync(
                ownerId,
                new PreparedAssociateBrewUsageTransaction(
                    $"bad-{kind}",
                    validHash,
                    sessionId,
                    1L,
                    txId,
                    kind == "orphan-reversal" ? 30m : 5m,
                    planIngId,
                    null,
                    ConfirmAssociation: true,
                    ConfirmTerminalSessionMutation: false,
                    OutsidePlan: false
                )
            );
            Assert.False(res.IsSuccess, $"Expected rejection for {kind}");
            var expectedKind =
                kind == "stock-effect"
                    ? CommandFailureKind.Conflict
                    : CommandFailureKind.InvalidData;
            Assert.Equal(expectedKind, res.Error!.Kind);
            Assert.Empty(session.Operations);
            Assert.Equal(0, session.CommitCount);
        }
    }

    [Fact]
    public async Task Association_uses_tracked_history_for_own_cap_leaves_siblings_and_futures_untouched_and_guards_terminal_and_owner()
    {
        // --- 1. Own cap uses actual tracked history (not stale FulfilledAmount + amount); siblings & futures untouched ---
        var (session, _, _, line2Id, futureLineId) = Create100gDecisionSession();
        var pkg = session.Packages.Single(p => p.Id == package1Id);
        pkg.CurrentAmount = 0m; // existing deficit on pool must NOT cause cuts under zero delta!

        var ownRes = session.Reservations.Single(r => r.PlanIngredientId == planIngId);
        ownRes.FulfilledAmount = 5m; // intentionally stale vs actual tracked usage 12g below
        ownRes.ReservedAmount = 15m;
        var siblingRes = session.Reservations.Single(r => r.PlanIngredientId == line2Id);
        var futureRes = session.Reservations.Single(r => r.PlanIngredientId == futureLineId);

        var existingUsageId = Guid.NewGuid();
        var existingRevId = Guid.NewGuid();
        session.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = existingUsageId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = planIngId,
                InventoryItemId = package1Id,
                CanonicalIngredientId = canonicalHopId,
                StockMode = "Tracked",
                CurrentRevisionId = existingRevId,
                ConcurrencyVersion = 1L,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
            }
        );
        session.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = existingRevId,
                UserId = ownerId,
                UsageId = existingUsageId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                OriginalName = "Cascade A",
                CanonicalAtUseId = canonicalHopId,
                Amount = 12m,
                Unit = "g",
                IngredientKind = "Hop",
                AlphaAcidPercent = 12m,
                IsVoid = false,
                CreatedAt = baseNow,
            }
        );

        var txId = Guid.NewGuid();
        session.Transactions.Add(
            new InventoryTransactionRow
            {
                Id = txId,
                UserId = ownerId,
                InventoryItemId = package1Id,
                OperationId = Guid.NewGuid(),
                LineNumber = 0,
                Kind = "Waste",
                AmountDelta = -20m,
                CreatedAt = baseNow.AddMinutes(-5),
            }
        );

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRecordImpactRepo(
            session,
            db,
            new TestUsageConfirmationContext(),
            new MutableTimeProvider(baseNow)
        );
        // First verify discrepant prior FulfilledAmount (5g vs actual tracked 12g) fails closed with InvalidData and zero writes!
        var discrepant = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "cap-discrepancy",
                validHash,
                sessionId,
                1L,
                txId,
                10m,
                planIngId,
                null,
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: false,
                OutsidePlan: false
            )
        );
        Assert.False(discrepant.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, discrepant.Error!.Kind);
        Assert.Equal("ProjectionResult", discrepant.Error.Field);
        Assert.Empty(session.Operations);
        Assert.Equal(5m, ownRes.FulfilledAmount);
        Assert.Equal(40m, siblingRes.ReservedAmount);
        Assert.Equal(40m, futureRes.ReservedAmount);

        // Now align prior reservation with actual tracked history (12g fulfilled / 8g reserved)
        ownRes.FulfilledAmount = 12m;
        ownRes.ReservedAmount = 8m;

        var res = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "cap-1",
                validHash,
                sessionId,
                1L,
                txId,
                10m,
                planIngId,
                null,
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: false,
                OutsidePlan: false
            )
        );
        Assert.True(res.IsSuccess, $"cap-1 failed: {res.Error}");
        // Tracked history had 12g -> 12+10=22g (capped at required 20g); own reservation delta must be +8
        Assert.Equal(20m, ownRes.FulfilledAmount);
        Assert.Equal(0m, ownRes.ReservedAmount);
        Assert.Equal("Fulfilled", ownRes.Status);
        var ownEv = Assert.Single(
            session.ReservationEvents,
            e => e.OperationId == res.Value!.OperationId
        );
        Assert.Equal(ownRes.Id, ownEv.ReservationId);
        Assert.Equal(8m, ownEv.FulfilledDelta);
        // Sibling & future reservations strictly untouched even with 0g package supply
        Assert.Equal(40m, siblingRes.ReservedAmount);
        Assert.Equal(40m, futureRes.ReservedAmount);
        Assert.Empty(session.PlanImpacts);
        Assert.Empty(res.Value!.AffectedPlans);

        // --- 2. Wrong owner, stale session, each unit, outside plan, and corrupt active own reservation on terminal session ---
        var wrongOwner = await repo.AssociateStandaloneTransactionAsync(
            Guid.NewGuid(),
            new PreparedAssociateBrewUsageTransaction(
                "wrong-owner",
                validHash,
                sessionId,
                2L,
                txId,
                5m,
                null,
                null,
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: false,
                OutsidePlan: true
            )
        );
        Assert.Equal(CommandFailureKind.NotFound, wrongOwner.Error!.Kind);

        var stale = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "stale-sess",
                validHash,
                sessionId,
                99L,
                txId,
                5m,
                null,
                null,
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: false,
                OutsidePlan: true
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, stale.Error!.Kind);
        Assert.Equal("ExpectedSessionConcurrencyVersion", stale.Error.Field);

        var outsideRes = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "out-5",
                validHash,
                sessionId,
                2L,
                txId,
                5m,
                null,
                null,
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: false,
                OutsidePlan: true
            )
        );
        Assert.True(outsideRes.IsSuccess, $"out-5 failed: {outsideRes.Error}");
        Assert.Null(outsideRes.Value!.Usage!.PlanIngredientId);
        Assert.DoesNotContain(
            session.ReservationEvents,
            e => e.OperationId == outsideRes.Value.OperationId
        );

        // Corrupt active positive own reservation on terminal session fails closed with InvalidData
        var termSession = CreateStandardSession("Completed", concurrencyVersion: 1L);
        termSession.Reservations.Add(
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
            }
        );
        var termTxId = Guid.NewGuid();
        termSession.Transactions.Add(
            new InventoryTransactionRow
            {
                Id = termTxId,
                UserId = ownerId,
                InventoryItemId = package1Id,
                OperationId = Guid.NewGuid(),
                LineNumber = 0,
                Kind = "ManualAdjustment",
                AmountDelta = -10m,
                CreatedAt = baseNow.AddMinutes(-5),
            }
        );
        using var dbTerm = CreateDummyDbContext(baseNow);
        var repoTerm = CreateRecordImpactRepo(
            termSession,
            dbTerm,
            new TestUsageConfirmationContext(),
            new MutableTimeProvider(baseNow)
        );
        var termBad = await repoTerm.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "term-bad",
                validHash,
                sessionId,
                1L,
                termTxId,
                5m,
                planIngId,
                null,
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: true,
                OutsidePlan: false
            )
        );
        Assert.False(termBad.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, termBad.Error!.Kind);
        Assert.Empty(termSession.Operations);
    }

    [Fact]
    public async Task Association_rejects_tracked_Unchanged_session_when_second_fresh_read_advances_version_and_allows_matched_version_control()
    {
        static (
            UsageAutoRecalcTestSession Session,
            FreshSessionReadUnitOfWorkSession Decorated,
            BrewSessionUsageWriteRepository Repo,
            SpyWriter Spy,
            PreparedAssociateBrewUsageTransaction Command
        ) SetupTrackedAssociation(BrewBotDbContext db, long freshVersion, string idempotencyKey)
        {
            const long trackedVersion = 1L;
            var session = CreateStandardSession("Brewing", concurrencyVersion: trackedVersion);
            var trackedSessionRow = session.Sessions.Single(s => s.Id == sessionId);
            db.Attach(trackedSessionRow);
            Assert.Equal(EntityState.Unchanged, db.Entry(trackedSessionRow).State);

            var txId = Guid.NewGuid();
            session.Transactions.Add(
                new InventoryTransactionRow
                {
                    Id = txId,
                    UserId = ownerId,
                    InventoryItemId = package1Id,
                    OperationId = Guid.NewGuid(),
                    LineNumber = 0,
                    Kind = "ManualAdjustment",
                    AmountDelta = -20m,
                    OccurredAt = boilStart,
                    CreatedAt = boilStart,
                }
            );

            // Separate row returned on the second BrewSessionRow query (VerifySessionNotStaleAsync):
            // identical owner/id/plan/revision/status/archive, differing only in ConcurrencyVersion.
            var freshSessionRow = new BrewSessionRow
            {
                Id = trackedSessionRow.Id,
                UserId = trackedSessionRow.UserId,
                BrewPlanId = trackedSessionRow.BrewPlanId,
                PlanRevisionId = trackedSessionRow.PlanRevisionId,
                Name = trackedSessionRow.Name,
                Status = trackedSessionRow.Status,
                StartedAt = trackedSessionRow.StartedAt,
                BoilStepId = trackedSessionRow.BoilStepId,
                ArchivedAt = trackedSessionRow.ArchivedAt,
                CreatedAt = trackedSessionRow.CreatedAt,
                UpdatedAt = trackedSessionRow.UpdatedAt,
                ConcurrencyVersion = freshVersion,
            };

            var decorated = new FreshSessionReadUnitOfWorkSession(
                session,
                db,
                trackedSessionRow,
                freshSessionRow
            );
            var clock = new FixedTimeProvider(baseNow);
            var uow = new EfUnitOfWork(decorated, clock);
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
            var spy = new SpyWriter(writer, failWith: null, session: session);
            var recalc = new BrewActualResultAutoRecalculator(uow, db, spy);
            var repo = new BrewSessionUsageWriteRepository(uow, db, recalc, clock);

            var cmd = new PreparedAssociateBrewUsageTransaction(
                idempotencyKey,
                validHash,
                sessionId,
                trackedVersion,
                txId,
                15m,
                planIngId,
                "Added at boil start",
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: false,
                OutsidePlan: false
            );

            return (session, decorated, repo, spy, cmd);
        }

        // 1. Stale tracked Unchanged session: request matches tracked version N (1),
        //    but second fresh read returns N+1 (2) with identical owner/id/plan/revision/status/archive.
        using (var dbStale = CreateDummyDbContext(baseNow))
        {
            var (session, decorated, repo, spy, cmd) = SetupTrackedAssociation(
                dbStale,
                freshVersion: 2L,
                idempotencyKey: "assoc-stale-tracker-conflict"
            );
            var baseline = session.ReadDurableSnapshot();

            var res = await repo.AssociateStandaloneTransactionAsync(ownerId, cmd);

            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.Conflict, res.Error!.Kind);
            Assert.Equal("ExpectedSessionConcurrencyVersion", res.Error.Field);
            Assert.Equal(2, decorated.SessionQueryCount);
            Assert.Equal(0, decorated.AddCount);
            Assert.Equal(1, session.RollbackCount);
            Assert.Equal(0, session.FlushCount);
            Assert.Equal(0, session.CommitCount);
            Assert.Equal(0, spy.CallCount);
            Assert.Null(session.TentativeSnapshot);
            AssertSnapshotsEqual(baseline, session.ReadDurableSnapshot());
        }

        // 2. Matched-N control on an independent identical setup: second fresh read returns N (1),
        //    so execution passes VerifySessionNotStaleAsync and commits the valid association.
        using (var dbControl = CreateDummyDbContext(baseNow))
        {
            var (session, decorated, repo, spy, cmd) = SetupTrackedAssociation(
                dbControl,
                freshVersion: 1L,
                idempotencyKey: "assoc-stale-tracker-control"
            );

            var res = await repo.AssociateStandaloneTransactionAsync(ownerId, cmd);

            Assert.True(res.IsSuccess, $"Matched-N control failed: {res.Error}");
            Assert.Equal(BrewIngredientUsageOperationStatus.Committed, res.Value!.Status);
            Assert.True(decorated.SessionQueryCount >= 2);
            Assert.Equal(1, session.CommitCount);
            Assert.Equal(0, session.RollbackCount);
            Assert.Equal(1, spy.CallCount);
            Assert.Equal(2L, res.Value.SessionConcurrencyVersion);
            Assert.Single(session.Usages);
            Assert.Single(session.Allocations);
        }
    }

    [Fact]
    public async Task Association_off_plan_succeeds_for_archived_empty_package_with_preview_confirm_and_replay_without_stock_changes()
    {
        var archivedAt = baseNow.AddHours(-1);
        var session = CreateStandardSession("Brewing", concurrencyVersion: 2L);
        session.Packages.RemoveAll(p => p.Id == package2Id);
        var pkg = session.Packages.Single(p => p.Id == package1Id);
        var pkgId = pkg.Id;
        pkg.CurrentAmount = 0m;
        pkg.ConcurrencyVersion = 7L;
        pkg.ArchivedAt = archivedAt;
        pkg.UpdatedAt = archivedAt;

        // Final 20g spent via standalone transaction, then empty package archived
        var txId = Guid.NewGuid();
        session.Transactions.Add(
            new InventoryTransactionRow
            {
                Id = txId,
                UserId = ownerId,
                InventoryItemId = pkgId,
                OperationId = Guid.NewGuid(),
                LineNumber = 0,
                Kind = "ManualAdjustment",
                AmountDelta = -20m,
                OccurredAt = baseNow.AddHours(-2),
                CreatedAt = baseNow.AddHours(-2),
            }
        );

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRecordImpactRepo(
            session,
            db,
            new TestUsageConfirmationContext(),
            new MutableTimeProvider(baseNow)
        );

        PreparedAssociateBrewUsageTransaction MakeCmd(string key, bool confirm) =>
            new(
                IdempotencyKey: key,
                RequestHash: validHash,
                BrewSessionId: sessionId,
                ExpectedSessionConcurrencyVersion: 2L,
                InventoryTransactionId: txId,
                Amount: 5m,
                PlanIngredientId: null,
                Notes: "Historical 5g off-plan",
                ConfirmAssociation: confirm,
                ConfirmTerminalSessionMutation: false,
                OutsidePlan: true
            );

        // 1. Preview succeeds without writes
        var previewRes = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            MakeCmd("assoc-arch-preview", confirm: false)
        );
        Assert.True(previewRes.IsSuccess, $"Preview failed: {previewRes.Error}");
        Assert.Equal(
            BrewIngredientUsageOperationStatus.ConfirmationRequired,
            previewRes.Value!.Status
        );
        Assert.True(previewRes.Value.RequiresAssociationConfirmation);
        Assert.NotNull(previewRes.Value.AssociationPreview);
        Assert.Equal(txId, previewRes.Value.AssociationPreview!.InventoryTransactionId);
        Assert.Equal(pkgId, previewRes.Value.AssociationPreview.InventoryItemId);
        Assert.Equal(20m, previewRes.Value.AssociationPreview.TotalOutgoingAmount);
        Assert.Equal(0m, previewRes.Value.AssociationPreview.AlreadyAllocatedAmount);
        Assert.Equal(20m, previewRes.Value.AssociationPreview.RemainingAllocatableAmount);
        Assert.Equal(0, session.CommitCount);

        // 2. Confirmed Associate commits usage link without touching stock, version, or archive timestamp
        var confirmCmd = MakeCmd("assoc-arch-commit", confirm: true);
        var commitRes = await repo.AssociateStandaloneTransactionAsync(ownerId, confirmCmd);
        Assert.True(commitRes.IsSuccess, $"Confirm on archived package failed: {commitRes.Error}");
        var committed = commitRes.Value!;
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, committed.Status);
        Assert.False(committed.WasReplayed);
        Assert.Equal(3L, committed.SessionConcurrencyVersion);
        Assert.Equal(pkgId, committed.InventoryItemId);
        Assert.Equal(7L, committed.PackageConcurrencyVersion);
        Assert.Equal(0m, committed.RemainingPackageAmount);
        Assert.Equal(0m, committed.StockDeltaAmount);
        Assert.NotNull(committed.Usage);
        Assert.Equal(5m, committed.Usage!.Amount);
        Assert.Null(committed.Usage.PlanIngredientId);
        Assert.Equal(pkgId, committed.Usage.InventoryItemId);

        // No extra stock transaction; package state identical
        var onlyTx = Assert.Single(session.Transactions);
        Assert.Equal(txId, onlyTx.Id);
        Assert.Equal(-20m, onlyTx.AmountDelta);
        Assert.Equal(0m, pkg.CurrentAmount);
        Assert.Equal(7L, pkg.ConcurrencyVersion);
        Assert.Equal(archivedAt, pkg.ArchivedAt);
        var alloc = Assert.Single(session.Allocations);
        Assert.Equal("Associate", alloc.Kind);
        Assert.Equal(5m, alloc.ConsumedDelta);
        Assert.Equal(txId, alloc.TransactionId);
        Assert.Equal(committed.Usage.UsageId, alloc.UsageId);
        Assert.Equal(1, session.CommitCount);

        // 3. Idempotent replay returns identical result with zero extra commits or stock changes
        var replayRes = await repo.AssociateStandaloneTransactionAsync(ownerId, confirmCmd);
        Assert.True(replayRes.IsSuccess, $"Replay failed: {replayRes.Error}");
        var replayed = replayRes.Value!;
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, replayed.Status);
        Assert.True(replayed.WasReplayed);
        Assert.Equal(committed.OperationId, replayed.OperationId);
        Assert.Equal(committed.SessionConcurrencyVersion, replayed.SessionConcurrencyVersion);
        Assert.Equal(committed.Usage.UsageId, replayed.Usage!.UsageId);
        Assert.Equal(committed.Usage.Amount, replayed.Usage.Amount);
        Assert.Equal(committed.PackageConcurrencyVersion, replayed.PackageConcurrencyVersion);
        Assert.Equal(committed.RemainingPackageAmount, replayed.RemainingPackageAmount);
        Assert.Equal(committed.AssociationPreview, replayed.AssociationPreview);
        Assert.Equal(1, session.CommitCount);
        Assert.Single(session.Transactions);
    }

    private sealed class FreshSessionReadUnitOfWorkSession(
        UsageAutoRecalcTestSession inner,
        BrewBotDbContext dbContext,
        BrewSessionRow trackedSessionRow,
        BrewSessionRow secondSessionReadRow
    ) : IUnitOfWorkSession
    {
        public bool HasQueryFault => inner.HasQueryFault;

        public bool HasPendingChanges => inner.HasPendingChanges;

        public int SessionQueryCount { get; private set; }

        public int AddCount { get; private set; }

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (typeof(T) == typeof(BrewSessionRow))
            {
                this.SessionQueryCount++;
                if (this.SessionQueryCount == 2)
                {
                    return (IQueryable<T>)
                        new TestAsyncEnumerable<BrewSessionRow>([secondSessionReadRow]);
                }
            }

            return inner.GetTable<T>();
        }

        public void Add<T>(T entity)
            where T : class
        {
            this.AddCount++;
            inner.Add(entity);
        }

        public void AddRange<T>(IReadOnlyCollection<T> entities)
            where T : class
        {
            this.AddCount += entities.Count;
            inner.AddRange(entities);
        }

        public void Remove<T>(T entity)
            where T : class => inner.Remove(entity);

        public void RemoveRange<T>(IReadOnlyCollection<T> entities)
            where T : class => inner.RemoveRange(entities);

        public Task BeginAsync(CancellationToken cancellationToken) =>
            inner.BeginAsync(cancellationToken);

        public Task FlushAsync(CancellationToken cancellationToken)
        {
            // Simulate BrewBotDbContext.SaveChangesAsync incrementing ConcurrencyVersion
            // and accepting changes for the attached modified BrewSessionRow
            // (not real EF SQL/concurrency proof).
            var entry = dbContext.Entry(trackedSessionRow);
            if (entry.State == EntityState.Modified)
            {
                trackedSessionRow.ConcurrencyVersion++;
                dbContext.ChangeTracker.AcceptAllChanges();
            }

            return inner.FlushAsync(cancellationToken);
        }

        public Task CommitAsync(CancellationToken cancellationToken) =>
            inner.CommitAsync(cancellationToken);

        public Task RollbackAsync(CancellationToken cancellationToken) =>
            inner.RollbackAsync(cancellationToken);

        public Task DisposeTransactionAsync(CancellationToken cancellationToken) =>
            inner.DisposeTransactionAsync(cancellationToken);

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
