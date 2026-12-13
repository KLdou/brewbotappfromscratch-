using System.Data.Common;
using System.Text;
using BrewBotApp.Application.Account;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Balances;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Packages;
using BrewBotApp.Application.Inventory.Queries;
using BrewBotApp.Application.Inventory.Receipts;
using BrewBotApp.Application.Inventory.Waste;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Application.Recipes;
using BrewBotApp.Application.WaterChemistry;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class InventoryWasteDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Six_acceptance_cases_replay_and_noncommitting_outcomes_preserve_exact_db_state()
    {
        await AssertOwnedDatabaseIdentityAsync();

        var ownerId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        var planA = Guid.NewGuid();
        var seed = await SeedOwnerCanonicalAndPlanInfrastructureAsync(
            ownerId,
            canonicalId,
            $"hops.{canonicalId:N}"
        );

        // Package 1: 100 g with 60 g pinned to plan A
        var pkg1 = await SeedPackageAsync(ownerId, canonicalId, 100m, "g");
        var res1Id = await SeedReservationAsync(seed, planA, canonicalId, pkg1, 60m, "g", "Active");

        // Case 1: Requested(30 g) commits 70 g without warning
        var rawClock1 = new DateTimeOffset(
            2026,
            12,
            2,
            16,
            10,
            20,
            123,
            TimeSpan.FromHours(3)
        ).AddTicks(4567);
        var expectedCommitted1 = TruncateToUtcMicroseconds(rawClock1);
        var occurredRaw = new DateTimeOffset(
            2026,
            12,
            2,
            15,
            30,
            0,
            500,
            TimeSpan.FromHours(2)
        ).AddTicks(89);
        var expectedOccurred = TruncateToUtcMicroseconds(occurredRaw);

        RecordInventoryWasteResult res30;
        await using (
            var scope = this.CreateScopedSession(ownerId, new FixedTimeProvider(rawClock1))
        )
        {
            var result = await scope
                .ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
                .RecordWasteAsync(
                    new RecordInventoryWasteCommand(
                        "waste-req-30",
                        pkg1,
                        30m,
                        "g",
                        1L,
                        InventoryWasteIntent.Requested,
                        "  Damaged   bag corner  ",
                        occurredRaw
                    )
                );
            Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
            res30 = result.Value!;
        }

        Assert.Equal(RecordInventoryWasteStatus.Committed, res30.Status);
        Assert.False(res30.WasReplayed);
        Assert.Equal(100m, res30.PreviousAmount);
        Assert.Equal(30m, res30.RequestedAmount);
        Assert.Equal(70m, res30.RemainingAmount);
        Assert.Equal(-30m, res30.DeltaAmount);
        Assert.Equal("g", res30.Unit);
        Assert.Equal(2L, res30.PackageConcurrencyVersion);
        Assert.Equal(expectedCommitted1, res30.CommittedAt);
        Assert.Null(res30.MissingPhysicalAmount);
        Assert.Empty(res30.Shortfalls);

        await using (var verify = this.fixture.CreateRuntimeContext())
        {
            var op = await verify
                .Set<DomainOperationRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == res30.OperationId);
            Assert.Equal("RecordInventoryWaste", op.Kind);
            Assert.Equal("Committed", op.Status);
            Assert.Equal(expectedCommitted1, op.CommittedAt);

            var tx = await verify
                .Set<InventoryTransactionRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == res30.InventoryTransactionId);
            Assert.Equal(res30.OperationId, tx.OperationId);
            Assert.Equal(0, tx.LineNumber);
            Assert.Equal("Waste", tx.Kind);
            Assert.Equal(-30m, tx.AmountDelta);
            Assert.Null(tx.CorrectionOfId);
            Assert.Equal(expectedOccurred, tx.OccurredAt);
            Assert.Equal("Damaged   bag corner", tx.Reason);

            var audit = await verify
                .Set<DomainAuditRow>()
                .AsNoTracking()
                .SingleAsync(x => x.OperationId == res30.OperationId);
            Assert.Equal("InventoryItem", audit.EntityKind);
            Assert.Equal(pkg1, audit.EntityId);
            Assert.Equal("InventoryWasteRecorded", audit.Action);
            using (audit.Details)
            {
                var root = audit.Details!.RootElement;
                Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
                Assert.Equal(100m, root.GetProperty("previousAmount").GetDecimal());
                Assert.Equal(70m, root.GetProperty("remainingAmount").GetDecimal());
                Assert.Empty(root.GetProperty("shortfalls").EnumerateArray());
            }

            var item = await verify.InventoryItems.AsNoTracking().SingleAsync(x => x.Id == pkg1);
            Assert.Equal(70m, item.CurrentAmount);
            Assert.Equal(2L, item.ConcurrencyVersion);
            Assert.Null(item.ArchivedAt);

            var reservation = await verify
                .Set<InventoryReservationRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == res1Id);
            Assert.Equal(60m, reservation.ReservedAmount);
            Assert.Equal("Active", reservation.Status);
        }

        // Case 2: Fresh 100 g + 60 g pinned -> Requested(40 g) commits 60 g at exact coverage
        var pkg2 = await SeedPackageAsync(ownerId, canonicalId, 100m, "g");
        var planA2 = Guid.NewGuid();
        await SeedReservationAsync(seed, planA2, null, pkg2, 60m, "g", "Active");

        await using (var scope = this.CreateScopedSession(ownerId))
        {
            var result = await scope
                .ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
                .RecordWasteAsync(
                    new RecordInventoryWasteCommand(
                        "waste-req-40",
                        pkg2,
                        40m,
                        "g",
                        1L,
                        InventoryWasteIntent.Requested,
                        "Trimmed oxidized portion"
                    )
                );
            Assert.True(result.IsSuccess);
            Assert.Equal(RecordInventoryWasteStatus.Committed, result.Value!.Status);
            Assert.Equal(60m, result.Value.RemainingAmount);
            Assert.Empty(result.Value.Shortfalls);
        }

        // Case 3, 4, 5, 6 on fresh package 3: 100 g + 60 g pinned to planA3
        var pkg3 = await SeedPackageAsync(ownerId, canonicalId, 100m, "g");
        var planA3 = Guid.NewGuid();
        var res3Id = await SeedReservationAsync(seed, planA3, null, pkg3, 60m, "g", "Active");

        // Case 5 & 6: Requested(110 g) and AlreadyDiscarded(110 g) return InsufficientPhysicalStock (10 g) with zero writes
        foreach (
            var (key, intent) in new[]
            {
                ("waste-insuff-req", InventoryWasteIntent.Requested),
                ("waste-insuff-disc", InventoryWasteIntent.AlreadyDiscarded),
            }
        )
        {
            await using var scope = this.CreateScopedSession(ownerId);
            var result = await scope
                .ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
                .RecordWasteAsync(
                    new RecordInventoryWasteCommand(
                        key,
                        pkg3,
                        110m,
                        "g",
                        1L,
                        intent,
                        "Over-reported spill"
                    )
                );
            Assert.True(result.IsSuccess);
            var val = result.Value!;
            Assert.Equal(RecordInventoryWasteStatus.InsufficientPhysicalStock, val.Status);
            Assert.Null(val.OperationId);
            Assert.Null(val.InventoryTransactionId);
            Assert.Equal(100m, val.PreviousAmount);
            Assert.Equal(110m, val.RequestedAmount);
            Assert.Null(val.RemainingAmount);
            Assert.Null(val.DeltaAmount);
            Assert.Equal(1L, val.PackageConcurrencyVersion);
            Assert.Null(val.CommittedAt);
            Assert.False(val.WasReplayed);
            Assert.Equal(10m, val.MissingPhysicalAmount);
            Assert.Empty(val.Shortfalls);
        }

        // Case 3: Requested(50 g) returns ConfirmationRequired with 10 g shortage and consumes no key or stock
        for (var attempt = 0; attempt < 2; attempt++)
        {
            await using var scope = this.CreateScopedSession(ownerId);
            var result = await scope
                .ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
                .RecordWasteAsync(
                    new RecordInventoryWasteCommand(
                        "waste-confirm-50",
                        pkg3,
                        50m,
                        "g",
                        1L,
                        InventoryWasteIntent.Requested,
                        "Planned discard check"
                    )
                );
            Assert.True(result.IsSuccess);
            var val = result.Value!;
            Assert.Equal(RecordInventoryWasteStatus.ConfirmationRequired, val.Status);
            Assert.Null(val.OperationId);
            Assert.Null(val.InventoryTransactionId);
            Assert.Equal(100m, val.PreviousAmount);
            Assert.Equal(50m, val.RequestedAmount);
            Assert.Null(val.RemainingAmount);
            Assert.Null(val.DeltaAmount);
            Assert.Equal(1L, val.PackageConcurrencyVersion);
            Assert.Null(val.CommittedAt);
            Assert.False(val.WasReplayed);
            Assert.Null(val.MissingPhysicalAmount);
            var shortfall = Assert.Single(val.Shortfalls);
            Assert.Equal(InventoryBalanceShortfallScope.Package, shortfall.Scope);
            Assert.Equal(10m, shortfall.MissingAmount);
            Assert.Equal([planA3], shortfall.BrewPlanIds);
        }

        await using (var verifyNoEffects = this.fixture.CreateRuntimeContext())
        {
            Assert.Equal(
                0,
                await verifyNoEffects
                    .Set<InventoryTransactionRow>()
                    .CountAsync(x => x.UserId == ownerId && x.InventoryItemId == pkg3)
            );
            Assert.Equal(
                0,
                await verifyNoEffects
                    .Set<DomainAuditRow>()
                    .CountAsync(x => x.UserId == ownerId && x.EntityId == pkg3)
            );
            Assert.Equal(
                0,
                await verifyNoEffects
                    .Set<DomainOperationRow>()
                    .CountAsync(x =>
                        x.UserId == ownerId
                        && (
                            x.IdempotencyKey == "waste-confirm-50"
                            || x.IdempotencyKey == "waste-insuff-req"
                            || x.IdempotencyKey == "waste-insuff-disc"
                        )
                    )
            );
            var item = await verifyNoEffects
                .InventoryItems.AsNoTracking()
                .SingleAsync(x => x.Id == pkg3);
            Assert.Equal(100m, item.CurrentAmount);
            Assert.Equal(1L, item.ConcurrencyVersion);
        }

        // Case 4: AlreadyDiscarded(50 g) using same unconsumed key commits 50 g and emits 10 g warning
        RecordInventoryWasteResult disc50;
        await using (var scope = this.CreateScopedSession(ownerId))
        {
            var result = await scope
                .ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
                .RecordWasteAsync(
                    new RecordInventoryWasteCommand(
                        "waste-confirm-50",
                        pkg3,
                        50m,
                        "g",
                        1L,
                        InventoryWasteIntent.AlreadyDiscarded,
                        "Confirmed already thrown away"
                    )
                );
            Assert.True(result.IsSuccess);
            disc50 = result.Value!;
        }

        Assert.Equal(RecordInventoryWasteStatus.Committed, disc50.Status);
        Assert.False(disc50.WasReplayed);
        Assert.Equal(100m, disc50.PreviousAmount);
        Assert.Equal(50m, disc50.RemainingAmount);
        Assert.Equal(-50m, disc50.DeltaAmount);
        Assert.Equal(2L, disc50.PackageConcurrencyVersion);
        var discShortfall = Assert.Single(disc50.Shortfalls);
        Assert.Equal(InventoryBalanceShortfallScope.Package, discShortfall.Scope);
        Assert.Equal(10m, discShortfall.MissingAmount);
        Assert.Equal([planA3], discShortfall.BrewPlanIds);

        // Mutate stock later, release reservation, and archive pkg3; replay with equivalent 0.050 kg returns immutable snapshot
        await using (var laterScope = this.CreateScopedSession(ownerId))
        {
            var balanceRes = await laterScope
                .ServiceProvider.GetRequiredService<IInventoryBalanceCommands>()
                .CorrectPackageBalanceAsync(
                    new CorrectInventoryPackageBalanceCommand(
                        "after-waste-recount",
                        pkg3,
                        80m,
                        "g",
                        2L
                    )
                );
            Assert.True(balanceRes.IsSuccess);
        }

        await using (var mutateCtx = this.fixture.CreateRuntimeContext())
        {
            var resRow = await mutateCtx
                .Set<InventoryReservationRow>()
                .SingleAsync(x => x.Id == res3Id);
            resRow.Status = "Released";
            resRow.ReservedAmount = 0m;
            var itemRow = await mutateCtx.InventoryItems.SingleAsync(x => x.Id == pkg3);
            itemRow.ArchivedAt = new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero);
            await mutateCtx.SaveChangesAsync();
        }

        await using (var replayScope = this.CreateScopedSession(ownerId))
        {
            var replayed = await replayScope
                .ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
                .RecordWasteAsync(
                    new RecordInventoryWasteCommand(
                        "waste-confirm-50",
                        pkg3,
                        0.050m,
                        "kg",
                        1L,
                        InventoryWasteIntent.AlreadyDiscarded,
                        "Confirmed already thrown away"
                    )
                );
            Assert.True(replayed.IsSuccess);
            var val = replayed.Value!;
            Assert.True(val.WasReplayed);
            Assert.Equal(disc50.OperationId, val.OperationId);
            Assert.Equal(disc50.InventoryTransactionId, val.InventoryTransactionId);
            Assert.Equal(100m, val.PreviousAmount);
            Assert.Equal(50m, val.RequestedAmount);
            Assert.Equal(50m, val.RemainingAmount);
            Assert.Equal(-50m, val.DeltaAmount);
            Assert.Equal(2L, val.PackageConcurrencyVersion);
            Assert.Equal(disc50.CommittedAt, val.CommittedAt);
            var replayedShortfall = Assert.Single(val.Shortfalls);
            Assert.Equal(10m, replayedShortfall.MissingAmount);
            Assert.Equal([planA3], replayedShortfall.BrewPlanIds);
        }
    }

    [Fact]
    public async Task Shared_pool_exclusions_partial_fulfillment_and_zero_without_archive()
    {
        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        var canonicalTarget = Guid.NewGuid();
        var canonicalOther = Guid.NewGuid();

        var seedA = await SeedOwnerCanonicalAndPlanInfrastructureAsync(
            ownerA,
            canonicalTarget,
            $"target.{canonicalTarget:N}"
        );
        var seedB = await SeedOwnerCanonicalAndPlanInfrastructureAsync(
            ownerB,
            canonicalOther,
            $"other.{canonicalOther:N}"
        );

        var p1 = await SeedPackageAsync(ownerA, canonicalTarget, 100m, "g");
        var p2 = await SeedPackageAsync(ownerA, canonicalTarget, 70m, "g");
        var pFree = await SeedPackageAsync(ownerA, null, 30m, "g");

        // Excluded packages: archived, other unit, unrelated canonical, foreign owner
        await SeedPackageAsync(
            ownerA,
            canonicalTarget,
            500m,
            "g",
            archivedAt: new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero)
        );
        var otherUnitPkg = await SeedPackageAsync(ownerA, canonicalTarget, 500m, "ml");
        var otherCanonicalPkg = await SeedPackageAsync(ownerA, canonicalOther, 500m, "g");
        var foreignPkg = await SeedPackageAsync(ownerB, canonicalTarget, 500m, "g");

        var planA = Guid.NewGuid();
        var planB = Guid.NewGuid();
        var planC = Guid.NewGuid();
        var planD = Guid.NewGuid();

        await SeedReservationAsync(seedA, planA, canonicalTarget, p1, 40m, "g", "Active");
        // Partial fulfillment: Required 100, Fulfilled 70, Reserved 30 -> uses 30 g
        await SeedReservationAsync(
            seedA,
            planD,
            canonicalTarget,
            p2,
            30m,
            "g",
            "Active",
            requiredAmount: 100m,
            fulfilledAmount: 70m
        );
        await SeedReservationAsync(
            seedA,
            planB,
            canonicalTarget,
            null,
            60m,
            "g",
            "Active",
            expiresAt: new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero)
        );
        await SeedReservationAsync(seedA, planC, canonicalTarget, null, 30m, "g", "Active");

        // Excluded reservations
        await SeedReservationAsync(seedA, Guid.NewGuid(), canonicalTarget, p1, 0m, "g", "Released");
        await SeedReservationAsync(seedA, Guid.NewGuid(), canonicalTarget, null, 0m, "g", "Active");
        await SeedReservationAsync(
            seedA,
            Guid.NewGuid(),
            canonicalTarget,
            otherUnitPkg,
            10m,
            "ml",
            "Active"
        );
        await SeedReservationAsync(
            seedA,
            Guid.NewGuid(),
            canonicalOther,
            otherCanonicalPkg,
            10m,
            "g",
            "Active"
        );
        await SeedReservationAsync(
            seedB,
            Guid.NewGuid(),
            canonicalTarget,
            foreignPkg,
            999m,
            "g",
            "Active"
        );

        Guid[] expectedPoolPlans = [.. new[] { planB, planC }.OrderBy(id => id)];

        await using (var reqScope = this.CreateScopedSession(ownerA))
        {
            var reqRes = await reqScope
                .ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
                .RecordWasteAsync(
                    new RecordInventoryWasteCommand(
                        "pool-req-20",
                        p1,
                        20m,
                        "g",
                        1L,
                        InventoryWasteIntent.Requested,
                        "Check shared pool impact"
                    )
                );
            Assert.True(reqRes.IsSuccess);
            Assert.Equal(RecordInventoryWasteStatus.ConfirmationRequired, reqRes.Value!.Status);
            var shortfall = Assert.Single(reqRes.Value.Shortfalls);
            Assert.Equal(InventoryBalanceShortfallScope.CanonicalPool, shortfall.Scope);
            Assert.Equal(10m, shortfall.MissingAmount);
            Assert.Equal(expectedPoolPlans, shortfall.BrewPlanIds);
        }

        await using (var discScope = this.CreateScopedSession(ownerA))
        {
            var discRes = await discScope
                .ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
                .RecordWasteAsync(
                    new RecordInventoryWasteCommand(
                        "pool-disc-20",
                        p1,
                        20m,
                        "g",
                        1L,
                        InventoryWasteIntent.AlreadyDiscarded,
                        "Spilled 20 g"
                    )
                );
            Assert.True(discRes.IsSuccess);
            Assert.Equal(RecordInventoryWasteStatus.Committed, discRes.Value!.Status);
            Assert.Equal(80m, discRes.Value.RemainingAmount);
            var shortfall = Assert.Single(discRes.Value.Shortfalls);
            Assert.Equal(InventoryBalanceShortfallScope.CanonicalPool, shortfall.Scope);
            Assert.Equal(10m, shortfall.MissingAmount);
            Assert.Equal(expectedPoolPlans, shortfall.BrewPlanIds);
        }

        // Exact drain to zero leaves package unarchived
        await using (var zeroScope = this.CreateScopedSession(ownerA))
        {
            var zeroRes = await zeroScope
                .ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
                .RecordWasteAsync(
                    new RecordInventoryWasteCommand(
                        "zero-no-archive",
                        pFree,
                        30m,
                        "g",
                        1L,
                        InventoryWasteIntent.Requested,
                        "Finished remaining bag"
                    )
                );
            Assert.True(zeroRes.IsSuccess);
            Assert.Equal(RecordInventoryWasteStatus.Committed, zeroRes.Value!.Status);
            Assert.Equal(0m, zeroRes.Value.RemainingAmount);
            Assert.Empty(zeroRes.Value.Shortfalls);
        }

        await using (var verify = this.fixture.CreateRuntimeContext())
        {
            var pkgZero = await verify
                .InventoryItems.AsNoTracking()
                .SingleAsync(x => x.Id == pFree);
            Assert.Equal(0m, pkgZero.CurrentAmount);
            Assert.Null(pkgZero.ArchivedAt);
        }
    }

    [Fact]
    public async Task Package_errors_key_conflicts_and_precommit_rollback_work_atomically()
    {
        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        await SeedOwnerCanonicalAndPlanInfrastructureAsync(
            ownerA,
            canonicalId,
            $"err.{canonicalId:N}"
        );
        await SeedOwnerOnlyAsync(ownerB);

        var activePkg = await SeedPackageAsync(ownerA, canonicalId, 100m, "g");
        var archivedPkg = await SeedPackageAsync(
            ownerA,
            canonicalId,
            50m,
            "g",
            archivedAt: new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero)
        );
        var foreignPkg = await SeedPackageAsync(ownerB, canonicalId, 50m, "g");
        var maxVersionPkg = await SeedPackageAsync(
            ownerA,
            canonicalId,
            50m,
            "g",
            concurrencyVersion: long.MaxValue
        );

        // Existing committed receipt and waste keys for conflict checks
        await using (var seedOps = this.CreateScopedSession(ownerA))
        {
            var receipt = await seedOps
                .ServiceProvider.GetRequiredService<IInventoryReceiptCommands>()
                .RecordReceiptAsync(
                    new RecordInventoryReceiptCommand(
                        "existing-receipt-key",
                        "Cascade",
                        50m,
                        "g",
                        canonicalId
                    )
                );
            Assert.True(receipt.IsSuccess);

            var waste = await seedOps
                .ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
                .RecordWasteAsync(
                    new RecordInventoryWasteCommand(
                        "existing-waste-key",
                        activePkg,
                        10m,
                        "g",
                        1L,
                        InventoryWasteIntent.Requested,
                        "Damaged sample"
                    )
                );
            Assert.True(waste.IsSuccess);
        }

        (RecordInventoryWasteCommand Command, CommandError ExpectedError)[] rejectedCases =
        [
            (
                new RecordInventoryWasteCommand(
                    "err-unknown",
                    Guid.NewGuid(),
                    10m,
                    "g",
                    1L,
                    InventoryWasteIntent.Requested,
                    "Spoiled"
                ),
                new CommandError(CommandFailureKind.NotFound, "PackageId")
            ),
            (
                new RecordInventoryWasteCommand(
                    "err-foreign",
                    foreignPkg,
                    10m,
                    "g",
                    1L,
                    InventoryWasteIntent.Requested,
                    "Spoiled"
                ),
                new CommandError(CommandFailureKind.NotFound, "PackageId")
            ),
            (
                new RecordInventoryWasteCommand(
                    "err-archived",
                    archivedPkg,
                    10m,
                    "g",
                    1L,
                    InventoryWasteIntent.Requested,
                    "Spoiled"
                ),
                new CommandError(CommandFailureKind.Conflict, "PackageId")
            ),
            (
                new RecordInventoryWasteCommand(
                    "err-unit",
                    activePkg,
                    10m,
                    "ml",
                    2L,
                    InventoryWasteIntent.Requested,
                    "Spoiled"
                ),
                new CommandError(CommandFailureKind.InvalidRequest, "Unit")
            ),
            (
                new RecordInventoryWasteCommand(
                    "err-stale",
                    activePkg,
                    10m,
                    "g",
                    1L,
                    InventoryWasteIntent.Requested,
                    "Spoiled"
                ),
                new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion")
            ),
            (
                new RecordInventoryWasteCommand(
                    "err-max-ver",
                    maxVersionPkg,
                    10m,
                    "g",
                    long.MaxValue,
                    InventoryWasteIntent.Requested,
                    "Spoiled"
                ),
                new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion")
            ),
            (
                new RecordInventoryWasteCommand(
                    "existing-receipt-key",
                    activePkg,
                    10m,
                    "g",
                    2L,
                    InventoryWasteIntent.Requested,
                    "Spoiled"
                ),
                new CommandError(CommandFailureKind.Conflict, "IdempotencyKey")
            ),
            (
                new RecordInventoryWasteCommand(
                    "existing-waste-key",
                    activePkg,
                    10m,
                    "g",
                    1L,
                    InventoryWasteIntent.AlreadyDiscarded,
                    "Damaged sample"
                ),
                new CommandError(CommandFailureKind.Conflict, "IdempotencyKey")
            ),
        ];

        foreach (var (rejectedCommand, expectedError) in rejectedCases)
        {
            await using var errScope = this.CreateScopedSession(ownerA);
            var res = await errScope
                .ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
                .RecordWasteAsync(rejectedCommand);
            Assert.Equal(expectedError, res.Error);
        }

        // Flush failure before commit: observe all 4 flushed effects inside transaction, then roll back leaving zero new rows
        const string rollbackKey = "retry-after-drop";
        var writeCounter = new WriteCountingInterceptor();
        var failInterceptor = new FailBeforeCommitInterceptor(
            ownerA,
            activePkg,
            rollbackKey,
            expectedAmount: 70m
        );
        await using (
            var failScope = this.CreateScopedSession(
                ownerA,
                interceptors: [writeCounter, failInterceptor]
            )
        )
        {
            await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
                failScope
                    .ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
                    .RecordWasteAsync(
                        new RecordInventoryWasteCommand(
                            rollbackKey,
                            activePkg,
                            20m,
                            "g",
                            2L,
                            InventoryWasteIntent.AlreadyDiscarded,
                            "Dropped jar"
                        )
                    )
            );
        }

        Assert.True(failInterceptor.ObservedAllFourEffectsBeforeFailure);
        Assert.True(writeCounter.InsertsObserved >= 3);
        Assert.True(writeCounter.UpdatesObserved >= 1);

        await using (var verifyRolledBack = this.fixture.CreateRuntimeContext())
        {
            Assert.Equal(
                0,
                await verifyRolledBack
                    .Set<DomainOperationRow>()
                    .CountAsync(x => x.UserId == ownerA && x.IdempotencyKey == rollbackKey)
            );
            Assert.Equal(
                1,
                await verifyRolledBack
                    .Set<InventoryTransactionRow>()
                    .CountAsync(x =>
                        x.UserId == ownerA && x.InventoryItemId == activePkg && x.Kind == "Waste"
                    )
            );
            Assert.Equal(
                1,
                await verifyRolledBack
                    .Set<DomainAuditRow>()
                    .CountAsync(x =>
                        x.UserId == ownerA
                        && x.EntityId == activePkg
                        && x.Action == "InventoryWasteRecorded"
                    )
            );
            var item = await verifyRolledBack
                .InventoryItems.AsNoTracking()
                .SingleAsync(x => x.Id == activePkg);
            Assert.Equal(90m, item.CurrentAmount);
            Assert.Equal(2L, item.ConcurrencyVersion);
        }

        // Fresh-scope retry succeeds
        Guid retriedOperationId;
        await using (var retryScope = this.CreateScopedSession(ownerA))
        {
            var retryRes = await retryScope
                .ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
                .RecordWasteAsync(
                    new RecordInventoryWasteCommand(
                        rollbackKey,
                        activePkg,
                        20m,
                        "g",
                        2L,
                        InventoryWasteIntent.AlreadyDiscarded,
                        "Dropped jar"
                    )
                );
            Assert.True(retryRes.IsSuccess);
            Assert.Equal(RecordInventoryWasteStatus.Committed, retryRes.Value!.Status);
            Assert.False(retryRes.Value!.WasReplayed);
            Assert.Equal(70m, retryRes.Value.RemainingAmount);
            Assert.Equal(3L, retryRes.Value.PackageConcurrencyVersion);
            retriedOperationId = Assert.IsType<Guid>(retryRes.Value.OperationId);
        }

        await using (var verifyRetry = this.fixture.CreateRuntimeContext())
        {
            var operation = await verifyRetry
                .Set<DomainOperationRow>()
                .AsNoTracking()
                .SingleAsync(x => x.UserId == ownerA && x.IdempotencyKey == rollbackKey);
            Assert.Equal(retriedOperationId, operation.Id);
            var ledger = await verifyRetry
                .Set<InventoryTransactionRow>()
                .AsNoTracking()
                .SingleAsync(x => x.UserId == ownerA && x.OperationId == retriedOperationId);
            Assert.Equal(activePkg, ledger.InventoryItemId);
            Assert.Equal("Waste", ledger.Kind);
            Assert.Equal(-20m, ledger.AmountDelta);
            var audit = await verifyRetry
                .Set<DomainAuditRow>()
                .AsNoTracking()
                .SingleAsync(x => x.UserId == ownerA && x.OperationId == retriedOperationId);
            Assert.Equal(activePkg, audit.EntityId);
            Assert.Equal("InventoryWasteRecorded", audit.Action);
        }

        // Real DI scoped registration check with ValidateOnBuild & ValidateScopes
        await using (var diScope = this.CreateScopedSession(ownerA))
        {
            Assert.IsType<InventoryWasteCommands>(
                diScope.ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
            );
            Assert.IsType<InventoryWasteRepository>(
                diScope.ServiceProvider.GetRequiredService<IInventoryWasteRepository>()
            );
        }
    }

    [Fact]
    public async Task Concurrent_same_key_replays_and_same_package_or_pool_races_serialize()
    {
        var ownerId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        var seed = await SeedOwnerCanonicalAndPlanInfrastructureAsync(
            ownerId,
            canonicalId,
            $"race.{canonicalId:N}"
        );
        var package1 = await SeedPackageAsync(ownerId, canonicalId, 100m, "g");
        var package2 = await SeedPackageAsync(ownerId, canonicalId, 100m, "g");
        var poolPlan = Guid.NewGuid();
        await SeedReservationAsync(seed, poolPlan, canonicalId, null, 120m, "g", "Active");

        // 1. Two concurrent callers with same key serialize on advisory lock -> second replays
        var firstReady = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var releaseFirst = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var secondWaiting = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        using var cts1 = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        Task<CommandResult<RecordInventoryWasteResult>>? w1 = null;
        Task<CommandResult<RecordInventoryWasteResult>>? w2 = null;

        try
        {
            w1 = Task.Run(
                async () =>
                {
                    await using var scope = this.CreateScopedSession(
                        ownerId,
                        interceptor: new CommitBarrierInterceptor(firstReady, releaseFirst.Task)
                    );
                    return await scope
                        .ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
                        .RecordWasteAsync(
                            new RecordInventoryWasteCommand(
                                "same-key-waste-race",
                                package1,
                                20m,
                                "g",
                                1L,
                                InventoryWasteIntent.AlreadyDiscarded,
                                "Spilled"
                            ),
                            cts1.Token
                        );
                },
                cts1.Token
            );

            await WaitForSignalOrTaskAsync(firstReady.Task, w1, "Worker 1 commit barrier");

            w2 = Task.Run(
                async () =>
                {
                    await using var scope = this.CreateScopedSession(
                        ownerId,
                        interceptor: new LockAttemptObserverInterceptor(secondWaiting)
                    );
                    return await scope
                        .ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
                        .RecordWasteAsync(
                            new RecordInventoryWasteCommand(
                                "same-key-waste-race",
                                package1,
                                0.020m,
                                "kg",
                                1L,
                                InventoryWasteIntent.AlreadyDiscarded,
                                "Spilled"
                            ),
                            cts1.Token
                        );
                },
                cts1.Token
            );

            await WaitForSignalOrTaskAsync(secondWaiting.Task, w2, "Worker 2 advisory lock");
            Assert.False(w1.IsCompleted);
            releaseFirst.TrySetResult();

            var raceResults = await Task.WhenAll(w1, w2);
            Assert.True(raceResults[0].IsSuccess);
            Assert.True(raceResults[1].IsSuccess);
            Assert.False(raceResults[0].Value!.WasReplayed);
            Assert.True(raceResults[1].Value!.WasReplayed);
            Assert.Equal(raceResults[0].Value!.OperationId, raceResults[1].Value!.OperationId);
        }
        finally
        {
            releaseFirst.TrySetResult();
            await DrainWorkersAsync(cts1, w1, w2);
        }

        // 2. Concurrent waste on package2 serializes behind owner stock lock and observes package1 = 80 g
        var p2Ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseP2 = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var p1Waiting = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using var cts2 = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        Task<CommandResult<RecordInventoryWasteResult>>? pw1 = null;
        Task<CommandResult<RecordInventoryWasteResult>>? pw2 = null;

        try
        {
            // p2: 100 -> 50 (total 130, demand 120, no shortfall)
            pw1 = Task.Run(
                async () =>
                {
                    await using var scope = this.CreateScopedSession(
                        ownerId,
                        interceptor: new CommitBarrierInterceptor(p2Ready, releaseP2.Task)
                    );
                    return await scope
                        .ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
                        .RecordWasteAsync(
                            new RecordInventoryWasteCommand(
                                "pool-waste-p2",
                                package2,
                                50m,
                                "g",
                                1L,
                                InventoryWasteIntent.AlreadyDiscarded,
                                "Moisture damage"
                            ),
                            cts2.Token
                        );
                },
                cts2.Token
            );

            await WaitForSignalOrTaskAsync(p2Ready.Task, pw1, "Pool worker 1 commit barrier");

            // p1: 80 -> 40 (total 90, demand 120 -> 30 g CanonicalPool shortfall, ConfirmationRequired)
            pw2 = Task.Run(
                async () =>
                {
                    await using var scope = this.CreateScopedSession(
                        ownerId,
                        interceptor: new LockAttemptObserverInterceptor(
                            p1Waiting,
                            matchCountBeforeSignal: 2
                        )
                    );
                    return await scope
                        .ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
                        .RecordWasteAsync(
                            new RecordInventoryWasteCommand(
                                "pool-waste-p1",
                                package1,
                                40m,
                                "g",
                                2L,
                                InventoryWasteIntent.Requested,
                                "Check pool"
                            ),
                            cts2.Token
                        );
                },
                cts2.Token
            );

            await WaitForSignalOrTaskAsync(p1Waiting.Task, pw2, "Pool worker 2 stock lock");
            Assert.False(pw1.IsCompleted);
            releaseP2.TrySetResult();

            var poolResults = await Task.WhenAll(pw1, pw2);
            Assert.True(poolResults[0].IsSuccess);
            Assert.Equal(RecordInventoryWasteStatus.Committed, poolResults[0].Value!.Status);
            Assert.Empty(poolResults[0].Value!.Shortfalls);
            Assert.True(poolResults[1].IsSuccess);
            Assert.Equal(
                RecordInventoryWasteStatus.ConfirmationRequired,
                poolResults[1].Value!.Status
            );
            var sf = Assert.Single(poolResults[1].Value!.Shortfalls);
            Assert.Equal(30m, sf.MissingAmount);
        }
        finally
        {
            releaseP2.TrySetResult();
            await DrainWorkersAsync(cts2, pw1, pw2);
        }

        // 3. Stale-version race on same package with two different keys
        var staleReady = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var releaseStale = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var staleWaiting = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using var cts3 = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        Task<CommandResult<RecordInventoryWasteResult>>? sw1 = null;
        Task<CommandResult<RecordInventoryWasteResult>>? sw2 = null;

        try
        {
            sw1 = Task.Run(
                async () =>
                {
                    await using var scope = this.CreateScopedSession(
                        ownerId,
                        interceptor: new CommitBarrierInterceptor(staleReady, releaseStale.Task)
                    );
                    return await scope
                        .ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
                        .RecordWasteAsync(
                            new RecordInventoryWasteCommand(
                                "stale-waste-1",
                                package1,
                                10m,
                                "g",
                                2L,
                                InventoryWasteIntent.AlreadyDiscarded,
                                "Spill 1"
                            ),
                            cts3.Token
                        );
                },
                cts3.Token
            );

            await WaitForSignalOrTaskAsync(staleReady.Task, sw1, "Stale race 1 commit barrier");

            sw2 = Task.Run(
                async () =>
                {
                    await using var scope = this.CreateScopedSession(
                        ownerId,
                        interceptor: new LockAttemptObserverInterceptor(
                            staleWaiting,
                            matchCountBeforeSignal: 2
                        )
                    );
                    return await scope
                        .ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
                        .RecordWasteAsync(
                            new RecordInventoryWasteCommand(
                                "stale-waste-2",
                                package1,
                                15m,
                                "g",
                                2L,
                                InventoryWasteIntent.AlreadyDiscarded,
                                "Spill 2"
                            ),
                            cts3.Token
                        );
                },
                cts3.Token
            );

            await WaitForSignalOrTaskAsync(staleWaiting.Task, sw2, "Stale race 2 stock lock");
            Assert.False(sw1.IsCompleted);
            releaseStale.TrySetResult();

            var staleResults = await Task.WhenAll(sw1, sw2);
            Assert.True(staleResults[0].IsSuccess);
            Assert.Equal(3L, staleResults[0].Value!.PackageConcurrencyVersion);
            Assert.Equal(
                new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion"),
                staleResults[1].Error
            );
        }
        finally
        {
            releaseStale.TrySetResult();
            await DrainWorkersAsync(cts3, sw1, sw2);
        }
    }

    [Fact]
    public async Task Pre_cancelled_token_throws_before_starting_transaction_or_sql()
    {
        var ownerId = Guid.NewGuid();
        await SeedOwnerOnlyAsync(ownerId);

        var counter = new WriteCountingInterceptor();
        await using var scope = this.CreateScopedSession(ownerId, interceptors: [counter]);
        var commands = scope.ServiceProvider.GetRequiredService<IInventoryWasteCommands>();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            commands.RecordWasteAsync(
                new RecordInventoryWasteCommand(
                    "cancel-1",
                    Guid.NewGuid(),
                    10m,
                    "g",
                    1L,
                    InventoryWasteIntent.Requested,
                    "Spoiled"
                ),
                cts.Token
            )
        );
        Assert.Equal(0, counter.TotalCommandsObserved);
    }

    private async Task AssertOwnedDatabaseIdentityAsync()
    {
        Assert.True(Encoding.UTF8.GetByteCount(this.fixture.Lease.DatabaseName) <= 63);
        await using var context = this.fixture.CreateRuntimeContext();
        await using var conn = context.Database.GetDbConnection();
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT current_database(), current_user";
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(this.fixture.Lease.DatabaseName, reader.GetString(0));
        Assert.Equal(this.fixture.Lease.RoleName, reader.GetString(1));
    }

    private async Task SeedOwnerOnlyAsync(Guid ownerId)
    {
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        await using var context = this.fixture.CreateRuntimeContext();
        context.AppUsers.Add(
            new AppUserRow
            {
                Id = ownerId,
                DisplayName = $"User {ownerId:N}",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            }
        );
        await context.SaveChangesAsync();
    }

    private async Task<(
        Guid OwnerId,
        Guid RecipeVersionId,
        Guid OperationId
    )> SeedOwnerCanonicalAndPlanInfrastructureAsync(
        Guid ownerId,
        Guid canonicalId,
        string canonicalKey
    )
    {
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var operationId = Guid.NewGuid();
        var recipeId = Guid.NewGuid();
        var recipeVersionId = Guid.NewGuid();

        await using var context = this.fixture.CreateRuntimeContext();
        context.AppUsers.Add(
            new AppUserRow
            {
                Id = ownerId,
                DisplayName = $"User {ownerId:N}",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            }
        );
        if (!await context.CanonicalIngredients.AnyAsync(c => c.Id == canonicalId))
        {
            context.CanonicalIngredients.Add(
                new CanonicalIngredientRow
                {
                    Id = canonicalId,
                    CanonicalKey = canonicalKey,
                    Kind = "Hop",
                    Name = $"Ingredient {canonicalId:N}",
                    Aliases = [],
                    IsActive = true,
                    DefaultStockMode = "Tracked",
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                }
            );
        }

        context
            .Set<DomainOperationRow>()
            .Add(
                new DomainOperationRow
                {
                    Id = operationId,
                    UserId = ownerId,
                    Kind = "SeedPlanInfra",
                    IdempotencyKey = $"seed-{operationId:N}",
                    RequestHash = new string('a', 64),
                    Status = "Committed",
                    CommittedAt = now,
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                }
            );
        context
            .Set<RecipeRow>()
            .Add(
                new RecipeRow
                {
                    Id = recipeId,
                    UserId = ownerId,
                    Name = "Seed Recipe",
                    State = "Proposed",
                    Visibility = "Private",
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                }
            );
        context
            .Set<RecipeVersionRow>()
            .Add(
                new RecipeVersionRow
                {
                    Id = recipeVersionId,
                    UserId = ownerId,
                    RecipeId = recipeId,
                    RevisionNumber = 1,
                    NameSnapshot = "Seed Recipe v1",
                    TargetVolumeMl = 20_000m,
                    TargetVolumeBasis = "IntoFermenter",
                    TargetOgBrix = 12m,
                    SourceKind = "Manual",
                    ProposalOperationId = operationId,
                    AcceptedAt = now,
                    CreatedAt = now,
                }
            );
        await context.SaveChangesAsync();
        return (ownerId, recipeVersionId, operationId);
    }

    private async Task<Guid> SeedPackageAsync(
        Guid ownerId,
        Guid? canonicalId,
        decimal amount,
        string unit,
        DateTimeOffset? archivedAt = null,
        long concurrencyVersion = 1L
    )
    {
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var packageId = Guid.NewGuid();
        await using var context = this.fixture.CreateRuntimeContext();
        context.InventoryItems.Add(
            new InventoryItemRow
            {
                Id = packageId,
                UserId = ownerId,
                CanonicalIngredientId = canonicalId,
                OriginalName = $"Package {packageId:N}",
                InitialAmount = amount > 0m ? amount : 100m,
                InitialUnit = unit,
                CurrentAmount = amount,
                IngredientKind = "Hop",
                PackageState = "Open",
                ArchivedAt = archivedAt,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = concurrencyVersion,
            }
        );
        await context.SaveChangesAsync();
        return packageId;
    }

    private async Task<Guid> SeedReservationAsync(
        (Guid OwnerId, Guid RecipeVersionId, Guid OperationId) seed,
        Guid brewPlanId,
        Guid? canonicalId,
        Guid? inventoryItemId,
        decimal reservedAmount,
        string unit,
        string status,
        DateTimeOffset? expiresAt = null,
        decimal? requiredAmount = null,
        decimal fulfilledAmount = 0m
    )
    {
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var revisionId = Guid.NewGuid();
        var planIngredientId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();
        var reqAmt = requiredAmount ?? (reservedAmount > 0m ? reservedAmount : 100m);

        await using var context = this.fixture.CreateRuntimeContext();
        await using var tx = await context.Database.BeginTransactionAsync();
        var plan = new BrewPlanRow
        {
            Id = brewPlanId,
            UserId = seed.OwnerId,
            SourceRecipeVersionId = seed.RecipeVersionId,
            SourceRecipeName = "Seed Recipe",
            Name = $"Plan {brewPlanId:N}",
            Status = "Planned",
            ScheduledOn = new DateOnly(2026, 12, 15),
            ScheduleTimeZone = "UTC",
            SchedulePrecision = "Date",
            CurrentRevisionId = revisionId,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };
        context.BrewPlans.Add(plan);
        await context.SaveChangesAsync();

        context
            .Set<BrewPlanRevisionRow>()
            .Add(
                new BrewPlanRevisionRow
                {
                    Id = revisionId,
                    UserId = seed.OwnerId,
                    BrewPlanId = brewPlanId,
                    SourceRecipeVersionId = seed.RecipeVersionId,
                    RevisionNumber = 1,
                    NameSnapshot = $"Plan {brewPlanId:N} v1",
                    TargetVolumeMl = 20_000m,
                    TargetVolumeBasis = "IntoFermenter",
                    TargetOgBrix = 12m,
                    OperationId = seed.OperationId,
                    CreatedAt = now,
                }
            );
        await context.SaveChangesAsync();

        context
            .Set<BrewPlanIngredientRow>()
            .Add(
                new BrewPlanIngredientRow
                {
                    Id = planIngredientId,
                    UserId = seed.OwnerId,
                    BrewPlanId = brewPlanId,
                    SourceRecipeVersionId = seed.RecipeVersionId,
                    CanonicalIngredientId = canonicalId,
                    UnmappedPackageId = canonicalId.HasValue ? null : inventoryItemId,
                    OriginalName = "Seeded Hop",
                    Amount = reqAmt,
                    Unit = unit,
                    IngredientKind = "Hop",
                    PropertyBasis = "Recipe",
                    StockMode = "Tracked",
                    Position = 0,
                    Stage = "Boil",
                    CreatedAt = now,
                    PlanRevisionId = revisionId,
                }
            );
        context
            .Set<InventoryReservationRow>()
            .Add(
                new InventoryReservationRow
                {
                    Id = reservationId,
                    UserId = seed.OwnerId,
                    BrewPlanId = brewPlanId,
                    PlanIngredientId = planIngredientId,
                    CanonicalIngredientId = canonicalId,
                    InventoryItemId = inventoryItemId,
                    RequiredAmount = reqAmt,
                    RequiredUnit = unit,
                    FulfilledAmount = fulfilledAmount,
                    ReservedAmount = reservedAmount,
                    Status = status,
                    ExpiresAt = expiresAt,
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                    PlanRevisionId = revisionId,
                }
            );
        await context.SaveChangesAsync();
        await tx.CommitAsync();
        return reservationId;
    }

    private static DateTimeOffset TruncateToUtcMicroseconds(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        var truncatedTicks = utc.UtcTicks - (utc.UtcTicks % 10L);
        return new DateTimeOffset(truncatedTicks, TimeSpan.Zero);
    }

    private static async Task WaitForSignalOrTaskAsync(Task signal, Task worker, string description)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var delay = Task.Delay(Timeout.InfiniteTimeSpan, deadline.Token);
        var completed = await Task.WhenAny(signal, worker, delay);
        await deadline.CancelAsync();
        if (completed != signal)
        {
            if (worker.IsFaulted)
            {
                await worker;
            }

            Assert.Fail($"{description} did not fire.");
        }
    }

    private static async Task DrainWorkersAsync(CancellationTokenSource cts, params Task?[] workers)
    {
        if (workers.Any(w => w is not null && !w.IsCompleted))
        {
            await cts.CancelAsync();
        }

        Task[] started = [.. workers.OfType<Task>()];
        if (started.Length > 0)
        {
            try
            {
                await Task.WhenAll(started);
            }
            catch
            {
                // Drain started workers and dispose their ScopedSessions without masking primary failure.
            }
        }
    }

    private ScopedSession CreateScopedSession(
        Guid ownerId,
        TimeProvider? timeProvider = null,
        IInterceptor? interceptor = null,
        IInterceptor[]? interceptors = null
    )
    {
        var optionsBuilder = new DbContextOptionsBuilder<BrewBotDbContext>().UseNpgsql(
            this.fixture.Lease.RuntimeDataSource
        );
        if (interceptor is not null)
        {
            optionsBuilder.AddInterceptors(interceptor);
        }

        if (interceptors is { Length: > 0 })
        {
            optionsBuilder.AddInterceptors(interceptors);
        }

        var context = new BrewBotDbContext(optionsBuilder.Options, timeProvider);
        var services = new ServiceCollection();
        services.AddBrewBotApplication();
        services.AddSingleton(timeProvider ?? TimeProvider.System);
        services.AddScoped<BrewBotDbContext>(_ => context);
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddScoped<IAccountReadRepository, AccountReadRepository>();
        services.AddScoped<IAccountWriteRepository, AccountWriteRepository>();
        services.AddScoped<IInventoryRepository, InventoryRepository>();
        services.AddScoped<IInventoryFreshnessRepository, InventoryFreshnessRepository>();
        services.AddScoped<IInventoryMatchingRepository, InventoryMatchingRepository>();
        services.AddScoped<ICanonicalHierarchyRepository, CanonicalHierarchyRepository>();
        services.AddScoped<
            ICanonicalIngredientSearchRepository,
            CanonicalIngredientSearchRepository
        >();
        services.AddScoped<
            ICanonicalIngredientCatalogRepository,
            CanonicalIngredientCatalogRepository
        >();
        services.AddScoped<IBeerStyleReadRepository, BeerStyleReadRepository>();
        services.AddScoped<IInventoryReceiptRepository, InventoryReceiptRepository>();
        services.AddScoped<IInventoryBalanceRepository, InventoryBalanceRepository>();
        services.AddScoped<IInventoryWasteRepository, InventoryWasteRepository>();
        services.AddScoped<IInventoryPackageWriteRepository, InventoryPackageWriteRepository>();
        services.AddScoped<IInventoryMappingRepository, InventoryMappingRepository>();
        services.AddScoped<IRecipeRepository, RecipeRepository>();
        services.AddScoped<IEquipmentRepository, EquipmentRepository>();
        services.AddScoped<IEquipmentWriteRepository, EquipmentWriteRepository>();
        services.AddScoped<IEquipmentOccupancyRepository, EquipmentOccupancyRepository>();
        services.AddScoped<IEquipmentMatchingRepository, EquipmentMatchingRepository>();
        services.AddScoped<IMeasurementDeviceReadRepository, MeasurementDeviceReadRepository>();
        services.AddScoped<IMeasurementDeviceWriteRepository, MeasurementDeviceWriteRepository>();
        services.AddScoped<IBrewPlanRepository, BrewPlanRepository>();
        services.AddScoped<IBrewPlanResourcesRepository, BrewPlanResourcesRepository>();
        services.AddScoped<IBrewPlanAdaptationReadRepository, BrewPlanAdaptationReadRepository>();
        services.AddScoped<IBrewPlanWriteRepository, BrewPlanWriteRepository>();
        services.AddScoped<IBrewPlanReservationReadRepository, BrewPlanReservationReadRepository>();
        services.AddScoped<IBrewPlanLifecycleWriteRepository, BrewPlanLifecycleWriteRepository>();
        services.AddScoped<IBrewSessionRepository, BrewSessionRepository>();
        services.AddScoped<IBrewSessionProgressReadRepository, BrewSessionProgressReadRepository>();
        services.AddScoped<IBrewSessionWriteRepository, BrewSessionWriteRepository>();
        services.AddScoped<IBrewMeasurementRepository, BrewMeasurementRepository>();
        services.AddScoped<IWaterProfileReadRepository, WaterProfileReadRepository>();
        services.AddScoped<IWaterProfileWriteRepository, WaterProfileWriteRepository>();
        services.AddScoped<IWaterCalculationReadRepository, WaterCalculationReadRepository>();
        services.AddScoped<IRecipePreviewReadRepository, RecipePreviewReadRepository>();
        services.AddScoped<IRecipeWriteRepository, RecipeWriteRepository>();
        services.AddScoped<IApplicationActorContext>(_ => new TestActor(ownerId));

        var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        var scope = provider.CreateAsyncScope();
        return new ScopedSession(provider, scope, context);
    }

    private sealed class TestActor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain => true;
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class ScopedSession(
        ServiceProvider provider,
        AsyncServiceScope scope,
        BrewBotDbContext context
    ) : IAsyncDisposable
    {
        public IServiceProvider ServiceProvider => scope.ServiceProvider;

        public async ValueTask DisposeAsync()
        {
            await scope.DisposeAsync();
            await context.DisposeAsync();
            await provider.DisposeAsync();
        }
    }

    private sealed class CommitBarrierInterceptor(
        TaskCompletionSource readyToCommit,
        Task releaseCommit
    ) : DbTransactionInterceptor
    {
        public override async ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default
        )
        {
            readyToCommit.TrySetResult();
            await releaseCommit.WaitAsync(cancellationToken);
            return await base.TransactionCommittingAsync(
                transaction,
                eventData,
                result,
                cancellationToken
            );
        }
    }

    private sealed class LockAttemptObserverInterceptor(
        TaskCompletionSource lockIssued,
        int matchCountBeforeSignal = 1
    ) : DbCommandInterceptor
    {
        private int observedCount;

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            Observe(command.CommandText);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            Observe(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void Observe(string commandText)
        {
            if (
                commandText.Contains("pg_advisory_xact_lock", StringComparison.OrdinalIgnoreCase)
                && Interlocked.Increment(ref this.observedCount) >= matchCountBeforeSignal
            )
            {
                lockIssued.TrySetResult();
            }
        }
    }

    private sealed class WriteCountingInterceptor : DbCommandInterceptor
    {
        public int InsertsObserved { get; private set; }

        public int UpdatesObserved { get; private set; }

        public int TotalCommandsObserved { get; private set; }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            CountSql(command.CommandText);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            CountSql(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void CountSql(string commandText)
        {
            this.TotalCommandsObserved++;
            this.InsertsObserved += CountKeyword(commandText, "INSERT INTO");
            this.UpdatesObserved += CountKeyword(commandText, "UPDATE ");
        }

        private static int CountKeyword(string commandText, string keyword)
        {
            var count = 0;
            var index = 0;
            while (
                (index = commandText.IndexOf(keyword, index, StringComparison.OrdinalIgnoreCase))
                >= 0
            )
            {
                count++;
                index += keyword.Length;
            }

            return count;
        }
    }

    private sealed class FailBeforeCommitInterceptor(
        Guid ownerId,
        Guid packageId,
        string operationKey,
        decimal expectedAmount
    ) : DbTransactionInterceptor
    {
        public bool ObservedAllFourEffectsBeforeFailure { get; private set; }

        public override async ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default
        )
        {
            if (transaction.Connection is { } connection)
            {
                await using var checkCmd = connection.CreateCommand();
                checkCmd.Transaction = transaction;
                checkCmd.CommandText = """
                    WITH attempted_operation AS (
                        SELECT id FROM brew.domain_operation
                        WHERE user_id = @owner_id AND idempotency_key = @operation_key AND kind = 'RecordInventoryWaste'
                    )
                    SELECT
                        (SELECT count(*) FROM attempted_operation),
                        (SELECT count(*) FROM brew.inventory_transaction WHERE user_id = @owner_id AND inventory_item_id = @package_id AND kind = 'Waste' AND operation_id IN (SELECT id FROM attempted_operation)),
                        (SELECT count(*) FROM brew.domain_audit WHERE user_id = @owner_id AND entity_id = @package_id AND action = 'InventoryWasteRecorded' AND operation_id IN (SELECT id FROM attempted_operation)),
                        (SELECT current_amount FROM brew.inventory_item WHERE user_id = @owner_id AND id = @package_id)
                    """;
                var ownerParam = checkCmd.CreateParameter();
                ownerParam.ParameterName = "owner_id";
                ownerParam.Value = ownerId;
                checkCmd.Parameters.Add(ownerParam);

                var pkgParam = checkCmd.CreateParameter();
                pkgParam.ParameterName = "package_id";
                pkgParam.Value = packageId;
                checkCmd.Parameters.Add(pkgParam);

                var keyParam = checkCmd.CreateParameter();
                keyParam.ParameterName = "operation_key";
                keyParam.Value = operationKey;
                checkCmd.Parameters.Add(keyParam);

                await using var reader = await checkCmd.ExecuteReaderAsync(cancellationToken);
                if (await reader.ReadAsync(cancellationToken))
                {
                    this.ObservedAllFourEffectsBeforeFailure =
                        reader.GetInt64(0) == 1L
                        && reader.GetInt64(1) == 1L
                        && reader.GetInt64(2) == 1L
                        && reader.GetDecimal(3) == expectedAmount;
                }
            }

            throw new InvalidOperationException("Simulated failure right before commit.");
        }
    }
}
