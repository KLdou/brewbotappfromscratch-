using System.Data.Common;
using System.Text;
using System.Text.Json;
using BrewBotApp.Application.Account;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Balances;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Packages;
using BrewBotApp.Application.Inventory.Queries;
using BrewBotApp.Application.Inventory.Receipts;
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

public sealed class InventoryBalanceDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Recount_173_to_73_with_100g_reservation_commits_ledger_audit_keeps_receipt_and_replays_historically()
    {
        await AssertOwnedDatabaseIdentityAsync();

        var ownerId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        var planAId = Guid.NewGuid();
        var seedContext = await SeedOwnerCanonicalAndPlanInfrastructureAsync(
            ownerId,
            canonicalId,
            $"pilsner.{canonicalId:N}"
        );

        var receiptClock = new FixedTimeProvider(
            new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero)
        );
        RecordInventoryReceiptResult receiptResult;
        await using (var receiptScope = this.CreateScopedSession(ownerId, receiptClock))
        {
            var res = await receiptScope
                .ServiceProvider.GetRequiredService<IInventoryReceiptCommands>()
                .RecordReceiptAsync(
                    new RecordInventoryReceiptCommand(
                        "receipt-key-173",
                        "Weyermann Pilsner",
                        173m,
                        "g",
                        canonicalId
                    )
                );
            Assert.True(res.IsSuccess, $"Receipt failed: {res.Error}");
            receiptResult = res.Value!;
        }

        var reservationId = await SeedReservationAsync(
            seedContext,
            planAId,
            canonicalId,
            receiptResult.InventoryItemId,
            100m,
            "g",
            "Active",
            expiresAt: new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero)
        );

        var rawClock = new DateTimeOffset(
            2026,
            12,
            2,
            16,
            10,
            20,
            123,
            TimeSpan.FromHours(3)
        ).AddTicks(4567);
        var expectedTruncatedUtc = TruncateToUtcMicroseconds(rawClock);
        var occurredAtRaw = new DateTimeOffset(
            2026,
            12,
            2,
            15,
            45,
            0,
            500,
            TimeSpan.FromHours(2)
        ).AddTicks(89);
        var expectedOccurredUtc = TruncateToUtcMicroseconds(occurredAtRaw);

        CorrectInventoryPackageBalanceResult correctionResult;
        await using (
            var correctScope = this.CreateScopedSession(ownerId, new FixedTimeProvider(rawClock))
        )
        {
            var res = await correctScope
                .ServiceProvider.GetRequiredService<IInventoryBalanceCommands>()
                .CorrectPackageBalanceAsync(
                    new CorrectInventoryPackageBalanceCommand(
                        "correct-key-1",
                        receiptResult.InventoryItemId,
                        73m,
                        "g",
                        1L,
                        "  Physical shelf recount  ",
                        occurredAtRaw
                    )
                );
            Assert.True(res.IsSuccess, $"Correction failed: {res.Error}");
            correctionResult = res.Value!;
        }

        Assert.False(correctionResult.WasReplayed);
        Assert.Equal(receiptResult.InventoryItemId, correctionResult.PackageId);
        Assert.Equal(173m, correctionResult.PreviousAmount);
        Assert.Equal(73m, correctionResult.CorrectedAmount);
        Assert.Equal(-100m, correctionResult.DeltaAmount);
        Assert.Equal("g", correctionResult.Unit);
        Assert.Equal(2L, correctionResult.ResultingConcurrencyVersion);
        Assert.Equal(expectedTruncatedUtc, correctionResult.CommittedAt);
        var shortfall = Assert.Single(correctionResult.Shortfalls);
        Assert.Equal(InventoryBalanceShortfallScope.Package, shortfall.Scope);
        Assert.Equal(27m, shortfall.MissingAmount);
        Assert.Equal([planAId], shortfall.BrewPlanIds);

        await using (var verify = this.fixture.CreateRuntimeContext())
        {
            var op = await verify
                .Set<DomainOperationRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == correctionResult.OperationId);
            Assert.Equal(ownerId, op.UserId);
            Assert.Equal("CorrectInventoryPackageBalance", op.Kind);
            Assert.Equal("correct-key-1", op.IdempotencyKey);
            Assert.Equal("Committed", op.Status);
            Assert.Equal(expectedTruncatedUtc, op.CommittedAt);

            var item = await verify
                .InventoryItems.AsNoTracking()
                .SingleAsync(x => x.Id == receiptResult.InventoryItemId);
            Assert.Equal(173m, item.InitialAmount);
            Assert.Equal(73m, item.CurrentAmount);
            Assert.Equal(2L, item.ConcurrencyVersion);
            Assert.Null(item.ArchivedAt);

            var transactions = await verify
                .Set<InventoryTransactionRow>()
                .AsNoTracking()
                .Where(x =>
                    x.UserId == ownerId && x.InventoryItemId == receiptResult.InventoryItemId
                )
                .OrderBy(x => x.CreatedAt)
                .ToListAsync();
            Assert.Equal(2, transactions.Count);
            Assert.Equal("Receipt", transactions[0].Kind);
            Assert.Equal(173m, transactions[0].AmountDelta);

            var adjustment = transactions[1];
            Assert.Equal(correctionResult.InventoryTransactionId, adjustment.Id);
            Assert.Equal(correctionResult.OperationId, adjustment.OperationId);
            Assert.Equal(0, adjustment.LineNumber);
            Assert.Equal("ManualAdjustment", adjustment.Kind);
            Assert.Equal(-100m, adjustment.AmountDelta);
            Assert.Null(adjustment.CorrectionOfId);
            Assert.Equal(expectedOccurredUtc, adjustment.OccurredAt);
            Assert.Equal("Physical shelf recount", adjustment.Reason);
            Assert.Equal(expectedTruncatedUtc, adjustment.CreatedAt);

            var reservation = await verify
                .Set<InventoryReservationRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == reservationId);
            Assert.Equal(100m, reservation.ReservedAmount);
            Assert.Equal("Active", reservation.Status);

            var audit = await verify
                .Set<DomainAuditRow>()
                .AsNoTracking()
                .SingleAsync(x => x.OperationId == correctionResult.OperationId);
            Assert.Equal(ownerId, audit.UserId);
            Assert.Equal("InventoryItem", audit.EntityKind);
            Assert.Equal(receiptResult.InventoryItemId, audit.EntityId);
            Assert.Equal("InventoryPackageBalanceCorrected", audit.Action);
            Assert.NotNull(audit.Details);
            using (audit.Details)
            {
                var root = audit.Details!.RootElement;
                Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
                var storedShortfall = Assert.Single(
                    root.GetProperty("shortfalls").EnumerateArray()
                );
                Assert.Equal("Package", storedShortfall.GetProperty("scope").GetString());
                Assert.Equal(27m, storedShortfall.GetProperty("missingAmount").GetDecimal());
            }
        }

        // Fresh package and detailed reads reflect 73 g
        await using (var readScope = this.CreateScopedSession(ownerId))
        {
            var pkg = await readScope
                .ServiceProvider.GetRequiredService<IInventoryPackageQueries>()
                .GetPackageAsync(new InventoryPackageQuery(receiptResult.InventoryItemId));
            Assert.True(pkg.IsSuccess);
            Assert.Equal(73m, pkg.Value!.Package.CurrentAmount);
            Assert.Equal(173m, pkg.Value.InitialAmount);

            var detailed = await readScope
                .ServiceProvider.GetRequiredService<IInventoryQueries>()
                .GetDetailedAsync(
                    new InventoryDetailedQuery([new IngredientIdentity(null, canonicalId)])
                );
            Assert.True(detailed.IsSuccess);
            var balance = Assert.Single(detailed.Value!.Items);
            Assert.Equal(73m, balance.Amount);
        }

        // Existing receipt replay remains immutable after balance correction
        await using (var receiptReplayScope = this.CreateScopedSession(ownerId))
        {
            var replayReceipt = await receiptReplayScope
                .ServiceProvider.GetRequiredService<IInventoryReceiptCommands>()
                .RecordReceiptAsync(
                    new RecordInventoryReceiptCommand(
                        "receipt-key-173",
                        "Weyermann Pilsner",
                        173m,
                        "g",
                        canonicalId
                    )
                );
            Assert.True(replayReceipt.IsSuccess);
            Assert.True(replayReceipt.Value!.WasReplayed);
            Assert.Equal(173m, replayReceipt.Value.ReceivedAmount);
            Assert.Equal(receiptResult.OperationId, replayReceipt.Value.OperationId);
        }

        // Mutate stock later (positive correction to 120 g) and release reservation, then verify first replay stays historical
        await using (var secondScope = this.CreateScopedSession(ownerId))
        {
            var secondRes = await secondScope
                .ServiceProvider.GetRequiredService<IInventoryBalanceCommands>()
                .CorrectPackageBalanceAsync(
                    new CorrectInventoryPackageBalanceCommand(
                        "correct-key-2",
                        receiptResult.InventoryItemId,
                        120m,
                        "g",
                        2L
                    )
                );
            Assert.True(secondRes.IsSuccess, $"Second correction failed: {secondRes.Error}");
            Assert.Equal(47m, secondRes.Value!.DeltaAmount);
            Assert.Empty(secondRes.Value.Shortfalls);
        }

        await using (var mutateReservation = this.fixture.CreateRuntimeContext())
        {
            var row = await mutateReservation
                .Set<InventoryReservationRow>()
                .SingleAsync(x => x.Id == reservationId);
            row.Status = "Released";
            row.ReservedAmount = 0m;
            var item = await mutateReservation.InventoryItems.SingleAsync(x =>
                x.Id == receiptResult.InventoryItemId
            );
            item.ArchivedAt = new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero);
            await mutateReservation.SaveChangesAsync();
        }

        await using (
            var replayScope = this.CreateScopedSession(
                ownerId,
                new FixedTimeProvider(new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero))
            )
        )
        {
            var replayed = await replayScope
                .ServiceProvider.GetRequiredService<IInventoryBalanceCommands>()
                .CorrectPackageBalanceAsync(
                    new CorrectInventoryPackageBalanceCommand(
                        "correct-key-1",
                        receiptResult.InventoryItemId,
                        0.073m,
                        "kg",
                        1L,
                        "Physical shelf recount",
                        occurredAtRaw
                    )
                );
            Assert.True(replayed.IsSuccess, $"Replay failed: {replayed.Error}");
            var val = replayed.Value!;
            Assert.True(val.WasReplayed);
            Assert.Equal(correctionResult.OperationId, val.OperationId);
            Assert.Equal(correctionResult.InventoryTransactionId, val.InventoryTransactionId);
            Assert.Equal(173m, val.PreviousAmount);
            Assert.Equal(73m, val.CorrectedAmount);
            Assert.Equal(-100m, val.DeltaAmount);
            Assert.Equal(2L, val.ResultingConcurrencyVersion);
            Assert.Equal(correctionResult.CommittedAt, val.CommittedAt);
            var replayedShortfall = Assert.Single(val.Shortfalls);
            Assert.Equal(InventoryBalanceShortfallScope.Package, replayedShortfall.Scope);
            Assert.Equal(27m, replayedShortfall.MissingAmount);
            Assert.Equal([planAId], replayedShortfall.BrewPlanIds);
        }

        // Changed payload on same key conflicts
        await using (var conflictScope = this.CreateScopedSession(ownerId))
        {
            var conflict = await conflictScope
                .ServiceProvider.GetRequiredService<IInventoryBalanceCommands>()
                .CorrectPackageBalanceAsync(
                    new CorrectInventoryPackageBalanceCommand(
                        "correct-key-1",
                        receiptResult.InventoryItemId,
                        74m,
                        "g",
                        1L
                    )
                );
            Assert.Equal(
                new CommandError(CommandFailureKind.Conflict, "IdempotencyKey"),
                conflict.Error
            );
        }
    }

    [Fact]
    public async Task Pool_shortfall_excludes_foreign_archived_unrelated_other_unit_and_inactive_rows()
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

        var package1 = await SeedPackageAsync(ownerA, canonicalTarget, 173m, "g");
        var package2 = await SeedPackageAsync(ownerA, canonicalTarget, 80m, "g");
        var archivedSameCanonical = await SeedPackageAsync(
            ownerA,
            canonicalTarget,
            500m,
            "g",
            archivedAt: new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero)
        );
        var differentUnitSameCanonical = await SeedPackageAsync(
            ownerA,
            canonicalTarget,
            500m,
            "ml"
        );
        var unrelatedCanonical = await SeedPackageAsync(ownerA, canonicalOther, 500m, "g");
        var foreignPackage = await SeedPackageAsync(ownerB, canonicalTarget, 500m, "g");

        var planA = Guid.NewGuid();
        var planB = Guid.NewGuid();
        var planC = Guid.NewGuid();
        var planD = Guid.NewGuid();

        // Counted: 100 g pinned to P1 (plan A), 30 g pinned to P2 (plan D), 40 g + 50 g unbound (plans B, C)
        await SeedReservationAsync(seedA, planA, canonicalTarget, package1, 100m, "g", "Active");
        await SeedReservationAsync(seedA, planD, canonicalTarget, package2, 30m, "g", "Active");
        await SeedReservationAsync(seedA, planB, canonicalTarget, null, 40m, "g", "Active");
        await SeedReservationAsync(seedA, planC, canonicalTarget, null, 50m, "g", "Active");

        // Excluded noise rows (each uses a distinct BrewPlanId):
        // - inactive reservation (Released, ReservedAmount=0 per DB check constraint)
        await SeedReservationAsync(
            seedA,
            Guid.NewGuid(),
            canonicalTarget,
            package1,
            0m,
            "g",
            "Released"
        );
        // - Active with ReservedAmount = 0
        await SeedReservationAsync(seedA, Guid.NewGuid(), canonicalTarget, null, 0m, "g", "Active");
        // - other unit (ml)
        await SeedReservationAsync(
            seedA,
            Guid.NewGuid(),
            canonicalTarget,
            differentUnitSameCanonical,
            10m,
            "ml",
            "Active"
        );
        await SeedReservationAsync(
            seedA,
            Guid.NewGuid(),
            canonicalTarget,
            null,
            999m,
            "ml",
            "Active"
        );
        // - unrelated canonical
        await SeedReservationAsync(
            seedA,
            Guid.NewGuid(),
            canonicalOther,
            unrelatedCanonical,
            10m,
            "g",
            "Active"
        );
        await SeedReservationAsync(
            seedA,
            Guid.NewGuid(),
            canonicalOther,
            null,
            999m,
            "g",
            "Active"
        );
        // - foreign owner
        await SeedReservationAsync(
            seedB,
            Guid.NewGuid(),
            canonicalTarget,
            foreignPackage,
            999m,
            "g",
            "Active"
        );
        await SeedReservationAsync(
            seedB,
            Guid.NewGuid(),
            canonicalTarget,
            null,
            999m,
            "g",
            "Active"
        );

        _ = archivedSameCanonical;

        await using var scope = this.CreateScopedSession(ownerA);
        var res = await scope
            .ServiceProvider.GetRequiredService<IInventoryBalanceCommands>()
            .CorrectPackageBalanceAsync(
                new CorrectInventoryPackageBalanceCommand("pool-filter-1", package1, 73m, "g", 1L)
            );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        var shortfalls = res.Value!.Shortfalls;
        Assert.Equal(2, shortfalls.Count);
        Assert.Equal(InventoryBalanceShortfallScope.Package, shortfalls[0].Scope);
        Assert.Equal(27m, shortfalls[0].MissingAmount);
        Assert.Equal([planA], shortfalls[0].BrewPlanIds);

        Assert.Equal(InventoryBalanceShortfallScope.CanonicalPool, shortfalls[1].Scope);
        Assert.Equal(40m, shortfalls[1].MissingAmount);
        Assert.Equal(new[] { planB, planC }.OrderBy(id => id).ToArray(), shortfalls[1].BrewPlanIds);
    }

    [Fact]
    public async Task Competing_corrections_in_same_pool_serialize_and_concurrent_same_key_replays()
    {
        var ownerId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        var seed = await SeedOwnerCanonicalAndPlanInfrastructureAsync(
            ownerId,
            canonicalId,
            $"pool.{canonicalId:N}"
        );
        var package1 = await SeedPackageAsync(ownerId, canonicalId, 100m, "g");
        var package2 = await SeedPackageAsync(ownerId, canonicalId, 100m, "g");
        var poolPlan = Guid.NewGuid();
        await SeedReservationAsync(seed, poolPlan, canonicalId, null, 120m, "g", "Active");

        // 1. Concurrent same-key requests serialize on advisory lock
        var firstReadyToCommit = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var releaseFirstCommit = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var secondWaitingOnLock = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        Task<CommandResult<CorrectInventoryPackageBalanceResult>>? worker1 = null;
        Task<CommandResult<CorrectInventoryPackageBalanceResult>>? worker2 = null;

        try
        {
            worker1 = Task.Run(
                async () =>
                {
                    await using var scope = this.CreateScopedSession(
                        ownerId,
                        interceptor: new CommitBarrierInterceptor(
                            firstReadyToCommit,
                            releaseFirstCommit.Task
                        )
                    );
                    return await scope
                        .ServiceProvider.GetRequiredService<IInventoryBalanceCommands>()
                        .CorrectPackageBalanceAsync(
                            new CorrectInventoryPackageBalanceCommand(
                                "same-key-race",
                                package1,
                                80m,
                                "g",
                                1L
                            ),
                            cts.Token
                        );
                },
                cts.Token
            );

            await WaitForSignalOrTaskAsync(
                firstReadyToCommit.Task,
                worker1,
                "Worker 1 commit barrier"
            );

            worker2 = Task.Run(
                async () =>
                {
                    await using var scope = this.CreateScopedSession(
                        ownerId,
                        interceptor: new LockAttemptObserverInterceptor(secondWaitingOnLock)
                    );
                    return await scope
                        .ServiceProvider.GetRequiredService<IInventoryBalanceCommands>()
                        .CorrectPackageBalanceAsync(
                            new CorrectInventoryPackageBalanceCommand(
                                "same-key-race",
                                package1,
                                0.080m,
                                "kg",
                                1L
                            ),
                            cts.Token
                        );
                },
                cts.Token
            );

            await WaitForSignalOrTaskAsync(
                secondWaitingOnLock.Task,
                worker2,
                "Worker 2 advisory lock attempt"
            );
            Assert.False(worker1.IsCompleted);
            releaseFirstCommit.TrySetResult();

            var raceResults = await Task.WhenAll(worker1, worker2);
            Assert.True(raceResults[0].IsSuccess);
            Assert.True(raceResults[1].IsSuccess);
            Assert.False(raceResults[0].Value!.WasReplayed);
            Assert.True(raceResults[1].Value!.WasReplayed);
            Assert.Equal(raceResults[0].Value!.OperationId, raceResults[1].Value!.OperationId);
            Assert.Empty(raceResults[0].Value!.Shortfalls);
            Assert.Empty(raceResults[1].Value!.Shortfalls);
        }
        finally
        {
            releaseFirstCommit.TrySetResult();
            await DrainWorkersAsync(cts, worker1, worker2);
        }

        await using (var verifyRace = this.fixture.CreateRuntimeContext())
        {
            Assert.Equal(
                1,
                await verifyRace
                    .Set<DomainOperationRow>()
                    .CountAsync(x => x.UserId == ownerId && x.IdempotencyKey == "same-key-race")
            );
            Assert.Equal(
                1,
                await verifyRace
                    .Set<InventoryTransactionRow>()
                    .CountAsync(x => x.UserId == ownerId && x.InventoryItemId == package1)
            );
            Assert.Equal(
                1,
                await verifyRace.Set<DomainAuditRow>().CountAsync(x => x.UserId == ownerId)
            );
        }

        // 2. Concurrent correction on package2 in same pool waits on owner stock lock and observes package1 = 80 g
        var p2ReadyToCommit = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var releaseP2Commit = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var p1FollowupWaitingOnStockLock = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        using var poolCts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        Task<CommandResult<CorrectInventoryPackageBalanceResult>>? poolWorker1 = null;
        Task<CommandResult<CorrectInventoryPackageBalanceResult>>? poolWorker2 = null;

        try
        {
            // Package1 currently 80 g (v2), Package2 currently 100 g (v1), total = 180 g, demand = 120 g.
            // Worker A reduces Package2 from 100 g -> 50 g (total 130 g, no shortfall yet).
            poolWorker1 = Task.Run(
                async () =>
                {
                    await using var scope = this.CreateScopedSession(
                        ownerId,
                        interceptor: new CommitBarrierInterceptor(
                            p2ReadyToCommit,
                            releaseP2Commit.Task
                        )
                    );
                    return await scope
                        .ServiceProvider.GetRequiredService<IInventoryBalanceCommands>()
                        .CorrectPackageBalanceAsync(
                            new CorrectInventoryPackageBalanceCommand(
                                "pool-race-p2",
                                package2,
                                50m,
                                "g",
                                1L
                            ),
                            poolCts.Token
                        );
                },
                poolCts.Token
            );

            await WaitForSignalOrTaskAsync(
                p2ReadyToCommit.Task,
                poolWorker1,
                "Pool worker 1 commit barrier"
            );

            // Worker B reduces Package1 from 80 g -> 40 g (v2). Serialized behind Worker A, it sees Package2 = 50 g (total 90 g -> 30 g pool shortfall).
            poolWorker2 = Task.Run(
                async () =>
                {
                    await using var scope = this.CreateScopedSession(
                        ownerId,
                        interceptor: new LockAttemptObserverInterceptor(
                            p1FollowupWaitingOnStockLock,
                            matchCountBeforeSignal: 2
                        )
                    );
                    return await scope
                        .ServiceProvider.GetRequiredService<IInventoryBalanceCommands>()
                        .CorrectPackageBalanceAsync(
                            new CorrectInventoryPackageBalanceCommand(
                                "pool-race-p1",
                                package1,
                                40m,
                                "g",
                                2L
                            ),
                            poolCts.Token
                        );
                },
                poolCts.Token
            );

            await WaitForSignalOrTaskAsync(
                p1FollowupWaitingOnStockLock.Task,
                poolWorker2,
                "Pool worker 2 owner stock lock attempt"
            );
            Assert.False(poolWorker1.IsCompleted);
            releaseP2Commit.TrySetResult();

            var poolResults = await Task.WhenAll(poolWorker1, poolWorker2);
            Assert.True(poolResults[0].IsSuccess);
            Assert.True(poolResults[1].IsSuccess);
            Assert.Empty(poolResults[0].Value!.Shortfalls);
            var poolShortfall = Assert.Single(poolResults[1].Value!.Shortfalls);
            Assert.Equal(InventoryBalanceShortfallScope.CanonicalPool, poolShortfall.Scope);
            Assert.Equal(30m, poolShortfall.MissingAmount);
            Assert.Equal([poolPlan], poolShortfall.BrewPlanIds);
        }
        finally
        {
            releaseP2Commit.TrySetResult();
            await DrainWorkersAsync(poolCts, poolWorker1, poolWorker2);
        }

        // 3. Discriminating same-package, different-key stale-version race with independent scopes
        var staleFirstReady = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var releaseStaleFirst = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var staleSecondWaiting = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        using var staleCts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        Task<CommandResult<CorrectInventoryPackageBalanceResult>>? staleWorker1 = null;
        Task<CommandResult<CorrectInventoryPackageBalanceResult>>? staleWorker2 = null;

        try
        {
            staleWorker1 = Task.Run(
                async () =>
                {
                    await using var scope = this.CreateScopedSession(
                        ownerId,
                        interceptor: new CommitBarrierInterceptor(
                            staleFirstReady,
                            releaseStaleFirst.Task
                        )
                    );
                    return await scope
                        .ServiceProvider.GetRequiredService<IInventoryBalanceCommands>()
                        .CorrectPackageBalanceAsync(
                            new CorrectInventoryPackageBalanceCommand(
                                "stale-race-1",
                                package1,
                                30m,
                                "g",
                                3L
                            ),
                            staleCts.Token
                        );
                },
                staleCts.Token
            );

            await WaitForSignalOrTaskAsync(
                staleFirstReady.Task,
                staleWorker1,
                "Stale race worker 1 commit barrier"
            );

            staleWorker2 = Task.Run(
                async () =>
                {
                    await using var scope = this.CreateScopedSession(
                        ownerId,
                        interceptor: new LockAttemptObserverInterceptor(
                            staleSecondWaiting,
                            matchCountBeforeSignal: 2
                        )
                    );
                    return await scope
                        .ServiceProvider.GetRequiredService<IInventoryBalanceCommands>()
                        .CorrectPackageBalanceAsync(
                            new CorrectInventoryPackageBalanceCommand(
                                "stale-race-2",
                                package1,
                                20m,
                                "g",
                                3L
                            ),
                            staleCts.Token
                        );
                },
                staleCts.Token
            );

            await WaitForSignalOrTaskAsync(
                staleSecondWaiting.Task,
                staleWorker2,
                "Stale race worker 2 owner stock lock attempt"
            );
            Assert.False(staleWorker1.IsCompleted);
            releaseStaleFirst.TrySetResult();

            var staleResults = await Task.WhenAll(staleWorker1, staleWorker2);
            Assert.True(staleResults[0].IsSuccess);
            Assert.Equal(4L, staleResults[0].Value!.ResultingConcurrencyVersion);
            Assert.Equal(
                new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion"),
                staleResults[1].Error
            );
        }
        finally
        {
            releaseStaleFirst.TrySetResult();
            await DrainWorkersAsync(staleCts, staleWorker1, staleWorker2);
        }

        await using (var verifyStaleRace = this.fixture.CreateRuntimeContext())
        {
            Assert.Equal(
                1,
                await verifyStaleRace
                    .Set<DomainOperationRow>()
                    .CountAsync(x =>
                        x.UserId == ownerId
                        && (
                            x.IdempotencyKey == "stale-race-1" || x.IdempotencyKey == "stale-race-2"
                        )
                    )
            );
            Assert.Equal(
                3,
                await verifyStaleRace
                    .Set<InventoryTransactionRow>()
                    .CountAsync(x => x.UserId == ownerId && x.InventoryItemId == package1)
            );
            var pkg1 = await verifyStaleRace
                .InventoryItems.AsNoTracking()
                .SingleAsync(x => x.Id == package1);
            Assert.Equal(30m, pkg1.CurrentAmount);
            Assert.Equal(4L, pkg1.ConcurrencyVersion);
        }
    }

    [Fact]
    public async Task Package_errors_no_change_zero_without_archive_max_version_and_flush_failure_rollback()
    {
        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        await SeedOwnerOnlyAsync(ownerA);
        await SeedOwnerOnlyAsync(ownerB);

        var activePkg = await SeedPackageAsync(ownerA, null, 100m, "g");
        var archivedPkg = await SeedPackageAsync(
            ownerA,
            null,
            50m,
            "g",
            archivedAt: new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero)
        );
        var foreignPkg = await SeedPackageAsync(ownerB, null, 50m, "g");
        var maxVersionPkg = await SeedPackageAsync(
            ownerA,
            null,
            50m,
            "g",
            concurrencyVersion: long.MaxValue
        );

        (
            CorrectInventoryPackageBalanceCommand Command,
            CommandError ExpectedError
        )[] rejectedCases =
        [
            (
                new CorrectInventoryPackageBalanceCommand(
                    "err-unknown",
                    Guid.NewGuid(),
                    10m,
                    "g",
                    1L
                ),
                new CommandError(CommandFailureKind.NotFound, "PackageId")
            ),
            (
                new CorrectInventoryPackageBalanceCommand("err-foreign", foreignPkg, 10m, "g", 1L),
                new CommandError(CommandFailureKind.NotFound, "PackageId")
            ),
            (
                new CorrectInventoryPackageBalanceCommand(
                    "err-archived",
                    archivedPkg,
                    10m,
                    "g",
                    1L
                ),
                new CommandError(CommandFailureKind.Conflict, "PackageId")
            ),
            (
                new CorrectInventoryPackageBalanceCommand("err-unit", activePkg, 10m, "ml", 1L),
                new CommandError(CommandFailureKind.InvalidRequest, "Unit")
            ),
            (
                new CorrectInventoryPackageBalanceCommand("err-stale", activePkg, 10m, "g", 2L),
                new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion")
            ),
            (
                new CorrectInventoryPackageBalanceCommand(
                    "err-max-ver",
                    maxVersionPkg,
                    10m,
                    "g",
                    long.MaxValue
                ),
                new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion")
            ),
            (
                new CorrectInventoryPackageBalanceCommand("err-nochange", activePkg, 100m, "g", 1L),
                new CommandError(CommandFailureKind.InvalidRequest, "RemainingAmount")
            ),
        ];

        foreach (var (rejectedCommand, expectedError) in rejectedCases)
        {
            await using var errScope = this.CreateScopedSession(ownerA);
            var cmds = errScope.ServiceProvider.GetRequiredService<IInventoryBalanceCommands>();
            var rejectedResult = await cmds.CorrectPackageBalanceAsync(rejectedCommand);
            Assert.Equal(expectedError, rejectedResult.Error);
        }

        // Verify zero operations/transactions/audits written and package state unchanged for all rejected calls
        await using (var verifyNone = this.fixture.CreateRuntimeContext())
        {
            Assert.Equal(
                0,
                await verifyNone.Set<DomainOperationRow>().CountAsync(x => x.UserId == ownerA)
            );
            Assert.Equal(
                0,
                await verifyNone.Set<InventoryTransactionRow>().CountAsync(x => x.UserId == ownerA)
            );
            Assert.Equal(
                0,
                await verifyNone.Set<DomainAuditRow>().CountAsync(x => x.UserId == ownerA)
            );
            var unchanged = await verifyNone
                .InventoryItems.AsNoTracking()
                .SingleAsync(x => x.Id == activePkg);
            Assert.Equal(100m, unchanged.CurrentAmount);
            Assert.Equal(1L, unchanged.ConcurrencyVersion);
        }

        // Flush failure before commit: observe all 4 flushed effects inside transaction, then roll back leaving zero surviving rows
        var writeCounter = new WriteCountingInterceptor();
        var failInterceptor = new FailBeforeCommitInterceptor(
            ownerA,
            activePkg,
            expectedAmount: 0m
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
                    .ServiceProvider.GetRequiredService<IInventoryBalanceCommands>()
                    .CorrectPackageBalanceAsync(
                        new CorrectInventoryPackageBalanceCommand(
                            "retry-zero-key",
                            activePkg,
                            0m,
                            "g",
                            1L
                        )
                    )
            );
        }
        Assert.True(failInterceptor.ObservedAllFourEffectsBeforeFailure);
        Assert.True(writeCounter.InsertsObserved >= 3);
        Assert.True(writeCounter.UpdatesObserved >= 1);
        Assert.True(writeCounter.WritesObserved >= 4);

        await using (var verifyRolledBack = this.fixture.CreateRuntimeContext())
        {
            Assert.Equal(
                0,
                await verifyRolledBack.Set<DomainOperationRow>().CountAsync(x => x.UserId == ownerA)
            );
            Assert.Equal(
                0,
                await verifyRolledBack
                    .Set<InventoryTransactionRow>()
                    .CountAsync(x => x.UserId == ownerA)
            );
            Assert.Equal(
                0,
                await verifyRolledBack.Set<DomainAuditRow>().CountAsync(x => x.UserId == ownerA)
            );
            var pkg = await verifyRolledBack
                .InventoryItems.AsNoTracking()
                .SingleAsync(x => x.Id == activePkg);
            Assert.Equal(100m, pkg.CurrentAmount);
            Assert.Equal(1L, pkg.ConcurrencyVersion);
        }

        // Retry zero correction in fresh scope succeeds and leaves package unarchived with exactly one set of committed rows
        await using (var retryScope = this.CreateScopedSession(ownerA))
        {
            var zeroRes = await retryScope
                .ServiceProvider.GetRequiredService<IInventoryBalanceCommands>()
                .CorrectPackageBalanceAsync(
                    new CorrectInventoryPackageBalanceCommand(
                        "retry-zero-key",
                        activePkg,
                        0m,
                        "g",
                        1L
                    )
                );
            Assert.True(zeroRes.IsSuccess, $"Zero retry failed: {zeroRes.Error}");
            Assert.False(zeroRes.Value!.WasReplayed);
            Assert.Equal(0m, zeroRes.Value.CorrectedAmount);
            Assert.Equal(-100m, zeroRes.Value.DeltaAmount);
            Assert.Equal(2L, zeroRes.Value.ResultingConcurrencyVersion);
        }

        await using (var verifyZero = this.fixture.CreateRuntimeContext())
        {
            Assert.Equal(
                1,
                await verifyZero.Set<DomainOperationRow>().CountAsync(x => x.UserId == ownerA)
            );
            Assert.Equal(
                1,
                await verifyZero.Set<InventoryTransactionRow>().CountAsync(x => x.UserId == ownerA)
            );
            Assert.Equal(
                1,
                await verifyZero.Set<DomainAuditRow>().CountAsync(x => x.UserId == ownerA)
            );
            var pkg = await verifyZero
                .InventoryItems.AsNoTracking()
                .SingleAsync(x => x.Id == activePkg);
            Assert.Equal(0m, pkg.CurrentAmount);
            Assert.Null(pkg.ArchivedAt);
            Assert.Equal(2L, pkg.ConcurrencyVersion);
        }

        // Real scoped registration check with ValidateOnBuild & ValidateScopes
        await using (var diScope = this.CreateScopedSession(ownerA))
        {
            Assert.IsType<InventoryBalanceCommands>(
                diScope.ServiceProvider.GetRequiredService<IInventoryBalanceCommands>()
            );
            Assert.IsType<InventoryBalanceRepository>(
                diScope.ServiceProvider.GetRequiredService<IInventoryBalanceRepository>()
            );
        }
    }

    [Fact]
    public async Task Pre_cancelled_token_throws_before_starting_transaction_or_sql()
    {
        var ownerId = Guid.NewGuid();
        await SeedOwnerOnlyAsync(ownerId);

        var counter = new WriteCountingInterceptor();
        await using var scope = this.CreateScopedSession(ownerId, interceptors: [counter]);
        var commands = scope.ServiceProvider.GetRequiredService<IInventoryBalanceCommands>();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            commands.CorrectPackageBalanceAsync(
                new CorrectInventoryPackageBalanceCommand("cancel-1", Guid.NewGuid(), 10m, "g", 1L),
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
                    Kind = "Malt",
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
                IngredientKind = "Malt",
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
        DateTimeOffset? expiresAt = null
    )
    {
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var revisionId = Guid.NewGuid();
        var planIngredientId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();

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
                    OriginalName = "Seeded Malt",
                    Amount = reservedAmount > 0m ? reservedAmount : 100m,
                    Unit = unit,
                    IngredientKind = "Malt",
                    PropertyBasis = "Recipe",
                    StockMode = "Tracked",
                    Position = 0,
                    Stage = "Mash",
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
                    RequiredAmount = reservedAmount > 0m ? reservedAmount : 100m,
                    RequiredUnit = unit,
                    FulfilledAmount = 0m,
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

        public int WritesObserved => this.InsertsObserved + this.UpdatesObserved;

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
                    SELECT
                        (SELECT count(*) FROM brew.domain_operation WHERE user_id = @owner_id),
                        (SELECT count(*) FROM brew.inventory_transaction WHERE user_id = @owner_id AND inventory_item_id = @package_id),
                        (SELECT count(*) FROM brew.domain_audit WHERE user_id = @owner_id AND entity_id = @package_id),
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
