using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.TestSupport.Postgres;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BrewBotApp.Postgres.IntegrationTests.Schema;

public sealed class AiQuotaReservationSchemaTests
{
    private const string initialMigrationId = "20261007192548_InitialFullSchema";
    private const string actualResultInputsMigrationId = "20261215090725_ActualResultInputs";
    private const string sessionReminderStepsMigrationId = "20261229113734_SessionReminderSteps";
    private const string telegramReplyOutboxMigrationId = "20261230194522_TelegramReplyOutbox";
    private const string aiQuotaReservationMigrationId = "20261231040645_AiQuotaReservation";

    [Fact]
    public async Task Upgrade_enforces_defaults_checks_fk_uniqueness_concurrency_and_guarded_then_clean_downgrade()
    {
        var settings = TestDatabaseSettings.Load();
        var runId = RequireRunId();

        await using var lease = await OwnedDatabaseLease.CreateAsync(settings, runId);
        var migrationOptions = CreateMigrationOptions(lease);
        var runtimeOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(lease.RuntimeDataSource)
            .Options;

        await MigrateWithGateAsync(lease, migrationOptions, actualResultInputsMigrationId);
        Assert.False(await TableExistsAsync(lease.RuntimeDataSource, "ai_quota_reservation"));

        await MigrateWithGateAsync(lease, migrationOptions, telegramReplyOutboxMigrationId);
        var seed = await SeedFourthMigrationStateAsync(lease.RuntimeDataSource);

        await MigrateWithGateAsync(lease, migrationOptions, aiQuotaReservationMigrationId);
        Assert.Equal(
            new[]
            {
                initialMigrationId,
                actualResultInputsMigrationId,
                sessionReminderStepsMigrationId,
                telegramReplyOutboxMigrationId,
                aiQuotaReservationMigrationId,
            },
            await ReadAppliedMigrationsAsync(lease.MigrationDataSource)
        );

        // Existing fourth-migration rows preserved untouched
        await using (var verify = new BrewBotDbContext(runtimeOptions))
        {
            var outbox = await QueryHistoricalOutbox(verify)
                .AsNoTracking()
                .SingleAsync(row => row.Id == seed.OutboxId);
            Assert.Equal("Preserved reply", outbox.PlainText);
            Assert.Equal(seed.OwnerAId, outbox.UserId);
        }

        // Insert omitting defaulted columns to verify PostgreSQL defaults
        var idDefaulted = Guid.NewGuid();
        var correlation1 = Guid.NewGuid();
        var day1 = new DateOnly(2026, 12, 31);
        await using (var conn = await lease.RuntimeDataSource.OpenConnectionAsync())
        {
            await using var cmd = new NpgsqlCommand(
                """
                INSERT INTO brew.ai_quota_reservation (id, user_id, correlation_id, usage_day, resource, reserved_units)
                VALUES (@id, @user_id, @corr, @day, 'Tokens', 100)
                """,
                conn
            );
            cmd.Parameters.AddWithValue("id", idDefaulted);
            cmd.Parameters.AddWithValue("user_id", seed.OwnerAId);
            cmd.Parameters.AddWithValue("corr", correlation1);
            cmd.Parameters.AddWithValue("day", day1);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }

        await using (var verify = new BrewBotDbContext(runtimeOptions))
        {
            var row = await verify
                .Set<AiQuotaReservationRow>()
                .AsNoTracking()
                .SingleAsync(r => r.Id == idDefaulted);
            Assert.Equal(seed.OwnerAId, row.UserId);
            Assert.Equal(correlation1, row.CorrelationId);
            Assert.Equal(day1, row.UsageDay);
            Assert.Equal("Tokens", row.Resource);
            Assert.Equal(100, row.ReservedUnits);
            Assert.Null(row.ChargedUnits);
            Assert.Equal(1L, row.ConcurrencyVersion);
            Assert.True(row.UpdatedAt >= row.CreatedAt);
        }

        // Repeated correlation_id allowed on a distinct attempt id; overrun & zero & long.MaxValue allowed
        var idOverrun = Guid.NewGuid();
        var idZero = Guid.NewGuid();
        var idMax = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero);
        await InsertAsync(
            lease.RuntimeDataSource,
            idOverrun,
            seed.OwnerAId,
            correlation1,
            day1,
            "Tokens",
            5,
            12,
            t0,
            t0,
            1
        );
        await InsertAsync(
            lease.RuntimeDataSource,
            idZero,
            seed.OwnerAId,
            correlation1,
            day1,
            "AudioSeconds",
            5,
            0,
            t0,
            t0,
            1
        );
        await InsertAsync(
            lease.RuntimeDataSource,
            idMax,
            seed.OwnerAId,
            correlation1,
            day1,
            "Tokens",
            1,
            long.MaxValue,
            t0,
            t0,
            1
        );

        // Duplicate attempt id fails with unique_violation
        var dup = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertAsync(
                lease.RuntimeDataSource,
                idDefaulted,
                seed.OwnerBId,
                Guid.NewGuid(),
                day1,
                "AudioSeconds",
                1,
                null,
                t0,
                t0,
                1
            )
        );
        Assert.Equal(PostgresErrorCodes.UniqueViolation, dup.SqlState);
        Assert.Equal("pk_ai_quota_reservation", dup.ConstraintName);

        // FK RESTRICT: unknown owner fails; deleting owner with rows fails
        var missingOwner = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertAsync(
                lease.RuntimeDataSource,
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                day1,
                "Tokens",
                1,
                null,
                t0,
                t0,
                1
            )
        );
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, missingOwner.SqlState);
        Assert.Equal("fk_ai_quota_reservation_user_id", missingOwner.ConstraintName);

        await using (var conn = await lease.RuntimeDataSource.OpenConnectionAsync())
        {
            await using var deleteCmd = new NpgsqlCommand(
                "DELETE FROM brew.app_user WHERE id = @id",
                conn
            );
            deleteCmd.Parameters.AddWithValue("id", seed.OwnerAId);
            var fkDelete = await Assert.ThrowsAsync<PostgresException>(() =>
                deleteCmd.ExecuteNonQueryAsync()
            );
            Assert.Equal(PostgresErrorCodes.RestrictViolation, fkDelete.SqlState);
        }

        // All CHECK constraints enforced
        var invalidCases = new (
            Guid Id,
            Guid UserId,
            Guid CorrelationId,
            string Resource,
            int Reserved,
            long? Charged,
            DateTimeOffset CreatedAt,
            DateTimeOffset UpdatedAt,
            long Version,
            string ExpectedConstraint
        )[]
        {
            (
                Guid.Empty,
                seed.OwnerAId,
                correlation1,
                "Tokens",
                1,
                null,
                t0,
                t0,
                1,
                "ck_ai_quota_reservation_value_id"
            ),
            (
                Guid.NewGuid(),
                Guid.Empty,
                correlation1,
                "Tokens",
                1,
                null,
                t0,
                t0,
                1,
                "ck_ai_quota_reservation_value_user_id"
            ),
            (
                Guid.NewGuid(),
                seed.OwnerAId,
                Guid.Empty,
                "Tokens",
                1,
                null,
                t0,
                t0,
                1,
                "ck_ai_quota_reservation_value_correlation_id"
            ),
            (
                Guid.NewGuid(),
                seed.OwnerAId,
                correlation1,
                "Dollars",
                1,
                null,
                t0,
                t0,
                1,
                "ck_ai_quota_reservation_value_resource"
            ),
            (
                Guid.NewGuid(),
                seed.OwnerAId,
                correlation1,
                "Tokens",
                0,
                null,
                t0,
                t0,
                1,
                "ck_ai_quota_reservation_value_reserved_units"
            ),
            (
                Guid.NewGuid(),
                seed.OwnerAId,
                correlation1,
                "Tokens",
                -1,
                null,
                t0,
                t0,
                1,
                "ck_ai_quota_reservation_value_reserved_units"
            ),
            (
                Guid.NewGuid(),
                seed.OwnerAId,
                correlation1,
                "Tokens",
                1,
                -1,
                t0,
                t0,
                1,
                "ck_ai_quota_reservation_value_charged_units"
            ),
            (
                Guid.NewGuid(),
                seed.OwnerAId,
                correlation1,
                "Tokens",
                1,
                null,
                t0,
                t0.AddSeconds(-1),
                1,
                "ck_ai_quota_reservation_timestamps"
            ),
            (
                Guid.NewGuid(),
                seed.OwnerAId,
                correlation1,
                "Tokens",
                1,
                null,
                t0,
                t0,
                0,
                "ck_ai_quota_reservation_value_concurrency_version"
            ),
        };

        foreach (var bad in invalidCases)
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() =>
                InsertAsync(
                    lease.RuntimeDataSource,
                    bad.Id,
                    bad.UserId,
                    bad.CorrelationId,
                    day1,
                    bad.Resource,
                    bad.Reserved,
                    bad.Charged,
                    bad.CreatedAt,
                    bad.UpdatedAt,
                    bad.Version
                )
            );
            Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);
            Assert.Equal(bad.ExpectedConstraint, ex.ConstraintName);
        }

        // EF optimistic concurrency token conflict
        await using (var ctx1 = new BrewBotDbContext(runtimeOptions))
        await using (var ctx2 = new BrewBotDbContext(runtimeOptions))
        {
            var r1 = await ctx1.Set<AiQuotaReservationRow>().SingleAsync(r => r.Id == idDefaulted);
            var r2 = await ctx2.Set<AiQuotaReservationRow>().SingleAsync(r => r.Id == idDefaulted);
            r1.ChargedUnits = 50;
            await ctx1.SaveChangesAsync();
            Assert.Equal(2L, r1.ConcurrencyVersion);

            r2.ChargedUnits = 60;
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => ctx2.SaveChangesAsync());
        }

        // Guarded Down() rejects non-empty table with check_violation
        var guardEx = await Assert.ThrowsAsync<PostgresException>(() =>
            MigrateWithGateAsync(lease, migrationOptions, telegramReplyOutboxMigrationId)
        );
        Assert.Equal(PostgresErrorCodes.CheckViolation, guardEx.SqlState);
        Assert.Contains("20261231040645_AiQuotaReservation", guardEx.MessageText);
        Assert.True(await TableExistsAsync(lease.RuntimeDataSource, "ai_quota_reservation"));

        // Clear table -> Down() succeeds cleanly and preserves fourth-migration rows
        await using (var conn = await lease.RuntimeDataSource.OpenConnectionAsync())
        {
            await using var clear = new NpgsqlCommand(
                "DELETE FROM brew.ai_quota_reservation",
                conn
            );
            await clear.ExecuteNonQueryAsync();
        }

        await MigrateWithGateAsync(lease, migrationOptions, telegramReplyOutboxMigrationId);
        Assert.False(await TableExistsAsync(lease.RuntimeDataSource, "ai_quota_reservation"));
        Assert.Equal(
            new[]
            {
                initialMigrationId,
                actualResultInputsMigrationId,
                sessionReminderStepsMigrationId,
                telegramReplyOutboxMigrationId,
            },
            await ReadAppliedMigrationsAsync(lease.MigrationDataSource)
        );

        await using (var verify = new BrewBotDbContext(runtimeOptions))
        {
            var outbox = await QueryHistoricalOutbox(verify)
                .AsNoTracking()
                .SingleAsync(row => row.Id == seed.OutboxId);
            Assert.Equal("Preserved reply", outbox.PlainText);
        }
    }

    private static async Task<SeedState> SeedFourthMigrationStateAsync(NpgsqlDataSource dataSource)
    {
        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        var identityA = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        var outboxId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 30, 19, 0, 0, TimeSpan.Zero);

        await using var conn = await dataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO brew.app_user (id, display_name, is_admin, created_at, updated_at, concurrency_version)
            VALUES (@a, 'Quota Owner A', false, @now, @now, 1), (@b, 'Quota Owner B', false, @now, @now, 1);
            INSERT INTO brew.user_identity (id, user_id, provider, external_user_id, telegram_chat_id, created_at, updated_at, concurrency_version)
            VALUES (@id_a, @a, 'Telegram', 'quota-ext-a', 2001, @now, @now, 1);
            INSERT INTO brew.conversation (id, user_id, identity_id, created_at, updated_at, concurrency_version)
            VALUES (@conv, @a, @id_a, @now, @now, 1);
            INSERT INTO brew.conversation_message (id, user_id, conversation_id, role, kind, text, created_at)
            VALUES (@msg, @a, @conv, 'User', 'Text', 'Hello', @now);
            INSERT INTO brew.telegram_reply_outbox (id, user_id, message_id, plain_text, status)
            VALUES (@outbox, @a, @msg, 'Preserved reply', 'Pending');
            """,
            conn
        );
        cmd.Parameters.AddWithValue("a", ownerA);
        cmd.Parameters.AddWithValue("b", ownerB);
        cmd.Parameters.AddWithValue("id_a", identityA);
        cmd.Parameters.AddWithValue("conv", conversationId);
        cmd.Parameters.AddWithValue("msg", messageId);
        cmd.Parameters.AddWithValue("outbox", outboxId);
        cmd.Parameters.AddWithValue("now", now);
        await cmd.ExecuteNonQueryAsync();
        return new SeedState(ownerA, ownerB, outboxId);
    }

    private static async Task<bool> TableExistsAsync(NpgsqlDataSource dataSource, string tableName)
    {
        await using var conn = await dataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT EXISTS (
                SELECT 1
                FROM information_schema.tables
                WHERE table_schema = 'brew' AND table_name = @name
            )
            """,
            conn
        );
        cmd.Parameters.AddWithValue("name", tableName);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task InsertAsync(
        NpgsqlDataSource dataSource,
        Guid id,
        Guid userId,
        Guid correlationId,
        DateOnly usageDay,
        string resource,
        int reservedUnits,
        long? chargedUnits,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        long concurrencyVersion
    )
    {
        await using var conn = await dataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO brew.ai_quota_reservation
                (id, user_id, correlation_id, usage_day, resource, reserved_units, charged_units, created_at, updated_at, concurrency_version)
            VALUES
                (@id, @user_id, @corr, @day, @res, @reserved, @charged, @created_at, @updated_at, @version)
            """,
            conn
        );
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("user_id", userId);
        cmd.Parameters.AddWithValue("corr", correlationId);
        cmd.Parameters.AddWithValue("day", usageDay);
        cmd.Parameters.AddWithValue("res", resource);
        cmd.Parameters.AddWithValue("reserved", reservedUnits);
        cmd.Parameters.AddWithValue("charged", (object?)chargedUnits ?? DBNull.Value);
        cmd.Parameters.AddWithValue("created_at", createdAt);
        cmd.Parameters.AddWithValue("updated_at", updatedAt);
        cmd.Parameters.AddWithValue("version", concurrencyVersion);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task MigrateWithGateAsync(
        OwnedDatabaseLease lease,
        DbContextOptions<BrewBotDbContext> migrationOptions,
        string targetMigration
    )
    {
        await using var gate = await OwnedDatabaseMaintenanceGate.AcquireAsync(
            lease.ServerIdentity
        );
        await using var context = new BrewBotDbContext(migrationOptions);
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync(targetMigration);
        await GrantRuntimeDmlAsync(lease.MigrationDataSource, lease.RoleName);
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

    private static async Task<string[]> ReadAppliedMigrationsAsync(
        NpgsqlDataSource migrationDataSource
    )
    {
        await using var connection = await migrationDataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            "SELECT \"MigrationId\" FROM public.\"__EFMigrationsHistory\" ORDER BY \"MigrationId\" ASC",
            connection
        );
        var ids = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            ids.Add(reader.GetString(0));
        }

        return ids.ToArray();
    }

    private static DbContextOptions<BrewBotDbContext> CreateMigrationOptions(
        OwnedDatabaseLease lease
    ) =>
        new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(
                lease.MigrationDataSource,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")
            )
            .Options;

    private static IQueryable<TelegramReplyOutboxRow> QueryHistoricalOutbox(
        BrewBotDbContext context
    ) =>
        context
            .Set<TelegramReplyOutboxRow>()
            .FromSqlRaw(
                """
                SELECT
                    id,
                    user_id,
                    message_id,
                    plain_text,
                    status,
                    attempts,
                    lease_token,
                    lease_until,
                    sent_telegram_message_id,
                    created_at,
                    updated_at,
                    concurrency_version,
                    NULL::uuid AS receipt_journal_id
                FROM brew.telegram_reply_outbox
                """
            );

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

    private sealed record SeedState(Guid OwnerAId, Guid OwnerBId, Guid OutboxId);
}
