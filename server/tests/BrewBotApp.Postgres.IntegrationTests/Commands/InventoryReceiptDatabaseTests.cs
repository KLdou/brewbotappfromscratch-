using System.Data.Common;
using System.Text;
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
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class InventoryReceiptDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Mapped_1kg_receipt_commits_atomically_with_microsecond_time_and_exposes_reads()
    {
        await AssertOwnedDatabaseIdentityAsync();

        var ownerId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        await SeedOwnerAndCanonicalAsync(
            ownerId,
            canonicalId,
            canonicalKey: $"pilsner.{canonicalId:N}",
            name: "Pilsner",
            kind: "Malt",
            isActive: true
        );

        // Include sub-microsecond ticks (7 ticks = 700 ns) to verify truncation to PostgreSQL microseconds.
        var rawClock = new DateTimeOffset(
            2026,
            12,
            2,
            15,
            30,
            45,
            123,
            TimeSpan.FromHours(3)
        ).AddTicks(4567);
        var expectedTruncatedUtc = new DateTimeOffset(
            rawClock.ToUniversalTime().UtcTicks - (rawClock.ToUniversalTime().UtcTicks % 10L),
            TimeSpan.Zero
        );
        var fakeClock = new FixedTimeProvider(rawClock);
        var purchaseDate = new DateOnly(2026, 12, 1);

        RecordInventoryReceiptResult receiptResult;
        await using (var scope = this.CreateScopedSession(ownerId, fakeClock))
        {
            var result = await scope
                .ServiceProvider.GetRequiredService<IInventoryReceiptCommands>()
                .RecordReceiptAsync(
                    new RecordInventoryReceiptCommand(
                        "tg-msg-1001",
                        "  Pilsner  ",
                        1m,
                        "kg",
                        canonicalId,
                        null,
                        purchaseDate
                    )
                );
            Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
            receiptResult = result.Value!;
        }

        Assert.False(receiptResult.WasReplayed);
        Assert.Equal(1000m, receiptResult.ReceivedAmount);
        Assert.Equal("g", receiptResult.Unit);
        Assert.Equal(expectedTruncatedUtc, receiptResult.CommittedAt);
        Assert.Equal(0L, receiptResult.CommittedAt.UtcTicks % 10L);

        await using (var verify = this.fixture.CreateRuntimeContext())
        {
            var op = await verify
                .Set<DomainOperationRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == receiptResult.OperationId);
            Assert.Equal(ownerId, op.UserId);
            Assert.Equal("RecordInventoryReceipt", op.Kind);
            Assert.Equal("tg-msg-1001", op.IdempotencyKey);
            Assert.Equal("Committed", op.Status);
            Assert.Equal(expectedTruncatedUtc, op.CommittedAt);
            Assert.Null(op.ConfirmedAt);
            Assert.Null(op.ConfirmedPreviewHash);
            Assert.Null(op.ConfirmationSourceMessageId);
            Assert.Null(op.ConfirmationCallbackDigest);
            Assert.Null(op.ErrorCode);

            var item = await verify
                .InventoryItems.AsNoTracking()
                .SingleAsync(x => x.Id == receiptResult.InventoryItemId);
            Assert.Equal(ownerId, item.UserId);
            Assert.Equal(canonicalId, item.CanonicalIngredientId);
            Assert.Equal("Pilsner", item.OriginalName);
            Assert.Equal(1000m, item.InitialAmount);
            Assert.Equal("g", item.InitialUnit);
            Assert.Equal(1000m, item.CurrentAmount);
            Assert.Equal("Malt", item.IngredientKind);
            Assert.Equal("Unknown", item.PackageState);
            Assert.Equal(purchaseDate, item.PurchasedOn);
            Assert.Null(item.ShoppingListItemId);
            Assert.Null(item.CurrentValuationId);
            Assert.Equal(1L, item.ConcurrencyVersion);
            Assert.Equal(expectedTruncatedUtc, item.CreatedAt);
            Assert.Equal(expectedTruncatedUtc, item.UpdatedAt);

            var transactions = await verify
                .Set<InventoryTransactionRow>()
                .AsNoTracking()
                .Where(x => x.UserId == ownerId)
                .ToListAsync();
            var tx = Assert.Single(transactions);
            Assert.Equal(receiptResult.InventoryTransactionId, tx.Id);
            Assert.Equal(receiptResult.InventoryItemId, tx.InventoryItemId);
            Assert.Equal(receiptResult.OperationId, tx.OperationId);
            Assert.Equal(0, tx.LineNumber);
            Assert.Equal("Receipt", tx.Kind);
            Assert.Equal(1000m, tx.AmountDelta);
            Assert.Null(tx.CorrectionOfId);
            Assert.Null(tx.OccurredAt);
            Assert.Equal("Standalone inventory receipt", tx.Reason);
            Assert.Equal(expectedTruncatedUtc, tx.CreatedAt);

            var audits = await verify
                .Set<DomainAuditRow>()
                .AsNoTracking()
                .Where(x => x.OperationId == receiptResult.OperationId)
                .ToListAsync();
            var audit = Assert.Single(audits);
            Assert.Equal(ownerId, audit.UserId);
            Assert.Equal("InventoryItem", audit.EntityKind);
            Assert.Equal(receiptResult.InventoryItemId, audit.EntityId);
            Assert.Equal("InventoryReceiptRecorded", audit.Action);
            Assert.Null(audit.Details);
        }

        await using (var readScope = this.CreateScopedSession(ownerId))
        {
            var detailed = await readScope
                .ServiceProvider.GetRequiredService<IInventoryQueries>()
                .GetDetailedAsync(
                    new InventoryDetailedQuery([new IngredientIdentity(null, canonicalId)])
                );
            Assert.True(detailed.IsSuccess);
            var balance = Assert.Single(detailed.Value!.Items);
            Assert.Equal(1000m, balance.Amount);
            Assert.Equal("g", balance.Unit);
            Assert.Equal(1L, balance.PackageCount);
            Assert.Equal("Pilsner", balance.Name);

            var pkgResult = await readScope
                .ServiceProvider.GetRequiredService<IInventoryPackageQueries>()
                .GetPackageAsync(new InventoryPackageQuery(receiptResult.InventoryItemId));
            Assert.True(pkgResult.IsSuccess);
            Assert.Equal("Pilsner", pkgResult.Value!.Package.OriginalName);
            Assert.Equal(1000m, pkgResult.Value.InitialAmount);
            Assert.Equal(1000m, pkgResult.Value.Package.CurrentAmount);
            Assert.Equal(purchaseDate, pkgResult.Value.PurchasedOn);
        }
    }

    [Fact]
    public async Task Unmapped_receipt_explicit_kind_override_and_cross_owner_keys_are_isolated()
    {
        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        await SeedOwnerAndCanonicalAsync(
            ownerA,
            canonicalId,
            canonicalKey: $"malt.{canonicalId:N}",
            name: "Base Malt",
            kind: "Malt",
            isActive: true
        );
        await SeedOwnerOnlyAsync(ownerB);

        RecordInventoryReceiptResult unmappedResult;
        await using (var scopeA1 = this.CreateScopedSession(ownerA))
        {
            var res = await scopeA1
                .ServiceProvider.GetRequiredService<IInventoryReceiptCommands>()
                .RecordReceiptAsync(
                    new RecordInventoryReceiptCommand(
                        "shared-idempotency-key",
                        "  House  Special Blend #4  ",
                        500m,
                        "ml"
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            unmappedResult = res.Value!;
        }

        RecordInventoryReceiptResult explicitOverrideResult;
        await using (var scopeA2 = this.CreateScopedSession(ownerA))
        {
            var res = await scopeA2
                .ServiceProvider.GetRequiredService<IInventoryReceiptCommands>()
                .RecordReceiptAsync(
                    new RecordInventoryReceiptCommand(
                        "override-kind-key",
                        "Roasted Pilsner",
                        2m,
                        "lb",
                        canonicalId,
                        "Adjunct"
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            explicitOverrideResult = res.Value!;
        }

        RecordInventoryReceiptResult ownerBResult;
        await using (var scopeB = this.CreateScopedSession(ownerB))
        {
            var res = await scopeB
                .ServiceProvider.GetRequiredService<IInventoryReceiptCommands>()
                .RecordReceiptAsync(
                    new RecordInventoryReceiptCommand(
                        "shared-idempotency-key",
                        "Owner B Pack",
                        3m,
                        "each"
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            ownerBResult = res.Value!;
        }

        Assert.NotEqual(unmappedResult.OperationId, ownerBResult.OperationId);
        Assert.NotEqual(unmappedResult.InventoryItemId, ownerBResult.InventoryItemId);
        Assert.False(ownerBResult.WasReplayed);

        await using (var verify = this.fixture.CreateRuntimeContext())
        {
            var unmappedItem = await verify
                .InventoryItems.AsNoTracking()
                .SingleAsync(x => x.Id == unmappedResult.InventoryItemId);
            Assert.Null(unmappedItem.CanonicalIngredientId);
            Assert.Null(unmappedItem.IngredientKind);
            Assert.Equal("House  Special Blend #4", unmappedItem.OriginalName);

            var overrideItem = await verify
                .InventoryItems.AsNoTracking()
                .SingleAsync(x => x.Id == explicitOverrideResult.InventoryItemId);
            Assert.Equal(canonicalId, overrideItem.CanonicalIngredientId);
            Assert.Equal("Adjunct", overrideItem.IngredientKind);
            Assert.Equal(907.18474m, overrideItem.InitialAmount);
        }

        await using (var readScope = this.CreateScopedSession(ownerA))
        {
            var common = await readScope
                .ServiceProvider.GetRequiredService<IInventoryQueries>()
                .GetCommonAsync(new InventoryCommonQuery());
            Assert.True(common.IsSuccess);
            Assert.Contains(
                common.Value!.Items,
                x =>
                    x.IsUnmapped
                    && x.RootIngredient.CanonicalIngredientId is null
                    && x.Unit == "ml"
                    && x.Amount == 500m
            );
        }
    }

    [Fact]
    public async Task Replay_is_immutable_after_stock_consumption_and_canonical_deactivation()
    {
        var ownerId = Guid.NewGuid();
        var activeCanonicalId = Guid.NewGuid();
        var inactiveCanonicalId = Guid.NewGuid();
        await SeedOwnerAndCanonicalAsync(
            ownerId,
            activeCanonicalId,
            canonicalKey: $"active.{activeCanonicalId:N}",
            name: "Saaz",
            kind: "Hop",
            isActive: true
        );
        await SeedCanonicalOnlyAsync(
            inactiveCanonicalId,
            canonicalKey: $"inactive.{inactiveCanonicalId:N}",
            name: "Old Hop",
            kind: "Hop",
            isActive: false
        );

        // Missing or inactive canonical fails new write with NotFound
        await using (var missingScope = this.CreateScopedSession(ownerId))
        {
            var missingRes = await missingScope
                .ServiceProvider.GetRequiredService<IInventoryReceiptCommands>()
                .RecordReceiptAsync(
                    new RecordInventoryReceiptCommand(
                        "k-missing",
                        "Unknown",
                        100m,
                        "g",
                        Guid.NewGuid()
                    )
                );
            Assert.Equal(
                new CommandError(CommandFailureKind.NotFound, "CanonicalIngredientId"),
                missingRes.Error
            );
        }

        await using (var inactiveScope = this.CreateScopedSession(ownerId))
        {
            var inactiveRes = await inactiveScope
                .ServiceProvider.GetRequiredService<IInventoryReceiptCommands>()
                .RecordReceiptAsync(
                    new RecordInventoryReceiptCommand(
                        "k-inactive",
                        "Old Hop",
                        100m,
                        "g",
                        inactiveCanonicalId
                    )
                );
            Assert.Equal(
                new CommandError(CommandFailureKind.NotFound, "CanonicalIngredientId"),
                inactiveRes.Error
            );
        }

        RecordInventoryReceiptResult original;
        await using (var writeScope = this.CreateScopedSession(ownerId))
        {
            var res = await writeScope
                .ServiceProvider.GetRequiredService<IInventoryReceiptCommands>()
                .RecordReceiptAsync(
                    new RecordInventoryReceiptCommand(
                        "replay-key-1",
                        "Saaz",
                        1m,
                        "kg",
                        activeCanonicalId
                    )
                );
            Assert.True(res.IsSuccess);
            original = res.Value!;
        }

        // Simulate later stock consumption and canonical deactivation
        await using (var mutate = this.fixture.CreateRuntimeContext())
        {
            var item = await mutate.InventoryItems.SingleAsync(x =>
                x.Id == original.InventoryItemId
            );
            item.CurrentAmount = 250m;
            var canonical = await mutate.CanonicalIngredients.SingleAsync(x =>
                x.Id == activeCanonicalId
            );
            canonical.IsActive = false;
            await mutate.SaveChangesAsync();
        }

        // Replay using numerically equivalent 1000.0 g and a later clock
        var laterClock = new FixedTimeProvider(
            new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero)
        );
        await using (var replayScope = this.CreateScopedSession(ownerId, laterClock))
        {
            var replayRes = await replayScope
                .ServiceProvider.GetRequiredService<IInventoryReceiptCommands>()
                .RecordReceiptAsync(
                    new RecordInventoryReceiptCommand(
                        "replay-key-1",
                        "  Saaz  ",
                        1000.0m,
                        "G",
                        activeCanonicalId
                    )
                );
            Assert.True(replayRes.IsSuccess, $"Unexpected error: {replayRes.Error}");
            var replay = replayRes.Value!;
            Assert.True(replay.WasReplayed);
            Assert.Equal(original.OperationId, replay.OperationId);
            Assert.Equal(original.InventoryItemId, replay.InventoryItemId);
            Assert.Equal(original.InventoryTransactionId, replay.InventoryTransactionId);
            Assert.Equal(1000m, replay.ReceivedAmount);
            Assert.Equal("g", replay.Unit);
            Assert.Equal(original.CommittedAt, replay.CommittedAt);
        }
    }

    [Fact]
    public async Task Concurrent_same_key_callers_serialize_and_mismatched_hash_conflicts()
    {
        var ownerId = Guid.NewGuid();
        await SeedOwnerOnlyAsync(ownerId);

        var firstReadyToCommit = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var releaseFirstCommit = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var secondWaitingOnLock = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        var firstInterceptor = new CommitBarrierInterceptor(
            firstReadyToCommit,
            releaseFirstCommit.Task
        );
        var secondInterceptor = new LockAttemptObserverInterceptor(secondWaitingOnLock);

        using var concurrencyCts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        Task<CommandResult<RecordInventoryReceiptResult>>? worker1 = null;
        Task<CommandResult<RecordInventoryReceiptResult>>? worker2 = null;

        try
        {
            worker1 = Task.Run(
                async () =>
                {
                    await using var scope = this.CreateScopedSession(
                        ownerId,
                        interceptor: firstInterceptor
                    );
                    return await scope
                        .ServiceProvider.GetRequiredService<IInventoryReceiptCommands>()
                        .RecordReceiptAsync(
                            new RecordInventoryReceiptCommand("race-key-1", "Pilsner", 1m, "kg"),
                            concurrencyCts.Token
                        );
                },
                concurrencyCts.Token
            );

            using (var firstDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(15)))
            {
                var firstDelay = Task.Delay(Timeout.InfiniteTimeSpan, firstDeadline.Token);
                var completedFirst = await Task.WhenAny(
                    firstReadyToCommit.Task,
                    worker1,
                    firstDelay
                );
                await firstDeadline.CancelAsync();
                if (completedFirst != firstReadyToCommit.Task)
                {
                    var firstResult = worker1.IsCompletedSuccessfully ? await worker1 : null;
                    if (worker1.IsFaulted)
                    {
                        await worker1;
                    }

                    Assert.Fail(
                        $"Worker 1 did not reach commit barrier (error={firstResult?.Error})."
                    );
                }
            }

            worker2 = Task.Run(
                async () =>
                {
                    await using var scope = this.CreateScopedSession(
                        ownerId,
                        interceptor: secondInterceptor
                    );
                    return await scope
                        .ServiceProvider.GetRequiredService<IInventoryReceiptCommands>()
                        .RecordReceiptAsync(
                            new RecordInventoryReceiptCommand(
                                "race-key-1",
                                "Pilsner",
                                1000.0m,
                                "g"
                            ),
                            concurrencyCts.Token
                        );
                },
                concurrencyCts.Token
            );

            using (var secondDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(15)))
            {
                var secondDelay = Task.Delay(Timeout.InfiniteTimeSpan, secondDeadline.Token);
                var completedSecond = await Task.WhenAny(
                    secondWaitingOnLock.Task,
                    worker2,
                    secondDelay
                );
                await secondDeadline.CancelAsync();
                if (completedSecond != secondWaitingOnLock.Task)
                {
                    var secondResult = worker2.IsCompletedSuccessfully ? await worker2 : null;
                    if (worker2.IsFaulted)
                    {
                        await worker2;
                    }

                    Assert.Fail(
                        $"Worker 2 did not reach advisory lock attempt (error={secondResult?.Error})."
                    );
                }
            }

            Assert.False(worker1.IsCompleted);
            releaseFirstCommit.TrySetResult();

            var results = await Task.WhenAll(worker1, worker2);
            Assert.True(results[0].IsSuccess, $"Worker 1 failed: {results[0].Error}");
            Assert.True(results[1].IsSuccess, $"Worker 2 failed: {results[1].Error}");
            Assert.False(results[0].Value!.WasReplayed);
            Assert.True(results[1].Value!.WasReplayed);
            Assert.Equal(results[0].Value!.OperationId, results[1].Value!.OperationId);
            Assert.Equal(results[0].Value!.InventoryItemId, results[1].Value!.InventoryItemId);
            Assert.Equal(
                results[0].Value!.InventoryTransactionId,
                results[1].Value!.InventoryTransactionId
            );
        }
        finally
        {
            releaseFirstCommit.TrySetResult();
            if (
                (worker1 is not null && !worker1.IsCompleted)
                || (worker2 is not null && !worker2.IsCompleted)
            )
            {
                await concurrencyCts.CancelAsync();
            }

            Task[] startedWorkers = [.. new Task?[] { worker1, worker2 }.OfType<Task>()];
            if (startedWorkers.Length > 0)
            {
                try
                {
                    await Task.WhenAll(startedWorkers);
                }
                catch
                {
                    // Drain started workers and dispose their ScopedSessions without masking the primary test failure.
                }
            }
        }

        // Same key with different payload returns Conflict
        await using (var conflictScope = this.CreateScopedSession(ownerId))
        {
            var conflict = await conflictScope
                .ServiceProvider.GetRequiredService<IInventoryReceiptCommands>()
                .RecordReceiptAsync(
                    new RecordInventoryReceiptCommand("race-key-1", "Pilsner", 2m, "kg")
                );
            Assert.Equal(
                new CommandError(CommandFailureKind.Conflict, "IdempotencyKey"),
                conflict.Error
            );
        }

        await using (var verify = this.fixture.CreateRuntimeContext())
        {
            Assert.Equal(
                1,
                await verify.Set<DomainOperationRow>().CountAsync(x => x.UserId == ownerId)
            );
            Assert.Equal(1, await verify.InventoryItems.CountAsync(x => x.UserId == ownerId));
            Assert.Equal(
                1,
                await verify.Set<InventoryTransactionRow>().CountAsync(x => x.UserId == ownerId)
            );
            Assert.Equal(
                1,
                await verify.Set<DomainAuditRow>().CountAsync(x => x.UserId == ownerId)
            );
        }
    }

    [Fact]
    public async Task Failure_after_flush_before_commit_leaves_zero_rows_and_retry_succeeds()
    {
        var ownerId = Guid.NewGuid();
        await SeedOwnerOnlyAsync(ownerId);

        var insertCounter = new InsertCountingInterceptor();
        var failingInterceptor = new FailBeforeCommitInterceptor();
        await using (
            var failScope = this.CreateScopedSession(
                ownerId,
                interceptors: [insertCounter, failingInterceptor]
            )
        )
        {
            var commands =
                failScope.ServiceProvider.GetRequiredService<IInventoryReceiptCommands>();
            await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
                commands.RecordReceiptAsync(
                    new RecordInventoryReceiptCommand("rollback-key-1", "Cascade", 250m, "g")
                )
            );
        }

        Assert.True(insertCounter.InsertsObserved >= 4);

        await using (var verifyEmpty = this.fixture.CreateRuntimeContext())
        {
            Assert.Equal(
                0,
                await verifyEmpty.Set<DomainOperationRow>().CountAsync(x => x.UserId == ownerId)
            );
            Assert.Equal(0, await verifyEmpty.InventoryItems.CountAsync(x => x.UserId == ownerId));
            Assert.Equal(
                0,
                await verifyEmpty
                    .Set<InventoryTransactionRow>()
                    .CountAsync(x => x.UserId == ownerId)
            );
            Assert.Equal(
                0,
                await verifyEmpty.Set<DomainAuditRow>().CountAsync(x => x.UserId == ownerId)
            );
        }

        // Explicit retry in fresh scope with same key succeeds cleanly
        await using (var retryScope = this.CreateScopedSession(ownerId))
        {
            var retryRes = await retryScope
                .ServiceProvider.GetRequiredService<IInventoryReceiptCommands>()
                .RecordReceiptAsync(
                    new RecordInventoryReceiptCommand("rollback-key-1", "Cascade", 250m, "g")
                );
            Assert.True(retryRes.IsSuccess, $"Retry failed: {retryRes.Error}");
            Assert.False(retryRes.Value!.WasReplayed);
            Assert.Equal(250m, retryRes.Value.ReceivedAmount);
        }
    }

    [Fact]
    public async Task Pre_cancelled_token_throws_before_starting_transaction_or_sql()
    {
        var ownerId = Guid.NewGuid();
        await SeedOwnerOnlyAsync(ownerId);

        var insertCounter = new InsertCountingInterceptor();
        await using var scope = this.CreateScopedSession(ownerId, interceptors: [insertCounter]);
        var commands = scope.ServiceProvider.GetRequiredService<IInventoryReceiptCommands>();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            commands.RecordReceiptAsync(
                new RecordInventoryReceiptCommand("cancelled-key-1", "Cascade", 250m, "g"),
                cts.Token
            )
        );
        Assert.Equal(0, insertCounter.TotalCommandsObserved);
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

    private async Task SeedCanonicalOnlyAsync(
        Guid canonicalId,
        string canonicalKey,
        string name,
        string kind,
        bool isActive
    )
    {
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        await using var context = this.fixture.CreateRuntimeContext();
        context.CanonicalIngredients.Add(
            new CanonicalIngredientRow
            {
                Id = canonicalId,
                CanonicalKey = canonicalKey,
                Kind = kind,
                Name = name,
                Aliases = [],
                IsActive = isActive,
                DefaultStockMode = "Tracked",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            }
        );
        await context.SaveChangesAsync();
    }

    private async Task SeedOwnerAndCanonicalAsync(
        Guid ownerId,
        Guid canonicalId,
        string canonicalKey,
        string name,
        string kind,
        bool isActive
    )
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
        context.CanonicalIngredients.Add(
            new CanonicalIngredientRow
            {
                Id = canonicalId,
                CanonicalKey = canonicalKey,
                Kind = kind,
                Name = name,
                Aliases = [],
                IsActive = isActive,
                DefaultStockMode = "Tracked",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            }
        );
        await context.SaveChangesAsync();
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

    private sealed class LockAttemptObserverInterceptor(TaskCompletionSource lockIssued)
        : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (
                command.CommandText.Contains(
                    "pg_advisory_xact_lock",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                lockIssued.TrySetResult();
            }

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            if (
                command.CommandText.Contains(
                    "pg_advisory_xact_lock",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                lockIssued.TrySetResult();
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class InsertCountingInterceptor : DbCommandInterceptor
    {
        public int InsertsObserved { get; private set; }

        public int TotalCommandsObserved { get; private set; }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            this.CountSql(command.CommandText);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            this.CountSql(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void CountSql(string commandText)
        {
            this.TotalCommandsObserved++;
            var index = 0;
            while (
                (
                    index = commandText.IndexOf(
                        "INSERT INTO",
                        index,
                        StringComparison.OrdinalIgnoreCase
                    )
                ) >= 0
            )
            {
                this.InsertsObserved++;
                index += "INSERT INTO".Length;
            }
        }
    }

    private sealed class FailBeforeCommitInterceptor : DbTransactionInterceptor
    {
        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default
        )
        {
            throw new InvalidOperationException("Simulated failure right before commit.");
        }
    }
}
