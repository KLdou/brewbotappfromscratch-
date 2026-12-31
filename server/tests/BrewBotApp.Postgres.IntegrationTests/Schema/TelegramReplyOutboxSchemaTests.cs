using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.TestSupport.Postgres;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BrewBotApp.Postgres.IntegrationTests.Schema;

public sealed class TelegramReplyOutboxSchemaTests
{
    private const string initialMigrationId = "20261007192548_InitialFullSchema";
    private const string actualResultInputsMigrationId = "20261215090725_ActualResultInputs";
    private const string sessionReminderStepsMigrationId = "20261229113734_SessionReminderSteps";
    private const string telegramReplyOutboxMigrationId = "20261230194522_TelegramReplyOutbox";

    [Fact]
    public async Task Upgrade_enforces_fks_uniqueness_checks_concurrency_and_guarded_then_clean_downgrade()
    {
        var settings = TestDatabaseSettings.Load();
        var runId = RequireRunId();

        await using var lease = await OwnedDatabaseLease.CreateAsync(settings, runId);
        var migrationOptions = CreateMigrationOptions(lease);
        var runtimeOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(lease.RuntimeDataSource)
            .Options;

        await MigrateWithGateAsync(lease, migrationOptions, sessionReminderStepsMigrationId);
        var seed = await SeedThirdMigrationMessagesAsync(lease.RuntimeDataSource);

        await MigrateWithGateAsync(lease, migrationOptions, telegramReplyOutboxMigrationId);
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

        // Existing message preserved after upgrade
        await using (var verify = new BrewBotDbContext(runtimeOptions))
        {
            var existing = await verify
                .Set<ConversationMessageRow>()
                .AsNoTracking()
                .SingleAsync(row => row.Id == seed.MsgA1Id);
            Assert.Equal("Original message A1", existing.Text);
            Assert.Equal(seed.OwnerAId, existing.UserId);
        }

        var t0 = new DateTimeOffset(2026, 12, 30, 19, 0, 0, TimeSpan.Zero);
        var t1 = t0.AddSeconds(10);
        var t2 = t0.AddSeconds(60);
        var outboxA1Id = Guid.NewGuid();
        var leaseToken1 = Guid.NewGuid();

        // Insert omitting default columns to verify DB defaults
        await using (var conn = await lease.RuntimeDataSource.OpenConnectionAsync())
        {
            await using var cmd = new NpgsqlCommand(
                """
                INSERT INTO brew.telegram_reply_outbox (id, user_id, message_id, plain_text, status)
                VALUES (@id, @user_id, @message_id, @plain_text, 'Pending')
                """,
                conn
            );
            cmd.Parameters.AddWithValue("id", outboxA1Id);
            cmd.Parameters.AddWithValue("user_id", seed.OwnerAId);
            cmd.Parameters.AddWithValue("message_id", seed.MsgA1Id);
            cmd.Parameters.AddWithValue("plain_text", "Defaulted reply");
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }

        await using (var verify = new BrewBotDbContext(runtimeOptions))
        {
            var row = await QueryHistoricalOutbox(verify)
                .AsNoTracking()
                .SingleAsync(r => r.Id == outboxA1Id);
            Assert.Equal(seed.OwnerAId, row.UserId);
            Assert.Equal(seed.MsgA1Id, row.MessageId);
            Assert.Equal("Defaulted reply", row.PlainText);
            Assert.Equal("Pending", row.Status);
            Assert.Equal(0, row.Attempts);
            Assert.Null(row.LeaseToken);
            Assert.Null(row.LeaseUntil);
            Assert.Null(row.SentTelegramMessageId);
            Assert.Equal(1L, row.ConcurrencyVersion);
            Assert.True(row.UpdatedAt >= row.CreatedAt);
        }

        // Cross-owner mismatch on a message with no existing outbox row fails on composite FK
        var ownerMismatch = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertOutboxAsync(
                lease.RuntimeDataSource,
                Guid.NewGuid(),
                seed.OwnerBId,
                seed.MsgA2Id,
                "Wrong owner",
                "Pending",
                0,
                null,
                null,
                null,
                t0,
                t0,
                1
            )
        );
        Assert.Equal("23503", ownerMismatch.SqlState);
        Assert.Equal("fk_telegram_reply_outbox_user_id_message_id", ownerMismatch.ConstraintName);

        // Duplicate source message fails on unique constraint
        var duplicateSource = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertOutboxAsync(
                lease.RuntimeDataSource,
                Guid.NewGuid(),
                seed.OwnerAId,
                seed.MsgA1Id,
                "Duplicate reply",
                "Pending",
                0,
                null,
                null,
                null,
                t0,
                t0,
                1
            )
        );
        Assert.Equal("23505", duplicateSource.SqlState);
        Assert.Equal("uq_telegram_reply_outbox_message", duplicateSource.ConstraintName);

        // CHECK constraints including NULL traps
        var invalidCases = new (
            string CaseName,
            string ExpectedConstraint,
            string PlainText,
            string Status,
            int Attempts,
            Guid? LeaseToken,
            DateTimeOffset? LeaseUntil,
            long? SentId,
            DateTimeOffset CreatedAt,
            DateTimeOffset UpdatedAt,
            long Version
        )[]
        {
            (
                "empty_text",
                "ck_telegram_reply_outbox_value_plain_text",
                "",
                "Pending",
                0,
                null,
                null,
                null,
                t0,
                t0,
                1
            ),
            (
                "spaces_only_text",
                "ck_telegram_reply_outbox_value_plain_text",
                "   ",
                "Pending",
                0,
                null,
                null,
                null,
                t0,
                t0,
                1
            ),
            (
                "over_4096_chars",
                "ck_telegram_reply_outbox_value_plain_text",
                new string('a', 4097),
                "Pending",
                0,
                null,
                null,
                null,
                t0,
                t0,
                1
            ),
            (
                "unknown_status",
                "ck_telegram_reply_outbox_value_status",
                "ok",
                "Unknown",
                1,
                null,
                null,
                null,
                t0,
                t0,
                1
            ),
            (
                "negative_attempts",
                "ck_telegram_reply_outbox_value_attempts",
                "ok",
                "Pending",
                -1,
                null,
                null,
                null,
                t0,
                t0,
                1
            ),
            (
                "zero_version",
                "ck_telegram_reply_outbox_value_concurrency_version",
                "ok",
                "Pending",
                0,
                null,
                null,
                null,
                t0,
                t0,
                0
            ),
            (
                "backwards_timestamps",
                "ck_telegram_reply_outbox_timestamps",
                "ok",
                "Pending",
                0,
                null,
                null,
                null,
                t1,
                t0,
                1
            ),
            (
                "claimed_zero_attempts",
                "ck_telegram_reply_outbox_attempts_by_status",
                "ok",
                "Claimed",
                0,
                leaseToken1,
                t2,
                null,
                t0,
                t1,
                1
            ),
            (
                "sent_zero_attempts",
                "ck_telegram_reply_outbox_attempts_by_status",
                "ok",
                "Sent",
                0,
                null,
                null,
                100L,
                t0,
                t1,
                1
            ),
            (
                "suppressed_zero_attempts",
                "ck_telegram_reply_outbox_attempts_by_status",
                "ok",
                "Suppressed",
                0,
                null,
                null,
                null,
                t0,
                t1,
                1
            ),
            (
                "claimed_both_lease_null",
                "ck_telegram_reply_outbox_lease_state",
                "ok",
                "Claimed",
                1,
                null,
                null,
                null,
                t0,
                t1,
                1
            ),
            (
                "claimed_empty_token",
                "ck_telegram_reply_outbox_lease_state",
                "ok",
                "Claimed",
                1,
                Guid.Empty,
                t2,
                null,
                t0,
                t1,
                1
            ),
            (
                "claimed_null_deadline",
                "ck_telegram_reply_outbox_lease_state",
                "ok",
                "Claimed",
                1,
                leaseToken1,
                null,
                null,
                t0,
                t1,
                1
            ),
            (
                "claimed_null_token",
                "ck_telegram_reply_outbox_lease_state",
                "ok",
                "Claimed",
                1,
                null,
                t2,
                null,
                t0,
                t1,
                1
            ),
            (
                "claimed_deadline_eq_updated",
                "ck_telegram_reply_outbox_lease_state",
                "ok",
                "Claimed",
                1,
                leaseToken1,
                t1,
                null,
                t0,
                t1,
                1
            ),
            (
                "claimed_deadline_lt_updated",
                "ck_telegram_reply_outbox_lease_state",
                "ok",
                "Claimed",
                1,
                leaseToken1,
                t0,
                null,
                t0,
                t1,
                1
            ),
            (
                "pending_with_token",
                "ck_telegram_reply_outbox_lease_state",
                "ok",
                "Pending",
                1,
                leaseToken1,
                null,
                null,
                t0,
                t1,
                1
            ),
            (
                "pending_with_deadline",
                "ck_telegram_reply_outbox_lease_state",
                "ok",
                "Pending",
                1,
                null,
                t2,
                null,
                t0,
                t1,
                1
            ),
            (
                "sent_with_token",
                "ck_telegram_reply_outbox_lease_state",
                "ok",
                "Sent",
                1,
                leaseToken1,
                null,
                100L,
                t0,
                t1,
                1
            ),
            (
                "suppressed_with_deadline",
                "ck_telegram_reply_outbox_lease_state",
                "ok",
                "Suppressed",
                1,
                null,
                t2,
                null,
                t0,
                t1,
                1
            ),
            (
                "sent_null_id",
                "ck_telegram_reply_outbox_sent_message_id",
                "ok",
                "Sent",
                1,
                null,
                null,
                null,
                t0,
                t1,
                1
            ),
            (
                "sent_zero_id",
                "ck_telegram_reply_outbox_sent_message_id",
                "ok",
                "Sent",
                1,
                null,
                null,
                0L,
                t0,
                t1,
                1
            ),
            (
                "sent_negative_id",
                "ck_telegram_reply_outbox_sent_message_id",
                "ok",
                "Sent",
                1,
                null,
                null,
                -5L,
                t0,
                t1,
                1
            ),
            (
                "pending_with_sent_id",
                "ck_telegram_reply_outbox_sent_message_id",
                "ok",
                "Pending",
                0,
                null,
                null,
                1L,
                t0,
                t0,
                1
            ),
            (
                "claimed_with_sent_id",
                "ck_telegram_reply_outbox_sent_message_id",
                "ok",
                "Claimed",
                1,
                leaseToken1,
                t2,
                1L,
                t0,
                t1,
                1
            ),
            (
                "suppressed_with_sent_id",
                "ck_telegram_reply_outbox_sent_message_id",
                "ok",
                "Suppressed",
                1,
                null,
                null,
                1L,
                t0,
                t1,
                1
            ),
        };

        foreach (var c in invalidCases)
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() =>
                InsertOutboxAsync(
                    lease.RuntimeDataSource,
                    Guid.NewGuid(),
                    seed.OwnerAId,
                    seed.MsgA2Id,
                    c.PlainText,
                    c.Status,
                    c.Attempts,
                    c.LeaseToken,
                    c.LeaseUntil,
                    c.SentId,
                    c.CreatedAt,
                    c.UpdatedAt,
                    c.Version
                )
            );
            Assert.True(
                ex.SqlState == "23514" && ex.ConstraintName == c.ExpectedConstraint,
                $"Case '{c.CaseName}' expected 23514/{c.ExpectedConstraint}, got {ex.SqlState}/{ex.ConstraintName}."
            );
        }

        // Valid states including 4096 Unicode characters, retry Pending (attempts > 0), Claimed, Sent, Suppressed
        await InsertOutboxAsync(
            lease.RuntimeDataSource,
            Guid.NewGuid(),
            seed.OwnerAId,
            seed.MsgA2Id,
            new string('é', 4096),
            "Pending",
            2,
            null,
            null,
            null,
            t0,
            t1,
            3
        );
        await InsertOutboxAsync(
            lease.RuntimeDataSource,
            Guid.NewGuid(),
            seed.OwnerAId,
            seed.MsgA3Id,
            "Claimed reply",
            "Claimed",
            1,
            leaseToken1,
            t2,
            null,
            t0,
            t1,
            2
        );
        await InsertOutboxAsync(
            lease.RuntimeDataSource,
            Guid.NewGuid(),
            seed.OwnerAId,
            seed.MsgA4Id,
            "Sent reply",
            "Sent",
            1,
            null,
            null,
            9001L,
            t0,
            t1,
            3
        );
        await InsertOutboxAsync(
            lease.RuntimeDataSource,
            Guid.NewGuid(),
            seed.OwnerBId,
            seed.MsgB1Id,
            "Suppressed reply",
            "Suppressed",
            1,
            null,
            null,
            null,
            t0,
            t1,
            3
        );

        // Optimistic concurrency token check
        await using (var ctx1 = new BrewBotDbContext(runtimeOptions))
        await using (var ctx2 = new BrewBotDbContext(runtimeOptions))
        {
            var r1 = await QueryHistoricalOutbox(ctx1).SingleAsync(r => r.Id == outboxA1Id);
            var r2 = await QueryHistoricalOutbox(ctx2).SingleAsync(r => r.Id == outboxA1Id);

            r1.Status = "Claimed";
            r1.Attempts = 1;
            r1.LeaseToken = Guid.NewGuid();
            r1.LeaseUntil = DateTimeOffset.UtcNow.AddMinutes(5);
            r1.UpdatedAt = DateTimeOffset.UtcNow;
            await ctx1.SaveChangesAsync();
            Assert.Equal(2L, r1.ConcurrencyVersion);

            r2.Status = "Claimed";
            r2.Attempts = 1;
            r2.LeaseToken = Guid.NewGuid();
            r2.LeaseUntil = DateTimeOffset.UtcNow.AddMinutes(5);
            r2.UpdatedAt = DateTimeOffset.UtcNow;
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => ctx2.SaveChangesAsync());
        }

        // Guarded downgrade rejects nonempty outbox before DROP TABLE and preserves history & data
        var downgradeEx = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var gate = await OwnedDatabaseMaintenanceGate.AcquireAsync(
                lease.ServerIdentity
            );
            await using var context = new BrewBotDbContext(migrationOptions);
            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync(sessionReminderStepsMigrationId);
        });
        Assert.Equal("23514", downgradeEx.SqlState);
        Assert.Contains(
            "Cannot downgrade 20261230194522_TelegramReplyOutbox",
            downgradeEx.MessageText,
            StringComparison.Ordinal
        );
        Assert.Equal(4, (await ReadAppliedMigrationsAsync(lease.MigrationDataSource)).Length);
        await using (var verify = new BrewBotDbContext(runtimeOptions))
        {
            Assert.Equal(5, await QueryHistoricalOutbox(verify).CountAsync());
        }

        // Clean downgrade succeeds when outbox is empty and preserves conversation_message rows
        await using (var conn = await lease.RuntimeDataSource.OpenConnectionAsync())
        {
            await using var deleteCmd = new NpgsqlCommand(
                "DELETE FROM brew.telegram_reply_outbox",
                conn
            );
            Assert.Equal(5, await deleteCmd.ExecuteNonQueryAsync());
        }

        await MigrateWithGateAsync(lease, migrationOptions, sessionReminderStepsMigrationId);
        Assert.Equal(
            new[]
            {
                initialMigrationId,
                actualResultInputsMigrationId,
                sessionReminderStepsMigrationId,
            },
            await ReadAppliedMigrationsAsync(lease.MigrationDataSource)
        );
        await using (var conn = await lease.MigrationDataSource.OpenConnectionAsync())
        {
            await using var existsCmd = new NpgsqlCommand(
                "SELECT to_regclass('brew.telegram_reply_outbox') IS NOT NULL",
                conn
            );
            Assert.Equal(false, await existsCmd.ExecuteScalarAsync());
            await using var msgCountCmd = new NpgsqlCommand(
                "SELECT COUNT(*) FROM brew.conversation_message WHERE id = @id",
                conn
            );
            msgCountCmd.Parameters.AddWithValue("id", seed.MsgA1Id);
            Assert.Equal(1L, await msgCountCmd.ExecuteScalarAsync());
        }
    }

    private sealed record SeededIds(
        Guid OwnerAId,
        Guid OwnerBId,
        Guid MsgA1Id,
        Guid MsgA2Id,
        Guid MsgA3Id,
        Guid MsgA4Id,
        Guid MsgB1Id
    );

    private static async Task<SeededIds> SeedThirdMigrationMessagesAsync(
        NpgsqlDataSource dataSource
    )
    {
        var ids = new SeededIds(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid()
        );
        var identityAId = Guid.NewGuid();
        var identityBId = Guid.NewGuid();
        var convAId = Guid.NewGuid();
        var convBId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 30, 18, 0, 0, TimeSpan.Zero);

        await using var conn = await dataSource.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await using var batch = new NpgsqlBatch(conn, tx);

        AddUserAndConversation(batch, ids.OwnerAId, identityAId, convAId, "ext-a", 1001L, now);
        AddUserAndConversation(batch, ids.OwnerBId, identityBId, convBId, "ext-b", 1002L, now);
        AddMessage(batch, ids.MsgA1Id, ids.OwnerAId, convAId, "Original message A1", now);
        AddMessage(batch, ids.MsgA2Id, ids.OwnerAId, convAId, "Original message A2", now);
        AddMessage(batch, ids.MsgA3Id, ids.OwnerAId, convAId, "Original message A3", now);
        AddMessage(batch, ids.MsgA4Id, ids.OwnerAId, convAId, "Original message A4", now);
        AddMessage(batch, ids.MsgB1Id, ids.OwnerBId, convBId, "Original message B1", now);

        await batch.ExecuteNonQueryAsync();
        await tx.CommitAsync();
        return ids;
    }

    private static void AddUserAndConversation(
        NpgsqlBatch batch,
        Guid userId,
        Guid identityId,
        Guid convId,
        string externalUserId,
        long chatId,
        DateTimeOffset now
    )
    {
        var user = new NpgsqlBatchCommand(
            "INSERT INTO brew.app_user (id, display_name, is_admin, created_at, updated_at, concurrency_version) VALUES (@id, @name, false, @now, @now, 1)"
        );
        user.Parameters.AddWithValue("id", userId);
        user.Parameters.AddWithValue("name", externalUserId);
        user.Parameters.AddWithValue("now", now);
        batch.BatchCommands.Add(user);

        var identity = new NpgsqlBatchCommand(
            "INSERT INTO brew.user_identity (id, user_id, provider, external_user_id, telegram_chat_id, created_at, updated_at, concurrency_version) VALUES (@id, @user_id, 'Telegram', @ext, @chat_id, @now, @now, 1)"
        );
        identity.Parameters.AddWithValue("id", identityId);
        identity.Parameters.AddWithValue("user_id", userId);
        identity.Parameters.AddWithValue("ext", externalUserId);
        identity.Parameters.AddWithValue("chat_id", chatId);
        identity.Parameters.AddWithValue("now", now);
        batch.BatchCommands.Add(identity);

        var conv = new NpgsqlBatchCommand(
            "INSERT INTO brew.conversation (id, user_id, identity_id, created_at, updated_at, concurrency_version) VALUES (@id, @user_id, @identity_id, @now, @now, 1)"
        );
        conv.Parameters.AddWithValue("id", convId);
        conv.Parameters.AddWithValue("user_id", userId);
        conv.Parameters.AddWithValue("identity_id", identityId);
        conv.Parameters.AddWithValue("now", now);
        batch.BatchCommands.Add(conv);
    }

    private static void AddMessage(
        NpgsqlBatch batch,
        Guid msgId,
        Guid userId,
        Guid convId,
        string text,
        DateTimeOffset now
    )
    {
        var msg = new NpgsqlBatchCommand(
            "INSERT INTO brew.conversation_message (id, user_id, conversation_id, role, kind, text, created_at) VALUES (@id, @user_id, @conv_id, 'User', 'Text', @text, @now)"
        );
        msg.Parameters.AddWithValue("id", msgId);
        msg.Parameters.AddWithValue("user_id", userId);
        msg.Parameters.AddWithValue("conv_id", convId);
        msg.Parameters.AddWithValue("text", text);
        msg.Parameters.AddWithValue("now", now);
        batch.BatchCommands.Add(msg);
    }

    private static async Task InsertOutboxAsync(
        NpgsqlDataSource dataSource,
        Guid id,
        Guid userId,
        Guid messageId,
        string plainText,
        string status,
        int attempts,
        Guid? leaseToken,
        DateTimeOffset? leaseUntil,
        long? sentTelegramMessageId,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        long concurrencyVersion
    )
    {
        await using var conn = await dataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO brew.telegram_reply_outbox
                (id, user_id, message_id, plain_text, status, attempts, lease_token, lease_until, sent_telegram_message_id, created_at, updated_at, concurrency_version)
            VALUES
                (@id, @user_id, @message_id, @plain_text, @status, @attempts, @lease_token, @lease_until, @sent_id, @created_at, @updated_at, @version)
            """,
            conn
        );
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("user_id", userId);
        cmd.Parameters.AddWithValue("message_id", messageId);
        cmd.Parameters.AddWithValue("plain_text", plainText);
        cmd.Parameters.AddWithValue("status", status);
        cmd.Parameters.AddWithValue("attempts", attempts);
        cmd.Parameters.AddWithValue("lease_token", (object?)leaseToken ?? DBNull.Value);
        cmd.Parameters.AddWithValue("lease_until", (object?)leaseUntil ?? DBNull.Value);
        cmd.Parameters.AddWithValue("sent_id", (object?)sentTelegramMessageId ?? DBNull.Value);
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
}
