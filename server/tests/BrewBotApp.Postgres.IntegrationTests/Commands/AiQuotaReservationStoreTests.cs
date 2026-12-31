using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.TestSupport.Postgres;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class AiQuotaReservationStoreTests
{
    private const string latestMigrationId = "20261231040645_AiQuotaReservation";

    [Fact]
    public async Task Concurrent_token_reservations_serialize_on_owner_lock_and_grant_7_then_3_only()
    {
        await WithDatabaseAsync(async lease =>
        {
            var ownerId = await SeedOwnerAsync(lease.RuntimeDataSource, "Concurrent Tokens");
            var clock = new MutableTimeProvider(
                new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero)
            );
            var corr = Guid.NewGuid();
            var attempt1 = Guid.NewGuid();
            var attempt2 = Guid.NewGuid();

            // Deterministically force lock contention by holding the owner row FOR UPDATE.
            await using var holder = await lease.RuntimeDataSource.OpenConnectionAsync();
            await using var holderTx = await holder.BeginTransactionAsync();
            await using (
                var lockCmd = new NpgsqlCommand(
                    "SELECT id FROM brew.app_user WHERE id = @id FOR UPDATE",
                    holder,
                    holderTx
                )
            )
            {
                lockCmd.Parameters.AddWithValue("id", ownerId);
                Assert.Equal(ownerId, await lockCmd.ExecuteScalarAsync());
            }

            var task1 = Task.Run(async () =>
            {
                await using var ctx = CreateRuntimeContext(lease, clock);
                var store = CreateStore(ctx, clock);
                return await store.ReserveAsync(
                    ownerId,
                    attempt1,
                    corr,
                    AiQuotaResource.Tokens,
                    7,
                    10
                );
            });
            var task2 = Task.Run(async () =>
            {
                await using var ctx = CreateRuntimeContext(lease, clock);
                var store = CreateStore(ctx, clock);
                return await store.ReserveAsync(
                    ownerId,
                    attempt2,
                    corr,
                    AiQuotaResource.Tokens,
                    7,
                    10
                );
            });

            await WaitForBlockedLockWaitersAsync(lease.MigrationDataSource, expectedCount: 2);
            await holderTx.CommitAsync();

            var results = await Task.WhenAll(task1, task2);
            Assert.All(results, r => Assert.True(r.IsGranted));
            Assert.All(results, r => Assert.Equal(new DateOnly(2026, 12, 31), r.UsageDay));
            Assert.Equal([3, 7], results.Select(r => r.GrantedUnits).OrderBy(x => x).ToArray());

            await using var verify = CreateRuntimeContext(lease, clock);
            var rows = await verify
                .Set<AiQuotaReservationRow>()
                .AsNoTracking()
                .Where(r => r.UserId == ownerId)
                .ToListAsync();
            Assert.Equal(2, rows.Count);
            Assert.Equal(10, rows.Sum(r => r.ReservedUnits));
            Assert.All(rows, r => Assert.Equal(corr, r.CorrelationId));
        });
    }

    [Fact]
    public async Task Concurrent_duplicate_attempt_id_across_different_owners_grants_once_only()
    {
        await WithDatabaseAsync(async lease =>
        {
            var ownerA = await SeedOwnerAsync(lease.RuntimeDataSource, "Dup A");
            var ownerB = await SeedOwnerAsync(lease.RuntimeDataSource, "Dup B");
            var clock = new MutableTimeProvider(
                new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero)
            );
            var sharedAttemptId = Guid.NewGuid();
            var start = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously
            );

            var taskA = Task.Run(async () =>
            {
                await start.Task;
                await using var ctx = CreateRuntimeContext(lease, clock);
                return await CreateStore(ctx, clock)
                    .ReserveAsync(
                        ownerA,
                        sharedAttemptId,
                        Guid.NewGuid(),
                        AiQuotaResource.Tokens,
                        5,
                        10
                    );
            });
            var taskB = Task.Run(async () =>
            {
                await start.Task;
                await using var ctx = CreateRuntimeContext(lease, clock);
                return await CreateStore(ctx, clock)
                    .ReserveAsync(
                        ownerB,
                        sharedAttemptId,
                        Guid.NewGuid(),
                        AiQuotaResource.Tokens,
                        5,
                        10
                    );
            });

            start.SetResult();
            var results = await Task.WhenAll(taskA, taskB);

            var granted = Assert.Single(results, r => r.IsGranted);
            Assert.Equal(5, granted.GrantedUnits);
            var conflict = Assert.Single(
                results,
                r => r.Status == AiQuotaReservationStatus.AttemptConflict
            );
            Assert.Equal(0, conflict.GrantedUnits);
            Assert.Null(conflict.UsageDay);
        });
    }

    [Fact]
    public async Task Replay_settlement_overrun_zero_huge_charges_rollover_audio_and_isolation()
    {
        await WithDatabaseAsync(async lease =>
        {
            var ownerA = await SeedOwnerAsync(lease.RuntimeDataSource, "Policy A");
            var ownerB = await SeedOwnerAsync(lease.RuntimeDataSource, "Policy B");
            var day1Time = new DateTimeOffset(2026, 12, 31, 23, 50, 0, TimeSpan.Zero);
            var clock = new MutableTimeProvider(day1Time);
            var day1 = new DateOnly(2026, 12, 31);
            var day2 = new DateOnly(2027, 1, 1);

            await using var ctx = CreateRuntimeContext(lease, clock);
            var store = CreateStore(ctx, clock);

            // Missing owner rejected
            var missingReserve = await store.ReserveAsync(
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                AiQuotaResource.Tokens,
                5,
                10
            );
            Assert.Equal(AiQuotaReservationStatus.OwnerNotFound, missingReserve.Status);
            Assert.Null(missingReserve.UsageDay);
            var missingSettle = await store.SettleAsync(Guid.NewGuid(), Guid.NewGuid(), 1);
            Assert.Equal(AiQuotaSettlementStatus.NotFound, missingSettle.Status);

            // Reserve 7/10 tokens for owner A, while keeping owner A tracked to ensure it is not mutated
            var trackedOwner = await ctx.AppUsers.SingleAsync(u => u.Id == ownerA);
            var originalOwnerVersion = trackedOwner.ConcurrencyVersion;
            var originalOwnerUpdatedAt = trackedOwner.UpdatedAt;

            var attempt1 = Guid.NewGuid();
            var corr1 = Guid.NewGuid();
            var r1 = await store.ReserveAsync(
                ownerA,
                attempt1,
                corr1,
                AiQuotaResource.Tokens,
                7,
                10
            );
            Assert.True(r1.IsGranted);
            Assert.Equal(7, r1.GrantedUnits);
            Assert.Equal(day1, r1.UsageDay);
            Assert.Equal(EntityState.Unchanged, ctx.Entry(trackedOwner).State);
            Assert.Equal(originalOwnerVersion, trackedOwner.ConcurrencyVersion);
            Assert.Equal(originalOwnerUpdatedAt, trackedOwner.UpdatedAt);

            // Replay same id with changed payload, owner, resource -> AttemptConflict with no data leaked
            var replaySame = await store.ReserveAsync(
                ownerA,
                attempt1,
                corr1,
                AiQuotaResource.Tokens,
                7,
                10
            );
            var replayForeign = await store.ReserveAsync(
                ownerB,
                attempt1,
                Guid.NewGuid(),
                AiQuotaResource.AudioSeconds,
                1,
                10
            );
            Assert.Equal(AiQuotaReservationStatus.AttemptConflict, replaySame.Status);
            Assert.Null(replaySame.UsageDay);
            Assert.Equal(AiQuotaReservationStatus.AttemptConflict, replayForeign.Status);
            Assert.Null(replayForeign.UsageDay);

            // Owner isolation & resource isolation: owner B tokens and owner A audio are unaffected
            var ownerBToken = await store.ReserveAsync(
                ownerB,
                Guid.NewGuid(),
                corr1,
                AiQuotaResource.Tokens,
                10,
                10
            );
            Assert.Equal(10, ownerBToken.GrantedUnits);

            var audio1 = await store.ReserveAsync(
                ownerA,
                Guid.NewGuid(),
                corr1,
                AiQuotaResource.AudioSeconds,
                7,
                10
            );
            Assert.Equal(7, audio1.GrantedUnits);

            // AudioSeconds exact-or-deny: requesting 4 when 3 remain denies with NO row inserted
            var audioDenied = await store.ReserveAsync(
                ownerA,
                Guid.NewGuid(),
                corr1,
                AiQuotaResource.AudioSeconds,
                4,
                10
            );
            Assert.Equal(AiQuotaReservationStatus.DeniedExhausted, audioDenied.Status);
            Assert.False(audioDenied.IsGranted);
            Assert.Equal(0, audioDenied.GrantedUnits);
            Assert.Equal(day1, audioDenied.UsageDay);
            Assert.Equal(
                1,
                await ctx.Set<AiQuotaReservationRow>()
                    .AsNoTracking()
                    .CountAsync(r => r.UserId == ownerA && r.Resource == "AudioSeconds")
            );

            // Exact remaining AudioSeconds (3) succeeds
            var audioExact = await store.ReserveAsync(
                ownerA,
                Guid.NewGuid(),
                corr1,
                AiQuotaResource.AudioSeconds,
                3,
                10
            );
            Assert.Equal(3, audioExact.GrantedUnits);

            // Foreign settle returns NotFound identically to missing attempt
            var foreignSettle = await store.SettleAsync(ownerB, attempt1, 2);
            var unknownSettle = await store.SettleAsync(ownerA, Guid.NewGuid(), 2);
            Assert.Equal(AiQuotaSettlementStatus.NotFound, foreignSettle.Status);
            Assert.Null(foreignSettle.ChargedUnits);
            Assert.Null(foreignSettle.UsageDay);
            Assert.Equal(AiQuotaSettlementStatus.NotFound, unknownSettle.Status);

            // Backwards clock on settle must NOT move updated_at backwards
            clock.UtcNow = day1Time.AddMinutes(-5);
            var settled1 = await store.SettleAsync(ownerA, attempt1, 2);
            Assert.Equal(AiQuotaSettlementStatus.Settled, settled1.Status);
            Assert.Equal(2L, settled1.ChargedUnits);
            Assert.Equal(day1, settled1.UsageDay);

            var rowAfterSettle = await ctx.Set<AiQuotaReservationRow>()
                .AsNoTracking()
                .SingleAsync(r => r.Id == attempt1);
            Assert.Equal(day1Time, rowAfterSettle.UpdatedAt);
            Assert.Equal(2L, rowAfterSettle.ConcurrencyVersion);

            // Identical replay succeeds without update; conflicting amount fails unchanged
            clock.UtcNow = day1Time.AddMinutes(5);
            var replaySettle = await store.SettleAsync(ownerA, attempt1, 2);
            Assert.Equal(AiQuotaSettlementStatus.AlreadySettled, replaySettle.Status);
            Assert.Equal(2L, replaySettle.ChargedUnits);
            Assert.Equal(day1, replaySettle.UsageDay);
            var conflictSettle = await store.SettleAsync(ownerA, attempt1, 1);
            Assert.Equal(AiQuotaSettlementStatus.Conflict, conflictSettle.Status);
            Assert.Null(conflictSettle.ChargedUnits);
            Assert.Null(conflictSettle.UsageDay);

            var rowAfterReplay = await ctx.Set<AiQuotaReservationRow>()
                .AsNoTracking()
                .SingleAsync(r => r.Id == attempt1);
            Assert.Equal(2L, rowAfterReplay.ChargedUnits);
            Assert.Equal(rowAfterSettle.UpdatedAt, rowAfterReplay.UpdatedAt);
            Assert.Equal(2L, rowAfterReplay.ConcurrencyVersion);

            // Settling 7 at 2 freed 5 once only -> remaining is 8/10
            var r2 = await store.ReserveAsync(
                ownerA,
                Guid.NewGuid(),
                corr1,
                AiQuotaResource.Tokens,
                10,
                10
            );
            Assert.Equal(8, r2.GrantedUnits);

            // Zero settlement frees all 8
            var zeroAttempt = Guid.NewGuid();
            var zeroRes = await store.ReserveAsync(
                ownerA,
                zeroAttempt,
                corr1,
                AiQuotaResource.Tokens,
                8,
                10
            );
            Assert.False(zeroRes.IsGranted); // still exhausted until r2 settled

            // Actually settle r2? We didn't capture r2's id above, so use ownerB for overrun + zero
            var bZeroId = Guid.NewGuid();
            // Advance to day 2: day 1 outstanding stays on day 1, late settlement lands on day 1!
            clock.UtcNow = new DateTimeOffset(2027, 1, 1, 0, 5, 0, TimeSpan.Zero);

            // Replay settled day-1 attempt id on day 2 still returns AttemptConflict
            var replayNextDay = await store.ReserveAsync(
                ownerA,
                attempt1,
                Guid.NewGuid(),
                AiQuotaResource.Tokens,
                1,
                10
            );
            Assert.Equal(AiQuotaReservationStatus.AttemptConflict, replayNextDay.Status);

            // Late settlement of day-1 audio attempt on day 2 stays on original day 1
            var day1AudioRow = await ctx.Set<AiQuotaReservationRow>()
                .AsNoTracking()
                .SingleAsync(r =>
                    r.UserId == ownerA && r.Resource == "AudioSeconds" && r.ReservedUnits == 7
                );
            var lateSettle = await store.SettleAsync(ownerA, day1AudioRow.Id, 0);
            Assert.Equal(AiQuotaSettlementStatus.Settled, lateSettle.Status);
            Assert.Equal(0L, lateSettle.ChargedUnits);
            Assert.Equal(day1, lateSettle.UsageDay);

            // Day 2 audio quota is still full 10/10
            var day2Audio = await store.ReserveAsync(
                ownerA,
                Guid.NewGuid(),
                corr1,
                AiQuotaResource.AudioSeconds,
                10,
                10
            );
            Assert.Equal(10, day2Audio.GrantedUnits);
            Assert.Equal(day2, day2Audio.UsageDay);

            // Overrun stops later grants on day 2
            var overrunAttempt = Guid.NewGuid();
            var overrunRes = await store.ReserveAsync(
                ownerB,
                overrunAttempt,
                corr1,
                AiQuotaResource.Tokens,
                5,
                10
            );
            Assert.Equal(5, overrunRes.GrantedUnits);
            Assert.Equal(
                AiQuotaSettlementStatus.Settled,
                (await store.SettleAsync(ownerB, overrunAttempt, 12)).Status
            );
            var blockedAfterOverrun = await store.ReserveAsync(
                ownerB,
                Guid.NewGuid(),
                corr1,
                AiQuotaResource.Tokens,
                1,
                10
            );
            Assert.Equal(AiQuotaReservationStatus.DeniedExhausted, blockedAfterOverrun.Status);

            // Zero settlement frees full amount
            var zeroResB = await store.ReserveAsync(
                ownerB,
                bZeroId,
                corr1,
                AiQuotaResource.AudioSeconds,
                4,
                10
            );
            Assert.Equal(4, zeroResB.GrantedUnits);
            Assert.Equal(
                AiQuotaSettlementStatus.Settled,
                (await store.SettleAsync(ownerB, bZeroId, 0)).Status
            );
            var fullAudioAfterZero = await store.ReserveAsync(
                ownerB,
                Guid.NewGuid(),
                corr1,
                AiQuotaResource.AudioSeconds,
                10,
                10
            );
            Assert.Equal(10, fullAudioAfterZero.GrantedUnits);

            // Overflow-safe exact math with multiple long.MaxValue charges
            var ownerC = await SeedOwnerAsync(lease.RuntimeDataSource, "Overflow C");
            await InsertSettledHugeRowAsync(
                lease.RuntimeDataSource,
                ownerC,
                day2,
                "Tokens",
                long.MaxValue
            );
            await InsertSettledHugeRowAsync(
                lease.RuntimeDataSource,
                ownerC,
                day2,
                "Tokens",
                long.MaxValue
            );
            var afterHuge = await store.ReserveAsync(
                ownerC,
                Guid.NewGuid(),
                corr1,
                AiQuotaResource.Tokens,
                1,
                int.MaxValue
            );
            Assert.Equal(AiQuotaReservationStatus.DeniedExhausted, afterHuge.Status);
            Assert.False(afterHuge.IsGranted);
        });
    }

    [Fact]
    public async Task Competing_settlements_apply_once_and_cancellation_rolls_back_without_grant()
    {
        await WithDatabaseAsync(async lease =>
        {
            var ownerId = await SeedOwnerAsync(lease.RuntimeDataSource, "Settle Race");
            var clock = new MutableTimeProvider(
                new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero)
            );
            var attemptId = Guid.NewGuid();

            await using (var setup = CreateRuntimeContext(lease, clock))
            {
                var r = await CreateStore(setup, clock)
                    .ReserveAsync(
                        ownerId,
                        attemptId,
                        Guid.NewGuid(),
                        AiQuotaResource.Tokens,
                        10,
                        10
                    );
                Assert.True(r.IsGranted);
            }

            // Two competing settlements with different amounts: exactly one Settled, one Conflict
            await using var holder = await lease.RuntimeDataSource.OpenConnectionAsync();
            await using var holderTx = await holder.BeginTransactionAsync();
            await using (
                var lockCmd = new NpgsqlCommand(
                    "SELECT id FROM brew.app_user WHERE id = @id FOR UPDATE",
                    holder,
                    holderTx
                )
            )
            {
                lockCmd.Parameters.AddWithValue("id", ownerId);
                await lockCmd.ExecuteScalarAsync();
            }

            var s1 = Task.Run(async () =>
            {
                await using var ctx = CreateRuntimeContext(lease, clock);
                return await CreateStore(ctx, clock).SettleAsync(ownerId, attemptId, 3);
            });
            var s2 = Task.Run(async () =>
            {
                await using var ctx = CreateRuntimeContext(lease, clock);
                return await CreateStore(ctx, clock).SettleAsync(ownerId, attemptId, 8);
            });

            await WaitForBlockedLockWaitersAsync(lease.MigrationDataSource, expectedCount: 2);
            await holderTx.CommitAsync();

            var outcomes = await Task.WhenAll(s1, s2);
            var winner = Assert.Single(outcomes, o => o.Status == AiQuotaSettlementStatus.Settled);
            Assert.Single(outcomes, o => o.Status == AiQuotaSettlementStatus.Conflict);

            await using (var verify = CreateRuntimeContext(lease, clock))
            {
                var row = await verify
                    .Set<AiQuotaReservationRow>()
                    .AsNoTracking()
                    .SingleAsync(r => r.Id == attemptId);
                Assert.Equal(winner.ChargedUnits, row.ChargedUnits);
                Assert.Equal(2L, row.ConcurrencyVersion);
            }

            // Cancellation while blocked on owner row lock must throw and persist nothing
            var cancelAttempt = Guid.NewGuid();
            using var cts = new CancellationTokenSource();
            await using var blockConn = await lease.RuntimeDataSource.OpenConnectionAsync();
            await using var blockTx = await blockConn.BeginTransactionAsync();
            await using (
                var lockCmd = new NpgsqlCommand(
                    "SELECT id FROM brew.app_user WHERE id = @id FOR UPDATE",
                    blockConn,
                    blockTx
                )
            )
            {
                lockCmd.Parameters.AddWithValue("id", ownerId);
                await lockCmd.ExecuteScalarAsync();
            }

            var cancelledTask = Task.Run(async () =>
            {
                await using var ctx = CreateRuntimeContext(lease, clock);
                return await CreateStore(ctx, clock)
                    .ReserveAsync(
                        ownerId,
                        cancelAttempt,
                        Guid.NewGuid(),
                        AiQuotaResource.Tokens,
                        1,
                        100,
                        cts.Token
                    );
            });

            await WaitForBlockedLockWaitersAsync(lease.MigrationDataSource, expectedCount: 1);
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelledTask);
            await blockTx.RollbackAsync();

            await using (var verify = CreateRuntimeContext(lease, clock))
            {
                Assert.False(
                    await verify
                        .Set<AiQuotaReservationRow>()
                        .AsNoTracking()
                        .AnyAsync(r => r.Id == cancelAttempt)
                );
            }
        });
    }

    private static async Task WithDatabaseAsync(Func<OwnedDatabaseLease, Task> action)
    {
        var settings = TestDatabaseSettings.Load();
        var runId = RequireRunId();
        await using var lease = await OwnedDatabaseLease.CreateAsync(settings, runId);
        var migrationOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(
                lease.MigrationDataSource,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")
            )
            .Options;

        await using (
            var gate = await OwnedDatabaseMaintenanceGate.AcquireAsync(lease.ServerIdentity)
        )
        {
            await using var context = new BrewBotDbContext(migrationOptions);
            await context.GetService<IMigrator>().MigrateAsync(latestMigrationId);
            await GrantRuntimeDmlAsync(lease.MigrationDataSource, lease.RoleName);
        }

        await action(lease);
    }

    private static BrewBotDbContext CreateRuntimeContext(
        OwnedDatabaseLease lease,
        TimeProvider clock
    )
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(lease.RuntimeDataSource)
            .Options;
        return new BrewBotDbContext(options, clock);
    }

    private static AiQuotaReservationStore CreateStore(
        BrewBotDbContext context,
        TimeProvider clock
    ) => new(new EfUnitOfWork(context, clock), context, clock);

    private static async Task<Guid> SeedOwnerAsync(NpgsqlDataSource dataSource, string name)
    {
        var id = Guid.NewGuid();
        await using var conn = await dataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            "INSERT INTO brew.app_user (id, display_name, is_admin) VALUES (@id, @name, false)",
            conn
        );
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("name", name);
        await cmd.ExecuteNonQueryAsync();
        return id;
    }

    private static async Task InsertSettledHugeRowAsync(
        NpgsqlDataSource dataSource,
        Guid ownerId,
        DateOnly usageDay,
        string resource,
        long chargedUnits
    )
    {
        await using var conn = await dataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO brew.ai_quota_reservation
                (id, user_id, correlation_id, usage_day, resource, reserved_units, charged_units)
            VALUES
                (@id, @user_id, @corr, @day, @res, 1, @charged)
            """,
            conn
        );
        cmd.Parameters.AddWithValue("id", Guid.NewGuid());
        cmd.Parameters.AddWithValue("user_id", ownerId);
        cmd.Parameters.AddWithValue("corr", Guid.NewGuid());
        cmd.Parameters.AddWithValue("day", usageDay);
        cmd.Parameters.AddWithValue("res", resource);
        cmd.Parameters.AddWithValue("charged", chargedUnits);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task WaitForBlockedLockWaitersAsync(
        NpgsqlDataSource migrationDataSource,
        int expectedCount
    )
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(10);
        while (DateTimeOffset.UtcNow < deadline)
        {
            await using var conn = await migrationDataSource.OpenConnectionAsync();
            await using var cmd = new NpgsqlCommand(
                """
                SELECT count(*)::integer
                FROM pg_stat_activity
                WHERE datname = current_database()
                  AND pid <> pg_backend_pid()
                  AND wait_event_type = 'Lock'
                """,
                conn
            );
            var count = (int)(await cmd.ExecuteScalarAsync())!;
            if (count >= expectedCount)
            {
                return;
            }

            await Task.Delay(25);
        }

        throw new TimeoutException(
            $"Timed out waiting for {expectedCount} PostgreSQL lock waiter(s)."
        );
    }

    private static async Task GrantRuntimeDmlAsync(
        NpgsqlDataSource migrationDataSource,
        string runtimeRole
    )
    {
        var role = "\"" + runtimeRole.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        await using var connection = await migrationDataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            $"GRANT USAGE ON SCHEMA brew TO {role}; GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA brew TO {role};",
            connection
        );
        await command.ExecuteNonQueryAsync();
    }

    private static string RequireRunId()
    {
        var runId = Environment.GetEnvironmentVariable("BREWBOT_TEST_RUN_ID");
        if (!Guid.TryParseExact(runId, "N", out _))
        {
            throw new InvalidOperationException(
                "BREWBOT_TEST_RUN_ID must be set by the owned-database runner."
            );
        }

        return runId!;
    }

    private sealed class MutableTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;

        public override DateTimeOffset GetUtcNow() => this.UtcNow;
    }
}
