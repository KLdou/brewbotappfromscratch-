using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.TestSupport.Postgres;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BrewBotApp.Postgres.IntegrationTests.Schema;

public sealed class TelegramReceiptOutboxSchemaTests
{
    private const string initialMigrationId = "20261007192548_InitialFullSchema";
    private const string actualResultInputsMigrationId = "20261215090725_ActualResultInputs";
    private const string sessionReminderStepsMigrationId = "20261229113734_SessionReminderSteps";
    private const string telegramReplyOutboxMigrationId = "20261230194522_TelegramReplyOutbox";
    private const string aiQuotaReservationMigrationId = "20261231040645_AiQuotaReservation";
    private const string receiptJournalMigrationId = "20261231085617_InventoryReceiptJournal";
    private const string receiptOutboxLinkMigrationId = "20261231103857_TelegramReceiptOutboxLink";

    private const string validArgs =
        "{\"originalName\":\"Pilsner Malt\",\"amount\":\"2.500\",\"unit\":\"kg\",\"canonicalIngredientId\":null,\"ingredientKind\":\"Malt\",\"purchasedOn\":\"2026-12-31\"}";

    [Fact]
    public async Task Upgrade_from_sixth_preserves_rows_enforces_owner_and_uniqueness_and_guards_downgrade()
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
        var runtimeOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(lease.RuntimeDataSource)
            .Options;

        await MigrateWithGateAsync(lease, migrationOptions, receiptJournalMigrationId);
        Assert.False(
            await ColumnExistsAsync(
                lease.RuntimeDataSource,
                "telegram_reply_outbox",
                "receipt_journal_id"
            )
        );
        Assert.True(
            await UniqueConstraintExistsAsync(
                lease.RuntimeDataSource,
                "inventory_receipt_journal",
                "uq_inventory_receipt_journal_owner"
            )
        );

        var seed = await SeedSixthMigrationAsync(lease.RuntimeDataSource);

        await MigrateWithGateAsync(lease, migrationOptions, receiptOutboxLinkMigrationId);
        Assert.Equal(
            new[]
            {
                initialMigrationId,
                actualResultInputsMigrationId,
                sessionReminderStepsMigrationId,
                telegramReplyOutboxMigrationId,
                aiQuotaReservationMigrationId,
                receiptJournalMigrationId,
                receiptOutboxLinkMigrationId,
            },
            await ReadAppliedMigrationsAsync(lease.MigrationDataSource)
        );
        Assert.True(
            await UniqueConstraintExistsAsync(
                lease.RuntimeDataSource,
                "inventory_receipt_journal",
                "uq_inventory_receipt_journal_owner"
            )
        );

        // Pre-existing outbox row remains unlinked with NULL receipt_journal_id (no backfill).
        await using (var verify = new BrewBotDbContext(runtimeOptions))
        {
            var existingOutbox = await verify
                .Set<TelegramReplyOutboxRow>()
                .AsNoTracking()
                .SingleAsync(row => row.Id == seed.ExistingOutboxId);
            Assert.Null(existingOutbox.ReceiptJournalId);
            Assert.Equal("pre-existing unlinked", existingOutbox.PlainText);
        }

        // Second unlinked outbox row allowed (partial unique index ignores NULLs).
        var secondUnlinkedOutboxId = Guid.NewGuid();
        await InsertOutboxAsync(
            lease.RuntimeDataSource,
            secondUnlinkedOutboxId,
            seed.OwnerAId,
            seed.MessageA2Id,
            "second unlinked",
            null,
            seed.Now
        );

        // Cross-owner link rejected by composite FK fk_telegram_reply_outbox_user_id_receipt_journal_id.
        var crossOwner = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertOutboxAsync(
                lease.RuntimeDataSource,
                Guid.NewGuid(),
                seed.OwnerBId,
                seed.MessageB1Id,
                "cross owner",
                seed.JournalAId,
                seed.Now
            )
        );
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, crossOwner.SqlState);

        // Valid same-owner link succeeds.
        var linkedOutboxId = Guid.NewGuid();
        await InsertOutboxAsync(
            lease.RuntimeDataSource,
            linkedOutboxId,
            seed.OwnerAId,
            seed.MessageA3Id,
            "linked receipt",
            seed.JournalAId,
            seed.Now
        );

        // Duplicate non-null receipt_journal_id rejected.
        var duplicate = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertOutboxAsync(
                lease.RuntimeDataSource,
                Guid.NewGuid(),
                seed.OwnerAId,
                seed.MessageA4Id,
                "duplicate receipt link",
                seed.JournalAId,
                seed.Now
            )
        );
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicate.SqlState);

        // Downgrade guard rejects while linked rows exist.
        var downgradeBlocked = await Assert.ThrowsAsync<PostgresException>(() =>
            MigrateWithGateAsync(lease, migrationOptions, receiptJournalMigrationId)
        );
        Assert.Equal(PostgresErrorCodes.CheckViolation, downgradeBlocked.SqlState);
        Assert.Contains(receiptOutboxLinkMigrationId, downgradeBlocked.MessageText);

        // Clearing the link allows clean downgrade back to 6th migration while preserving owner constraint and rows.
        await ExecuteAsync(
            lease.RuntimeDataSource,
            "UPDATE brew.telegram_reply_outbox SET receipt_journal_id = NULL WHERE id = @id",
            ("id", linkedOutboxId)
        );
        await MigrateWithGateAsync(lease, migrationOptions, receiptJournalMigrationId);
        Assert.False(
            await ColumnExistsAsync(
                lease.RuntimeDataSource,
                "telegram_reply_outbox",
                "receipt_journal_id"
            )
        );
        Assert.True(
            await UniqueConstraintExistsAsync(
                lease.RuntimeDataSource,
                "inventory_receipt_journal",
                "uq_inventory_receipt_journal_owner"
            )
        );

        // Upgrade again cleanly succeeds.
        await MigrateWithGateAsync(lease, migrationOptions, receiptOutboxLinkMigrationId);
        Assert.True(
            await ColumnExistsAsync(
                lease.RuntimeDataSource,
                "telegram_reply_outbox",
                "receipt_journal_id"
            )
        );
    }

    private sealed record SeedData(
        Guid OwnerAId,
        Guid OwnerBId,
        Guid JournalAId,
        Guid ExistingOutboxId,
        Guid MessageA2Id,
        Guid MessageA3Id,
        Guid MessageA4Id,
        Guid MessageB1Id,
        DateTimeOffset Now
    );

    private static async Task<SeedData> SeedSixthMigrationAsync(NpgsqlDataSource dataSource)
    {
        var now = new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero);
        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        var identityA = Guid.NewGuid();
        var identityB = Guid.NewGuid();
        var convA = Guid.NewGuid();
        var convB = Guid.NewGuid();
        var msgA1 = Guid.NewGuid();
        var msgA2 = Guid.NewGuid();
        var msgA3 = Guid.NewGuid();
        var msgA4 = Guid.NewGuid();
        var msgB1 = Guid.NewGuid();
        var journalA = Guid.NewGuid();
        var existingOutbox = Guid.NewGuid();

        await ExecuteAsync(
            dataSource,
            """
            INSERT INTO brew.app_user (id, display_name, is_admin, created_at, updated_at, concurrency_version)
            VALUES (@a, 'Owner A', FALSE, @now, @now, 1),
                   (@b, 'Owner B', FALSE, @now, @now, 1);
            INSERT INTO brew.user_identity (id, user_id, provider, external_user_id, telegram_chat_id, created_at, updated_at, concurrency_version)
            VALUES (@ia, @a, 'Telegram', '1001', 1001, @now, @now, 1),
                   (@ib, @b, 'Telegram', '1002', 1002, @now, @now, 1);
            INSERT INTO brew.conversation (id, user_id, identity_id, created_at, updated_at, concurrency_version)
            VALUES (@ca, @a, @ia, @now, @now, 1),
                   (@cb, @b, @ib, @now, @now, 1);
            INSERT INTO brew.conversation_message (id, user_id, conversation_id, role, kind, text, created_at)
            VALUES (@ma1, @a, @ca, 'User', 'Text', 'm1', @now),
                   (@ma2, @a, @ca, 'User', 'Text', 'm2', @now),
                   (@ma3, @a, @ca, 'User', 'Text', 'm3', @now),
                   (@ma4, @a, @ca, 'User', 'Text', 'm4', @now),
                   (@mb1, @b, @cb, 'User', 'Text', 'b1', @now);
            INSERT INTO brew.inventory_receipt_journal (
                id, user_id, bot_key, chat_key, thread_key, primary_update_id, telegram_message_id, correlation_id,
                arguments_json, idempotency_key, execution_state, delivery_state, lease_until,
                receipt_result_json, command_error_json, delivery_failure_code, created_at, updated_at, concurrency_version
            )
            VALUES (
                @ja, @a, 'bot-a', '1001', NULL, 500, 600, @corr,
                CAST(@args AS jsonb), @key, 'Prepared', 'NotReady', NULL,
                NULL, NULL, NULL, @now, @now, 1
            );
            INSERT INTO brew.telegram_reply_outbox (
                id, user_id, message_id, plain_text, status, attempts, lease_token, lease_until,
                sent_telegram_message_id, created_at, updated_at, concurrency_version
            )
            VALUES (
                @oa, @a, @ma1, 'pre-existing unlinked', 'Pending', 0, NULL, NULL,
                NULL, @now, @now, 1
            );
            """,
            ("a", ownerA),
            ("b", ownerB),
            ("ia", identityA),
            ("ib", identityB),
            ("ca", convA),
            ("cb", convB),
            ("ma1", msgA1),
            ("ma2", msgA2),
            ("ma3", msgA3),
            ("ma4", msgA4),
            ("mb1", msgB1),
            ("ja", journalA),
            ("corr", Guid.NewGuid()),
            ("args", validArgs),
            ("key", $"schema-rcpt-{journalA:N}"),
            ("oa", existingOutbox),
            ("now", now)
        );

        return new SeedData(
            ownerA,
            ownerB,
            journalA,
            existingOutbox,
            msgA2,
            msgA3,
            msgA4,
            msgB1,
            now
        );
    }

    private static Task InsertOutboxAsync(
        NpgsqlDataSource dataSource,
        Guid id,
        Guid userId,
        Guid messageId,
        string plainText,
        Guid? receiptJournalId,
        DateTimeOffset now
    ) =>
        ExecuteAsync(
            dataSource,
            """
            INSERT INTO brew.telegram_reply_outbox (
                id, user_id, message_id, plain_text, status, attempts, lease_token, lease_until,
                sent_telegram_message_id, created_at, updated_at, concurrency_version, receipt_journal_id
            )
            VALUES (
                @id, @uid, @mid, @txt, 'Pending', 0, NULL, NULL,
                NULL, @now, @now, 1, @rjid
            )
            """,
            ("id", id),
            ("uid", userId),
            ("mid", messageId),
            ("txt", plainText),
            ("now", now),
            ("rjid", (object?)receiptJournalId ?? DBNull.Value)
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

    private static async Task<bool> ColumnExistsAsync(
        NpgsqlDataSource dataSource,
        string tableName,
        string columnName
    )
    {
        await using var conn = await dataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'brew' AND table_name = @t AND column_name = @c)",
            conn
        );
        cmd.Parameters.AddWithValue("t", tableName);
        cmd.Parameters.AddWithValue("c", columnName);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task<bool> UniqueConstraintExistsAsync(
        NpgsqlDataSource dataSource,
        string tableName,
        string constraintName
    )
    {
        await using var conn = await dataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT EXISTS (
                SELECT 1
                FROM pg_constraint AS con
                JOIN pg_class AS rel ON rel.oid = con.conrelid
                JOIN pg_namespace AS ns ON ns.oid = rel.relnamespace
                WHERE ns.nspname = 'brew'
                  AND rel.relname = @t
                  AND con.conname = @c
                  AND con.contype = 'u'
            )
            """,
            conn
        );
        cmd.Parameters.AddWithValue("t", tableName);
        cmd.Parameters.AddWithValue("c", constraintName);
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
