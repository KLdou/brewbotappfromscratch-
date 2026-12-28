using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed partial class BrewSessionUsageAutoRecalculationTests
{
    [Fact]
    public async Task BrewSessionUsageCorrection_void_and_swap_reject_mismatched_stock_effect_movement_without_mutation()
    {
        foreach (var isSwap in new[] { false, true })
        {
            var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
            var pkg1 = session.Packages.Single(p => p.Id == package1Id);
            var pkg2 = session.Packages.Single(p => p.Id == package2Id);
            pkg1.CurrentAmount = 80m;
            pkg2.CurrentAmount = 50m;

            var opId = Guid.NewGuid();
            var txId = Guid.NewGuid();
            var usageId = Guid.NewGuid();
            var revId = Guid.NewGuid();

            session.Usages.Add(
                new BrewIngredientUsageRow
                {
                    Id = usageId,
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevisionId,
                    PlanIngredientId = planIngId,
                    InventoryItemId = package1Id,
                    CanonicalIngredientId = canonicalHopId,
                    StockMode = "Tracked",
                    CurrentRevisionId = revId,
                    ConcurrencyVersion = 1L,
                    CreatedAt = baseNow,
                    UpdatedAt = baseNow,
                }
            );
            session.UsageRevisions.Add(
                new BrewUsageRevisionRow
                {
                    Id = revId,
                    UserId = ownerId,
                    UsageId = usageId,
                    BrewSessionId = sessionId,
                    RevisionNumber = 1,
                    OperationId = opId,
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
            session.Transactions.Add(
                new InventoryTransactionRow
                {
                    Id = txId,
                    UserId = ownerId,
                    InventoryItemId = package1Id,
                    OperationId = opId,
                    LineNumber = 0,
                    Kind = "BrewUsage",
                    AmountDelta = -10m, // actual movement is -10, but allocation claims +20
                    Reason = "Brew session usage: Cascade A",
                    CreatedAt = baseNow,
                }
            );
            session.Allocations.Add(
                new UsageLedgerAllocationRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    UsageId = usageId,
                    InventoryItemId = package1Id,
                    TransactionId = txId,
                    OperationId = opId,
                    LineNumber = 0,
                    ConsumedDelta = 20m,
                    Kind = "StockEffect",
                    CreatedAt = baseNow,
                }
            );

            var beforeSnapshot = session.CaptureSnapshot();
            using var db = CreateDummyDbContext(baseNow);
            var repo = CreateRecordImpactRepo(
                session,
                db,
                new TestUsageConfirmationContext(),
                new MutableTimeProvider(baseNow)
            );

            var cmd = isSwap
                ? CreateCorrectCmd(
                    "swap-mismatch-tx",
                    usageId,
                    1L,
                    newAmount: 20m,
                    replacementPackageId: package2Id
                )
                : CreateCorrectCmd("void-mismatch-tx", usageId, 1L, voidUsage: true);

            var result = await repo.CorrectIngredientUsageAsync(ownerId, cmd);

            Assert.False(result.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, result.Error!.Kind);
            Assert.Equal("UsageLedgerAllocation", result.Error.Field);
            Assert.Equal(0, session.FlushCount);
            Assert.Equal(0, session.CommitCount);
            Assert.True(session.RollbackCount > 0);
            Assert.Equal(80m, pkg1.CurrentAmount);
            Assert.Equal(50m, pkg2.CurrentAmount);
            Assert.Equal(1L, pkg1.ConcurrencyVersion);
            Assert.Equal(1L, pkg2.ConcurrencyVersion);
            Assert.Equal(1L, session.Sessions[0].ConcurrencyVersion);
            Assert.Equal(1L, session.Usages[0].ConcurrencyVersion);
            AssertSnapshotsEqual(beforeSnapshot, session.CaptureSnapshot());
        }
    }

    [Fact]
    public async Task BrewSessionUsageCorrection_void_and_swap_reject_duplicate_stock_effect_lines_on_same_movement_without_mutation()
    {
        foreach (var isSwap in new[] { false, true })
        {
            var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
            var pkg1 = session.Packages.Single(p => p.Id == package1Id);
            var pkg2 = session.Packages.Single(p => p.Id == package2Id);
            pkg1.CurrentAmount = 80m;
            pkg2.CurrentAmount = 50m;

            var opId = Guid.NewGuid();
            var txId = Guid.NewGuid();
            var usageId = Guid.NewGuid();
            var revId = Guid.NewGuid();

            session.Usages.Add(
                new BrewIngredientUsageRow
                {
                    Id = usageId,
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevisionId,
                    PlanIngredientId = planIngId,
                    InventoryItemId = package1Id,
                    CanonicalIngredientId = canonicalHopId,
                    StockMode = "Tracked",
                    CurrentRevisionId = revId,
                    ConcurrencyVersion = 1L,
                    CreatedAt = baseNow,
                    UpdatedAt = baseNow,
                }
            );
            session.UsageRevisions.Add(
                new BrewUsageRevisionRow
                {
                    Id = revId,
                    UserId = ownerId,
                    UsageId = usageId,
                    BrewSessionId = sessionId,
                    RevisionNumber = 1,
                    OperationId = opId,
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
            session.Transactions.Add(
                new InventoryTransactionRow
                {
                    Id = txId,
                    UserId = ownerId,
                    InventoryItemId = package1Id,
                    OperationId = opId,
                    LineNumber = 0,
                    Kind = "BrewUsage",
                    AmountDelta = -10m, // single -10 movement referenced by two +10 lines
                    Reason = "Brew session usage: Cascade A",
                    CreatedAt = baseNow,
                }
            );
            session.Allocations.AddRange([
                new UsageLedgerAllocationRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    UsageId = usageId,
                    InventoryItemId = package1Id,
                    TransactionId = txId,
                    OperationId = opId,
                    LineNumber = 0,
                    ConsumedDelta = 10m,
                    Kind = "StockEffect",
                    CreatedAt = baseNow,
                },
                new UsageLedgerAllocationRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    UsageId = usageId,
                    InventoryItemId = package1Id,
                    TransactionId = txId,
                    OperationId = opId,
                    LineNumber = 1,
                    ConsumedDelta = 10m,
                    Kind = "StockEffect",
                    CreatedAt = baseNow.AddSeconds(1),
                },
            ]);

            var beforeSnapshot = session.CaptureSnapshot();
            using var db = CreateDummyDbContext(baseNow);
            var repo = CreateRecordImpactRepo(
                session,
                db,
                new TestUsageConfirmationContext(),
                new MutableTimeProvider(baseNow)
            );

            var cmd = isSwap
                ? CreateCorrectCmd(
                    "swap-dup-tx",
                    usageId,
                    1L,
                    newAmount: 20m,
                    replacementPackageId: package2Id
                )
                : CreateCorrectCmd("void-dup-tx", usageId, 1L, voidUsage: true);

            var result = await repo.CorrectIngredientUsageAsync(ownerId, cmd);

            Assert.False(result.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, result.Error!.Kind);
            Assert.Equal("UsageLedgerAllocation", result.Error.Field);
            Assert.Equal(0, session.FlushCount);
            Assert.Equal(0, session.CommitCount);
            Assert.True(session.RollbackCount > 0);
            Assert.Equal(80m, pkg1.CurrentAmount);
            Assert.Equal(50m, pkg2.CurrentAmount);
            Assert.Equal(1L, pkg1.ConcurrencyVersion);
            Assert.Equal(1L, pkg2.ConcurrencyVersion);
            Assert.Equal(1L, session.Sessions[0].ConcurrencyVersion);
            Assert.Equal(1L, session.Usages[0].ConcurrencyVersion);
            AssertSnapshotsEqual(beforeSnapshot, session.CaptureSnapshot());
        }
    }

    [Theory]
    [InlineData("missing-tx")]
    [InlineData("same-sign-pos")]
    [InlineData("same-sign-neg")]
    [InlineData("zero-delta")]
    [InlineData("other-owner")]
    [InlineData("wrong-item")]
    [InlineData("wrong-operation")]
    [InlineData("empty-operation")]
    [InlineData("wrong-kind-manual")]
    [InlineData("wrong-kind-receipt")]
    [InlineData("wrong-kind-waste")]
    [InlineData("wrong-kind-return")]
    [InlineData("brew-usage-positive-return")]
    [InlineData("dup-on-other-usage-stock-effect")]
    [InlineData("dup-on-other-usage-associate")]
    [InlineData("dup-same-usage-associate")]
    public async Task BrewSessionUsageCorrection_rejects_invalid_stock_effect_movement_cases_without_mutation(
        string scenario
    )
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        var pkg1 = session.Packages.Single(p => p.Id == package1Id);
        pkg1.CurrentAmount = 80m;

        var opId = Guid.NewGuid();
        var txId = Guid.NewGuid();
        var usageId = Guid.NewGuid();
        var revId = Guid.NewGuid();
        var revAmount = scenario == "dup-same-usage-associate" ? 30m : 20m;

        session.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = usageId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = planIngId,
                InventoryItemId = package1Id,
                CanonicalIngredientId = canonicalHopId,
                StockMode = "Tracked",
                CurrentRevisionId = revId,
                ConcurrencyVersion = 1L,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
            }
        );
        session.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                UsageId = usageId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = opId,
                OriginalName = "Cascade A",
                CanonicalAtUseId = canonicalHopId,
                Amount = revAmount,
                Unit = "g",
                IngredientKind = "Hop",
                AlphaAcidPercent = 12m,
                IsVoid = false,
                CreatedAt = baseNow,
            }
        );

        void AddBaseValidStockEffect(
            decimal consumedDelta,
            Guid aOpId,
            Guid aTxId,
            string kind = "BrewUsage"
        )
        {
            session.Transactions.Add(
                new InventoryTransactionRow
                {
                    Id = aTxId,
                    UserId = ownerId,
                    InventoryItemId = package1Id,
                    OperationId = aOpId,
                    LineNumber = 0,
                    Kind = kind,
                    AmountDelta = -consumedDelta,
                    Reason = "Brew session usage: Cascade A",
                    CreatedAt = baseNow,
                }
            );
            session.Allocations.Add(
                new UsageLedgerAllocationRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    UsageId = usageId,
                    InventoryItemId = package1Id,
                    TransactionId = aTxId,
                    OperationId = aOpId,
                    LineNumber = 0,
                    ConsumedDelta = consumedDelta,
                    Kind = "StockEffect",
                    CreatedAt = baseNow,
                }
            );
        }

        switch (scenario)
        {
            case "missing-tx":
                session.Allocations.Add(
                    new UsageLedgerAllocationRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        UsageId = usageId,
                        InventoryItemId = package1Id,
                        TransactionId = txId,
                        OperationId = opId,
                        LineNumber = 0,
                        ConsumedDelta = 20m,
                        Kind = "StockEffect",
                        CreatedAt = baseNow,
                    }
                );
                break;

            case "same-sign-pos":
                session.Transactions.Add(
                    new InventoryTransactionRow
                    {
                        Id = txId,
                        UserId = ownerId,
                        InventoryItemId = package1Id,
                        OperationId = opId,
                        LineNumber = 0,
                        Kind = "Correction",
                        AmountDelta = 20m, // same sign as +20 ConsumedDelta
                        Reason = "Corrupted positive delta",
                        CreatedAt = baseNow,
                    }
                );
                session.Allocations.Add(
                    new UsageLedgerAllocationRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        UsageId = usageId,
                        InventoryItemId = package1Id,
                        TransactionId = txId,
                        OperationId = opId,
                        LineNumber = 0,
                        ConsumedDelta = 20m,
                        Kind = "StockEffect",
                        CreatedAt = baseNow,
                    }
                );
                break;

            case "same-sign-neg":
            {
                AddBaseValidStockEffect(30m, opId, txId);
                var op2 = Guid.NewGuid();
                var tx2 = Guid.NewGuid();
                session.Transactions.Add(
                    new InventoryTransactionRow
                    {
                        Id = tx2,
                        UserId = ownerId,
                        InventoryItemId = package1Id,
                        OperationId = op2,
                        LineNumber = 0,
                        Kind = "Correction",
                        AmountDelta = -10m, // same sign as -10 ConsumedDelta
                        Reason = "Corrupted negative correction",
                        CreatedAt = baseNow.AddSeconds(1),
                    }
                );
                session.Allocations.Add(
                    new UsageLedgerAllocationRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        UsageId = usageId,
                        InventoryItemId = package1Id,
                        TransactionId = tx2,
                        OperationId = op2,
                        LineNumber = 0,
                        ConsumedDelta = -10m,
                        Kind = "StockEffect",
                        CreatedAt = baseNow.AddSeconds(1),
                    }
                );
                break;
            }

            case "zero-delta":
                session.Transactions.Add(
                    new InventoryTransactionRow
                    {
                        Id = txId,
                        UserId = ownerId,
                        InventoryItemId = package1Id,
                        OperationId = opId,
                        LineNumber = 0,
                        Kind = "BrewUsage",
                        AmountDelta = 0m,
                        Reason = "Zero delta",
                        CreatedAt = baseNow,
                    }
                );
                session.Allocations.Add(
                    new UsageLedgerAllocationRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        UsageId = usageId,
                        InventoryItemId = package1Id,
                        TransactionId = txId,
                        OperationId = opId,
                        LineNumber = 0,
                        ConsumedDelta = 20m,
                        Kind = "StockEffect",
                        CreatedAt = baseNow,
                    }
                );
                break;

            case "other-owner":
                session.Transactions.Add(
                    new InventoryTransactionRow
                    {
                        Id = txId,
                        UserId = Guid.NewGuid(), // foreign owner
                        InventoryItemId = package1Id,
                        OperationId = opId,
                        LineNumber = 0,
                        Kind = "BrewUsage",
                        AmountDelta = -20m,
                        Reason = "Foreign owner movement",
                        CreatedAt = baseNow,
                    }
                );
                session.Allocations.Add(
                    new UsageLedgerAllocationRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        UsageId = usageId,
                        InventoryItemId = package1Id,
                        TransactionId = txId,
                        OperationId = opId,
                        LineNumber = 0,
                        ConsumedDelta = 20m,
                        Kind = "StockEffect",
                        CreatedAt = baseNow,
                    }
                );
                break;

            case "wrong-item":
                session.Transactions.Add(
                    new InventoryTransactionRow
                    {
                        Id = txId,
                        UserId = ownerId,
                        InventoryItemId = package2Id, // mismatches package1Id
                        OperationId = opId,
                        LineNumber = 0,
                        Kind = "BrewUsage",
                        AmountDelta = -20m,
                        Reason = "Wrong package movement",
                        CreatedAt = baseNow,
                    }
                );
                session.Allocations.Add(
                    new UsageLedgerAllocationRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        UsageId = usageId,
                        InventoryItemId = package1Id,
                        TransactionId = txId,
                        OperationId = opId,
                        LineNumber = 0,
                        ConsumedDelta = 20m,
                        Kind = "StockEffect",
                        CreatedAt = baseNow,
                    }
                );
                break;

            case "wrong-operation":
                session.Transactions.Add(
                    new InventoryTransactionRow
                    {
                        Id = txId,
                        UserId = ownerId,
                        InventoryItemId = package1Id,
                        OperationId = Guid.NewGuid(), // mismatches opId
                        LineNumber = 0,
                        Kind = "BrewUsage",
                        AmountDelta = -20m,
                        Reason = "Wrong operation movement",
                        CreatedAt = baseNow,
                    }
                );
                session.Allocations.Add(
                    new UsageLedgerAllocationRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        UsageId = usageId,
                        InventoryItemId = package1Id,
                        TransactionId = txId,
                        OperationId = opId,
                        LineNumber = 0,
                        ConsumedDelta = 20m,
                        Kind = "StockEffect",
                        CreatedAt = baseNow,
                    }
                );
                break;

            case "empty-operation":
                session.Transactions.Add(
                    new InventoryTransactionRow
                    {
                        Id = txId,
                        UserId = ownerId,
                        InventoryItemId = package1Id,
                        OperationId = Guid.Empty,
                        LineNumber = 0,
                        Kind = "BrewUsage",
                        AmountDelta = -20m,
                        Reason = "Empty operation movement",
                        CreatedAt = baseNow,
                    }
                );
                session.Allocations.Add(
                    new UsageLedgerAllocationRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        UsageId = usageId,
                        InventoryItemId = package1Id,
                        TransactionId = txId,
                        OperationId = Guid.Empty,
                        LineNumber = 0,
                        ConsumedDelta = 20m,
                        Kind = "StockEffect",
                        CreatedAt = baseNow,
                    }
                );
                break;

            case "wrong-kind-manual":
            case "wrong-kind-receipt":
            case "wrong-kind-waste":
            case "wrong-kind-return":
            {
                var badKind = scenario switch
                {
                    "wrong-kind-manual" => "ManualAdjustment",
                    "wrong-kind-receipt" => "Receipt",
                    "wrong-kind-waste" => "Waste",
                    _ => "Return",
                };
                AddBaseValidStockEffect(20m, opId, txId, kind: badKind);
                break;
            }

            case "brew-usage-positive-return":
            {
                AddBaseValidStockEffect(30m, opId, txId);
                var op2 = Guid.NewGuid();
                var tx2 = Guid.NewGuid();
                session.Transactions.Add(
                    new InventoryTransactionRow
                    {
                        Id = tx2,
                        UserId = ownerId,
                        InventoryItemId = package1Id,
                        OperationId = op2,
                        LineNumber = 0,
                        Kind = "BrewUsage", // BrewUsage cannot be positive return
                        AmountDelta = 10m,
                        Reason = "Invalid positive BrewUsage",
                        CreatedAt = baseNow.AddSeconds(1),
                    }
                );
                session.Allocations.Add(
                    new UsageLedgerAllocationRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        UsageId = usageId,
                        InventoryItemId = package1Id,
                        TransactionId = tx2,
                        OperationId = op2,
                        LineNumber = 0,
                        ConsumedDelta = -10m,
                        Kind = "StockEffect",
                        CreatedAt = baseNow.AddSeconds(1),
                    }
                );
                break;
            }

            case "dup-on-other-usage-stock-effect":
            case "dup-on-other-usage-associate":
            {
                AddBaseValidStockEffect(20m, opId, txId);
                var otherUsageId = Guid.NewGuid();
                session.Allocations.Add(
                    new UsageLedgerAllocationRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        UsageId = otherUsageId,
                        InventoryItemId = package1Id,
                        TransactionId = txId,
                        OperationId = Guid.NewGuid(),
                        LineNumber = 0,
                        ConsumedDelta = 20m,
                        Kind =
                            scenario == "dup-on-other-usage-stock-effect"
                                ? "StockEffect"
                                : "Associate",
                        CreatedAt = baseNow.AddSeconds(1),
                    }
                );
                break;
            }

            case "dup-same-usage-associate":
                AddBaseValidStockEffect(20m, opId, txId);
                session.Allocations.Add(
                    new UsageLedgerAllocationRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        UsageId = usageId,
                        InventoryItemId = package1Id,
                        TransactionId = txId,
                        OperationId = Guid.NewGuid(),
                        LineNumber = 1,
                        ConsumedDelta = 10m,
                        Kind = "Associate",
                        CreatedAt = baseNow.AddSeconds(1),
                    }
                );
                break;
        }

        var beforeSnapshot = session.CaptureSnapshot();
        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRecordImpactRepo(
            session,
            db,
            new TestUsageConfirmationContext(),
            new MutableTimeProvider(baseNow)
        );

        var result = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd($"neg-{scenario}", usageId, 1L, voidUsage: true)
        );

        Assert.False(result.IsSuccess, $"Expected failure for {scenario}");
        Assert.Equal(CommandFailureKind.InvalidData, result.Error!.Kind);
        Assert.Equal("UsageLedgerAllocation", result.Error.Field);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.True(session.RollbackCount > 0);
        AssertSnapshotsEqual(beforeSnapshot, session.CaptureSnapshot());
    }

    [Fact]
    public async Task BrewSessionUsageCorrection_allows_real_record_increase_decrease_swap_void_different_line_numbers_and_replay()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        var pkg1 = session.Packages.Single(p => p.Id == package1Id);
        var pkg2 = session.Packages.Single(p => p.Id == package2Id);
        pkg1.CurrentAmount = 100m;
        pkg2.CurrentAmount = 100m;

        var clock = new MutableTimeProvider(baseNow);
        var ctx = new TestUsageConfirmationContext();
        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRecordImpactRepo(session, db, ctx, clock);

        // 1. Real Record 20g (BrewUsage -20, StockEffect +20)
        var rec = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd("pos-rec-20", 1L, "Tracked", package1Id, amount: 20m)
        );
        Assert.True(rec.IsSuccess, $"rec failed: {rec.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, rec.Value!.Status);
        var usageId = rec.Value.Usage!.UsageId;
        Assert.Equal(80m, pkg1.CurrentAmount);

        // 2. Increase 20g -> 30g (Correction -10, StockEffect +10)
        var inc = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("pos-inc-30", usageId, 2L, newAmount: 30m)
        );
        Assert.True(inc.IsSuccess, $"inc failed: {inc.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, inc.Value!.Status);
        Assert.Equal(70m, pkg1.CurrentAmount);

        // 3. Decrease 30g -> 25g (Correction +5, StockEffect -5)
        var dec = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("pos-dec-25", usageId, 3L, newAmount: 25m)
        );
        Assert.True(dec.IsSuccess, $"dec failed: {dec.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, dec.Value!.Status);
        Assert.Equal(75m, pkg1.CurrentAmount);

        // Verify different LineNumber between allocation and movement is allowed
        var decAlloc = session.Allocations.Single(a =>
            a.OperationId == dec.Value.OperationId && a.Kind == "StockEffect"
        );
        decAlloc.LineNumber = 7; // differs from tx.LineNumber (0)

        // 4. PackageSwap 25g -> package2Id (returns 25g to pkg1, deducts 25g from pkg2)
        var swap = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd(
                "pos-swap-25",
                usageId,
                4L,
                newAmount: 25m,
                replacementPackageId: package2Id
            )
        );
        Assert.True(swap.IsSuccess, $"swap failed: {swap.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, swap.Value!.Status);
        Assert.Equal(100m, pkg1.CurrentAmount);
        Assert.Equal(75m, pkg2.CurrentAmount);
        var swappedUsageId = swap.Value.Usage!.UsageId;

        // 5. Void swapped usage (returns 25g to pkg2) + idempotent replay
        var voidCmd = CreateCorrectCmd("pos-void-swapped", swappedUsageId, 5L, voidUsage: true);
        var voidRes = await repo.CorrectIngredientUsageAsync(ownerId, voidCmd);
        Assert.True(voidRes.IsSuccess, $"voidRes failed: {voidRes.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, voidRes.Value!.Status);
        Assert.Equal(100m, pkg2.CurrentAmount);

        var replayRes = await repo.CorrectIngredientUsageAsync(ownerId, voidCmd);
        Assert.True(replayRes.IsSuccess, $"replayRes failed: {replayRes.Error}");
        Assert.True(replayRes.Value!.WasReplayed);
        Assert.Equal(100m, pkg2.CurrentAmount);
    }

    [Fact]
    public async Task BrewSessionUsageCorrection_preserves_partial_shared_standalone_associations_and_mixed_correction_replay()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        var pkg1 = session.Packages.Single(p => p.Id == package1Id);
        var pkg2 = session.Packages.Single(p => p.Id == package2Id);
        pkg1.CurrentAmount = 100m;
        pkg2.CurrentAmount = 100m;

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
                AmountDelta = -50m,
                Reason = "Standalone hop weighing",
                CreatedAt = baseNow.AddMinutes(-5),
            }
        );

        var clock = new MutableTimeProvider(baseNow);
        var ctx = new TestUsageConfirmationContext();
        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRecordImpactRepo(session, db, ctx, clock);

        // Two usages sharing the same standalone -50g transaction (20g + 15g)
        var assoc1 = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "shared-assoc-1",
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
        Assert.True(assoc1.IsSuccess, $"assoc1 failed: {assoc1.Error}");
        var usage1Id = assoc1.Value!.Usage!.UsageId;

        var assoc2 = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "shared-assoc-2",
                validHash,
                sessionId,
                2L,
                standaloneTxId,
                15m,
                planIngId,
                null,
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: false,
                OutsidePlan: false
            )
        );
        Assert.True(assoc2.IsSuccess, $"assoc2 failed: {assoc2.Error}");
        var usage2Id = assoc2.Value!.Usage!.UsageId;
        Assert.Equal(100m, pkg1.CurrentAmount);

        // Increase usage1 from 20g -> 30g (adds StockEffect +10g, pkg1 -> 90g)
        var inc1 = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("shared-inc-1", usage1Id, 3L, newAmount: 30m)
        );
        Assert.True(inc1.IsSuccess, $"inc1 failed: {inc1.Error}");
        Assert.Equal(90m, pkg1.CurrentAmount);

        // Decrease usage1 from 30g -> 15g (returns 10g physical first, reverses 5g associate; pkg1 -> 100g)
        var dec1 = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("shared-dec-1", usage1Id, 4L, newAmount: 15m)
        );
        Assert.True(dec1.IsSuccess, $"dec1 failed: {dec1.Error}");
        Assert.Equal(100m, pkg1.CurrentAmount);

        // PackageSwap usage1 (remaining 15g Associate -> ReverseAssociation, no refund on pkg1; deducts 15g on pkg2)
        var swapCmd = CreateCorrectCmd(
            "shared-swap-1",
            usage1Id,
            5L,
            newAmount: 15m,
            replacementPackageId: package2Id
        );
        var swap1 = await repo.CorrectIngredientUsageAsync(ownerId, swapCmd);
        Assert.True(swap1.IsSuccess, $"swap1 failed: {swap1.Error}");
        Assert.Equal(100m, pkg1.CurrentAmount);
        Assert.Equal(85m, pkg2.CurrentAmount);

        // Replay swap1
        var swap1Replay = await repo.CorrectIngredientUsageAsync(ownerId, swapCmd);
        Assert.True(swap1Replay.IsSuccess, $"swap1Replay failed: {swap1Replay.Error}");
        Assert.True(swap1Replay.Value!.WasReplayed);
        Assert.Equal(85m, pkg2.CurrentAmount);

        // Void usage2 (pure Associate -> ReverseAssociation only, no stock refund)
        var void2 = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("shared-void-2", usage2Id, 6L, voidUsage: true)
        );
        Assert.True(void2.IsSuccess, $"void2 failed: {void2.Error}");
        Assert.Equal(100m, pkg1.CurrentAmount);
    }

    [Fact]
    public void BrewSessionUsageCorrection_stock_effect_validation_queries_translate_cleanly_offline()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=brewbot_offline_translation_only")
            .Options;
        using var db = new BrewBotDbContext(options);
        var batchTxIds = new List<Guid> { Guid.NewGuid(), Guid.NewGuid() };
        var batchAllocIds = new List<Guid> { Guid.NewGuid(), Guid.NewGuid() };

        var txSql = db.Set<InventoryTransactionRow>()
            .AsNoTracking()
            .Where(t => t.UserId == ownerId && batchTxIds.Contains(t.Id))
            .Select(t => new
            {
                t.Id,
                t.UserId,
                t.InventoryItemId,
                t.OperationId,
                t.Kind,
                t.AmountDelta,
            })
            .ToQueryString();

        var dupSql = db.Set<UsageLedgerAllocationRow>()
            .AsNoTracking()
            .Where(a =>
                a.UserId == ownerId
                && batchTxIds.Contains(a.TransactionId)
                && !batchAllocIds.Contains(a.Id)
            )
            .ToQueryString();

        Assert.Contains("inventory_transaction", txSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", txSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("amount_delta", txSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ANY", txSql, StringComparison.OrdinalIgnoreCase);

        Assert.Contains("usage_ledger_allocation", dupSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", dupSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("transaction_id", dupSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ANY", dupSql, StringComparison.OrdinalIgnoreCase);
    }
}
