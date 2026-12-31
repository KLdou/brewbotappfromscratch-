using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.TestSupport.Postgres;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BrewBotApp.Postgres.IntegrationTests.Schema;

public sealed class InventoryReceiptJournalSchemaTests
{
    private const string initialMigrationId = "20261007192548_InitialFullSchema";
    private const string actualResultInputsMigrationId = "20261215090725_ActualResultInputs";
    private const string sessionReminderStepsMigrationId = "20261229113734_SessionReminderSteps";
    private const string telegramReplyOutboxMigrationId = "20261230194522_TelegramReplyOutbox";
    private const string aiQuotaReservationMigrationId = "20261231040645_AiQuotaReservation";
    private const string receiptJournalMigrationId = "20261231085617_InventoryReceiptJournal";

    private const string validArgs =
        "{\"originalName\":\"Pilsner Malt\",\"amount\":\"2.500\",\"unit\":\"kg\",\"canonicalIngredientId\":null,\"ingredientKind\":\"Malt\",\"purchasedOn\":\"2026-12-31\"}";

    private const string validReceipt =
        "{\"operationId\":\"aaaaaaaa-1111-2222-3333-444444444444\",\"inventoryItemId\":\"bbbbbbbb-1111-2222-3333-444444444444\",\"inventoryTransactionId\":\"cccccccc-1111-2222-3333-444444444444\",\"receivedAmount\":\"2.500\",\"unit\":\"kg\",\"committedAt\":\"2026-12-31T10:00:00.0000000+00:00\",\"wasReplayed\":false}";

    private const string validError = "{\"kind\":\"Conflict\",\"field\":\"amount\"}";

    [Fact]
    public async Task Upgrade_enforces_constraints_same_bot_fk_uniqueness_unknown_traps_and_guarded_downgrade()
    {
        var settings = TestDatabaseSettings.Load();
        var runId = RequireRunId();

        await using var lease = await OwnedDatabaseLease.CreateAsync(settings, runId);
        var migrationOptions = CreateMigrationOptions(lease);
        var runtimeOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(lease.RuntimeDataSource)
            .Options;

        await MigrateWithGateAsync(lease, migrationOptions, aiQuotaReservationMigrationId);
        Assert.False(await TableExistsAsync(lease.RuntimeDataSource, "inventory_receipt_journal"));
        Assert.False(
            await TableExistsAsync(lease.RuntimeDataSource, "inventory_receipt_journal_update")
        );

        var seed = await SeedFifthMigrationStateAsync(lease.RuntimeDataSource);

        await MigrateWithGateAsync(lease, migrationOptions, receiptJournalMigrationId);
        Assert.Equal(
            new[]
            {
                initialMigrationId,
                actualResultInputsMigrationId,
                sessionReminderStepsMigrationId,
                telegramReplyOutboxMigrationId,
                aiQuotaReservationMigrationId,
                receiptJournalMigrationId,
            },
            await ReadAppliedMigrationsAsync(lease.MigrationDataSource)
        );

        // Existing fifth-migration row preserved untouched
        await using (var verify = new BrewBotDbContext(runtimeOptions))
        {
            var quota = await verify
                .Set<AiQuotaReservationRow>()
                .AsNoTracking()
                .SingleAsync(row => row.Id == seed.QuotaId);
            Assert.Equal(seed.OwnerAId, quota.UserId);
            Assert.Equal(100, quota.ReservedUnits);
        }

        var t0 = new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero);
        var tLease = t0.AddMinutes(2);
        var entryId = Guid.NewGuid();
        await InsertJournalAsync(
            lease.RuntimeDataSource,
            entryId,
            seed.OwnerAId,
            "bot-a",
            "chat-1",
            "thread-1",
            100,
            200,
            Guid.NewGuid(),
            validArgs,
            "key-1",
            "Prepared",
            "NotReady",
            null,
            null,
            null,
            null,
            t0,
            t0,
            1
        );
        await InsertUpdateAsync(lease.RuntimeDataSource, "bot-a", 100, entryId, t0);
        await InsertUpdateAsync(lease.RuntimeDataSource, "bot-a", 101, entryId, t0);

        // Cross-bot alias rejected by composite FK fk_inventory_receipt_journal_update_journal
        var crossBot = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertUpdateAsync(lease.RuntimeDataSource, "bot-b", 102, entryId, t0)
        );
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, crossBot.SqlState);

        // Duplicate update PK rejected
        var dupUpdate = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertUpdateAsync(lease.RuntimeDataSource, "bot-a", 100, entryId, t0)
        );
        Assert.Equal(PostgresErrorCodes.UniqueViolation, dupUpdate.SqlState);

        // Duplicate bot+chat+message (even with different thread_key) rejected
        var dupMsg = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertJournalAsync(
                lease.RuntimeDataSource,
                Guid.NewGuid(),
                seed.OwnerAId,
                "bot-a",
                "chat-1",
                "thread-other",
                105,
                200,
                Guid.NewGuid(),
                validArgs,
                "key-2",
                "Prepared",
                "NotReady",
                null,
                null,
                null,
                null,
                t0,
                t0,
                1
            )
        );
        Assert.Equal(PostgresErrorCodes.UniqueViolation, dupMsg.SqlState);

        // Global idempotency key collision across different owner/bot rejected
        var dupKey = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertJournalAsync(
                lease.RuntimeDataSource,
                Guid.NewGuid(),
                seed.OwnerBId,
                "bot-b",
                "chat-9",
                null,
                1,
                1,
                Guid.NewGuid(),
                validArgs,
                "key-1",
                "Prepared",
                "NotReady",
                null,
                null,
                null,
                null,
                t0,
                t0,
                1
            )
        );
        Assert.Equal(PostgresErrorCodes.UniqueViolation, dupKey.SqlState);

        // Owner delete RESTRICT
        var fkOwnerDelete = await Assert.ThrowsAsync<PostgresException>(() =>
            ExecuteAsync(
                lease.RuntimeDataSource,
                "DELETE FROM brew.app_user WHERE id = @id",
                ("id", seed.OwnerAId)
            )
        );
        Assert.Equal(PostgresErrorCodes.RestrictViolation, fkOwnerDelete.SqlState);

        // Invalid payload JSONB (including UNKNOWN traps: missing keys, empty object, non-object, extra key, zero uuid)
        var badArgsPayloads = new[]
        {
            "{}",
            "[]",
            "\"text\"",
            "{\"originalName\":\"Malt\",\"amount\":\"1\",\"unit\":\"kg\",\"canonicalIngredientId\":null,\"ingredientKind\":null}",
            "{\"originalName\":\"Malt\",\"amount\":\"1\",\"unit\":\"kg\",\"canonicalIngredientId\":null,\"ingredientKind\":null,\"purchasedOn\":null,\"extra\":1}",
            "{\"originalName\":\" \",\"amount\":\"1\",\"unit\":\"kg\",\"canonicalIngredientId\":null,\"ingredientKind\":null,\"purchasedOn\":null}",
            "{\"originalName\":\"Malt\",\"amount\":\"1e2\",\"unit\":\"kg\",\"canonicalIngredientId\":null,\"ingredientKind\":null,\"purchasedOn\":null}",
            "{\"originalName\":\"Malt\",\"amount\":\"1\",\"unit\":\"kg\",\"canonicalIngredientId\":\"00000000-0000-0000-0000-000000000000\",\"ingredientKind\":null,\"purchasedOn\":null}",
            "{\"originalName\":\"Malt\",\"amount\":\"1\",\"unit\":\"kg\",\"canonicalIngredientId\":null,\"ingredientKind\":\"\",\"purchasedOn\":null}",
            "{\"originalName\":\"Malt\",\"amount\":\"1\",\"unit\":\"kg\",\"canonicalIngredientId\":null,\"ingredientKind\":null,\"purchasedOn\":\"bad-date\"}",
        };
        foreach (var bad in badArgsPayloads)
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() =>
                InsertJournalAsync(
                    lease.RuntimeDataSource,
                    Guid.NewGuid(),
                    seed.OwnerAId,
                    "bot-x",
                    "chat-x",
                    null,
                    1,
                    1,
                    Guid.NewGuid(),
                    bad,
                    $"bad-arg-{Guid.NewGuid():N}",
                    "Prepared",
                    "NotReady",
                    null,
                    null,
                    null,
                    null,
                    t0,
                    t0,
                    1
                )
            );
            Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);
        }

        // Invalid state matrix cases (lease, receipt, error, failure code, version)
        await AssertCheckViolation(() =>
            InsertJournalAsync(
                lease.RuntimeDataSource,
                Guid.NewGuid(),
                seed.OwnerAId,
                "bot-s",
                "chat-1",
                null,
                1,
                1,
                Guid.NewGuid(),
                validArgs,
                $"k-{Guid.NewGuid():N}",
                "Prepared",
                "NotReady",
                tLease,
                null,
                null,
                null,
                t0,
                t0,
                1
            )
        );
        await AssertCheckViolation(() =>
            InsertJournalAsync(
                lease.RuntimeDataSource,
                Guid.NewGuid(),
                seed.OwnerAId,
                "bot-s",
                "chat-1",
                null,
                1,
                1,
                Guid.NewGuid(),
                validArgs,
                $"k-{Guid.NewGuid():N}",
                "Executing",
                "NotReady",
                t0,
                null,
                null,
                null,
                t0,
                t0,
                2
            )
        );
        await AssertCheckViolation(() =>
            InsertJournalAsync(
                lease.RuntimeDataSource,
                Guid.NewGuid(),
                seed.OwnerAId,
                "bot-s",
                "chat-1",
                null,
                1,
                1,
                Guid.NewGuid(),
                validArgs,
                $"k-{Guid.NewGuid():N}",
                "Succeeded",
                "Pending",
                null,
                null,
                null,
                null,
                t0,
                t0,
                2
            )
        );
        await AssertCheckViolation(() =>
            InsertJournalAsync(
                lease.RuntimeDataSource,
                Guid.NewGuid(),
                seed.OwnerAId,
                "bot-s",
                "chat-1",
                null,
                1,
                1,
                Guid.NewGuid(),
                validArgs,
                $"k-{Guid.NewGuid():N}",
                "Succeeded",
                "Failed",
                null,
                validReceipt,
                null,
                "arbitrary_secret_error",
                t0,
                t0,
                2
            )
        );
        await AssertCheckViolation(() =>
            InsertJournalAsync(
                lease.RuntimeDataSource,
                Guid.NewGuid(),
                seed.OwnerAId,
                "bot-s",
                "chat-1",
                null,
                1,
                1,
                Guid.NewGuid(),
                validArgs,
                $"k-{Guid.NewGuid():N}",
                "Failed",
                "NotReady",
                null,
                null,
                "{\"kind\":\"Unknown\",\"field\":null}",
                null,
                t0,
                t0,
                2
            )
        );
        await AssertCheckViolation(() =>
            InsertJournalAsync(
                lease.RuntimeDataSource,
                Guid.NewGuid(),
                seed.OwnerAId,
                "bot-s",
                "chat-1",
                null,
                1,
                1,
                Guid.NewGuid(),
                validArgs,
                $"k-{Guid.NewGuid():N}",
                "Failed",
                "NotReady",
                null,
                null,
                validError,
                null,
                t0,
                t0,
                0
            )
        );

        // Valid states succeed (Executing, Failed, Succeeded/Failed with safe code)
        await InsertJournalAsync(
            lease.RuntimeDataSource,
            Guid.NewGuid(),
            seed.OwnerAId,
            "bot-v",
            "chat-1",
            null,
            1,
            1,
            Guid.NewGuid(),
            validArgs,
            $"ok-exec-{Guid.NewGuid():N}",
            "Executing",
            "NotReady",
            tLease,
            null,
            null,
            null,
            t0,
            t0,
            2
        );
        await InsertJournalAsync(
            lease.RuntimeDataSource,
            Guid.NewGuid(),
            seed.OwnerAId,
            "bot-v",
            "chat-2",
            null,
            2,
            2,
            Guid.NewGuid(),
            validArgs,
            $"ok-fail-{Guid.NewGuid():N}",
            "Failed",
            "NotReady",
            null,
            null,
            validError,
            null,
            t0,
            t0,
            3
        );
        await InsertJournalAsync(
            lease.RuntimeDataSource,
            Guid.NewGuid(),
            seed.OwnerAId,
            "bot-v",
            "chat-3",
            null,
            3,
            3,
            Guid.NewGuid(),
            validArgs,
            $"ok-dfail-{Guid.NewGuid():N}",
            "Succeeded",
            "Failed",
            null,
            validReceipt,
            null,
            "delivery_exception",
            t0,
            t0,
            4
        );

        // Guarded downgrade fails while populated
        var blockedDown = await Assert.ThrowsAsync<PostgresException>(() =>
            MigrateWithGateAsync(lease, migrationOptions, aiQuotaReservationMigrationId)
        );
        Assert.Equal(PostgresErrorCodes.CheckViolation, blockedDown.SqlState);
        Assert.Contains(
            receiptJournalMigrationId,
            blockedDown.MessageText,
            StringComparison.Ordinal
        );

        // Clear only alias table -> still blocked because journal table is populated
        await ExecuteAsync(
            lease.RuntimeDataSource,
            "DELETE FROM brew.inventory_receipt_journal_update"
        );
        var blockedDownParentOnly = await Assert.ThrowsAsync<PostgresException>(() =>
            MigrateWithGateAsync(lease, migrationOptions, aiQuotaReservationMigrationId)
        );
        Assert.Equal(PostgresErrorCodes.CheckViolation, blockedDownParentOnly.SqlState);

        // Clean downgrade succeeds when both tables are empty
        await ExecuteAsync(lease.RuntimeDataSource, "DELETE FROM brew.inventory_receipt_journal");
        await MigrateWithGateAsync(lease, migrationOptions, aiQuotaReservationMigrationId);
        Assert.False(await TableExistsAsync(lease.RuntimeDataSource, "inventory_receipt_journal"));
        Assert.False(
            await TableExistsAsync(lease.RuntimeDataSource, "inventory_receipt_journal_update")
        );
    }

    private static async Task AssertCheckViolation(Func<Task> action)
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(action);
        Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);
    }

    private sealed record FifthMigrationSeed(Guid OwnerAId, Guid OwnerBId, Guid QuotaId);

    private static async Task<FifthMigrationSeed> SeedFifthMigrationStateAsync(
        NpgsqlDataSource dataSource
    )
    {
        var ownerAId = Guid.NewGuid();
        var ownerBId = Guid.NewGuid();
        var quotaId = Guid.NewGuid();
        await using var conn = await dataSource.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await using (
            var cmd = new NpgsqlCommand(
                """
                INSERT INTO brew.app_user (id, display_name, is_admin)
                VALUES (@a, 'Owner A', false), (@b, 'Owner B', false);
                INSERT INTO brew.ai_quota_reservation (id, user_id, correlation_id, usage_day, resource, reserved_units)
                VALUES (@q, @a, @c, DATE '2026-12-31', 'Tokens', 100);
                """,
                conn,
                tx
            )
        )
        {
            cmd.Parameters.AddWithValue("a", ownerAId);
            cmd.Parameters.AddWithValue("b", ownerBId);
            cmd.Parameters.AddWithValue("q", quotaId);
            cmd.Parameters.AddWithValue("c", Guid.NewGuid());
            await cmd.ExecuteNonQueryAsync();
        }
        await tx.CommitAsync();
        return new FifthMigrationSeed(ownerAId, ownerBId, quotaId);
    }

    private static Task InsertJournalAsync(
        NpgsqlDataSource dataSource,
        Guid id,
        Guid userId,
        string botKey,
        string chatKey,
        string? threadKey,
        long primaryUpdateId,
        long messageId,
        Guid correlationId,
        string argumentsJson,
        string idempotencyKey,
        string executionState,
        string deliveryState,
        DateTimeOffset? leaseUntil,
        string? receiptResultJson,
        string? commandErrorJson,
        string? deliveryFailureCode,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        long version
    ) =>
        ExecuteAsync(
            dataSource,
            """
            INSERT INTO brew.inventory_receipt_journal (
                id, user_id, bot_key, chat_key, thread_key, primary_update_id, telegram_message_id,
                correlation_id, arguments_json, idempotency_key, execution_state, delivery_state,
                lease_until, receipt_result_json, command_error_json, delivery_failure_code,
                created_at, updated_at, concurrency_version
            )
            VALUES (
                @id, @user_id, @bot_key, @chat_key, @thread_key, @primary_update_id, @message_id,
                @correlation_id, CAST(@arguments_json AS jsonb), @idempotency_key, @execution_state, @delivery_state,
                @lease_until, CAST(@receipt_result_json AS jsonb), CAST(@command_error_json AS jsonb), @delivery_failure_code,
                @created_at, @updated_at, @version
            )
            """,
            ("id", id),
            ("user_id", userId),
            ("bot_key", botKey),
            ("chat_key", chatKey),
            ("thread_key", (object?)threadKey ?? DBNull.Value),
            ("primary_update_id", primaryUpdateId),
            ("message_id", messageId),
            ("correlation_id", correlationId),
            ("arguments_json", argumentsJson),
            ("idempotency_key", idempotencyKey),
            ("execution_state", executionState),
            ("delivery_state", deliveryState),
            ("lease_until", (object?)leaseUntil ?? DBNull.Value),
            ("receipt_result_json", (object?)receiptResultJson ?? DBNull.Value),
            ("command_error_json", (object?)commandErrorJson ?? DBNull.Value),
            ("delivery_failure_code", (object?)deliveryFailureCode ?? DBNull.Value),
            ("created_at", createdAt),
            ("updated_at", updatedAt),
            ("version", version)
        );

    private static Task InsertUpdateAsync(
        NpgsqlDataSource dataSource,
        string botKey,
        long updateId,
        Guid journalId,
        DateTimeOffset createdAt
    ) =>
        ExecuteAsync(
            dataSource,
            """
            INSERT INTO brew.inventory_receipt_journal_update (bot_key, update_id, journal_id, created_at)
            VALUES (@bot_key, @update_id, @journal_id, @created_at)
            """,
            ("bot_key", botKey),
            ("update_id", updateId),
            ("journal_id", journalId),
            ("created_at", createdAt)
        );

    private static async Task ExecuteAsync(
        NpgsqlDataSource dataSource,
        string sql,
        params (string Name, object Value)[] parameters
    )
    {
        await using var conn = await dataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        foreach (var (name, value) in parameters)
        {
            cmd.Parameters.AddWithValue(name, value);
        }

        await cmd.ExecuteNonQueryAsync();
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

    private static async Task MigrateWithGateAsync(
        OwnedDatabaseLease lease,
        DbContextOptions<BrewBotDbContext> options,
        string targetMigrationId
    )
    {
        await using var gate = await OwnedDatabaseMaintenanceGate.AcquireAsync(
            lease.ServerIdentity
        );
        await using (var context = new BrewBotDbContext(options))
        {
            await context.GetService<IMigrator>().MigrateAsync(targetMigrationId);
        }

        var quotedRole =
            "\"" + lease.RoleName.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        await using var conn = await lease.MigrationDataSource.OpenConnectionAsync();
        await using var grant = new NpgsqlCommand(
            $"GRANT USAGE ON SCHEMA brew TO {quotedRole}; GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA brew TO {quotedRole};",
            conn
        );
        await grant.ExecuteNonQueryAsync();
    }

    private static async Task<bool> TableExistsAsync(NpgsqlDataSource dataSource, string tableName)
    {
        await using var conn = await dataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema = 'brew' AND table_name = @t)",
            conn
        );
        cmd.Parameters.AddWithValue("t", tableName);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task<string[]> ReadAppliedMigrationsAsync(NpgsqlDataSource dataSource)
    {
        await using var conn = await dataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT \"MigrationId\" FROM public.\"__EFMigrationsHistory\" ORDER BY \"MigrationId\" ASC",
            conn
        );
        var ids = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            ids.Add(reader.GetString(0));
        }

        return ids.ToArray();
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
}
