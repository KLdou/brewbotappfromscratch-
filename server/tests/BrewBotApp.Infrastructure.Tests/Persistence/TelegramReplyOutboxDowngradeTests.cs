using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BrewBotApp.Infrastructure.Tests.Persistence;

public sealed class TelegramReplyOutboxDowngradeTests
{
    private const string sessionReminderStepsMigrationId = "20261229113734_SessionReminderSteps";
    private const string telegramReplyOutboxMigrationId = "20261230194522_TelegramReplyOutbox";

    private static string GenerateMigrationScript(string fromMigration, string toMigration)
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(
                "Host=localhost;Database=brewbot_offline_translation_only",
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")
            )
            .Options;

        using var db = new BrewBotDbContext(options);
        var migrator = db.GetService<IMigrator>();
        return migrator.GenerateScript(
            fromMigration: fromMigration,
            toMigration: toMigration,
            options: MigrationsSqlGenerationOptions.Default
        );
    }

    [Fact]
    public void Up_script_creates_table_with_named_unique_constraints_checks_fks_and_single_work_index()
    {
        var sql = GenerateMigrationScript(
            sessionReminderStepsMigrationId,
            telegramReplyOutboxMigrationId
        );

        Assert.Contains(
            "CREATE TABLE brew.telegram_reply_outbox",
            sql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "CONSTRAINT uq_telegram_reply_outbox_owner UNIQUE (user_id, id)",
            sql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "CONSTRAINT uq_telegram_reply_outbox_message UNIQUE (message_id)",
            sql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "CREATE INDEX ix_telegram_reply_outbox_work ON brew.telegram_reply_outbox (status, lease_until, created_at, id)",
            sql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain("CREATE UNIQUE INDEX", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(
            "ALTER TABLE brew.brew_session",
            sql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain(
            "ALTER TABLE brew.notification",
            sql,
            StringComparison.OrdinalIgnoreCase
        );
    }

    [Fact]
    public void Down_script_locks_outbox_table_and_rejects_nonempty_rows_before_drop_table_in_single_transaction()
    {
        var sql = GenerateMigrationScript(
            telegramReplyOutboxMigrationId,
            sessionReminderStepsMigrationId
        );

        var startTxIndex = sql.IndexOf("START TRANSACTION;", StringComparison.OrdinalIgnoreCase);
        var commitTxIndex = sql.LastIndexOf("COMMIT;", StringComparison.OrdinalIgnoreCase);
        Assert.True(startTxIndex >= 0, "Downgrade script must start a transaction.");
        Assert.True(commitTxIndex > startTxIndex, "Downgrade script must commit the transaction.");
        Assert.Equal(
            startTxIndex,
            sql.LastIndexOf("START TRANSACTION;", StringComparison.OrdinalIgnoreCase)
        );

        var dropIndex = sql.IndexOf("DROP TABLE", StringComparison.OrdinalIgnoreCase);
        Assert.True(
            dropIndex > startTxIndex,
            "Downgrade script must drop brew.telegram_reply_outbox after guard."
        );

        var preDestructiveSql = sql[startTxIndex..dropIndex];
        var lockIndex = preDestructiveSql.IndexOf("LOCK TABLE", StringComparison.OrdinalIgnoreCase);
        Assert.True(lockIndex >= 0, "Downgrade script must LOCK TABLE before DROP TABLE.");
        Assert.Contains(
            "ACCESS EXCLUSIVE MODE",
            preDestructiveSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "brew.telegram_reply_outbox",
            preDestructiveSql,
            StringComparison.OrdinalIgnoreCase
        );

        var guardIndex = preDestructiveSql.IndexOf(
            "RAISE EXCEPTION",
            StringComparison.OrdinalIgnoreCase
        );
        Assert.True(
            guardIndex > lockIndex,
            "Nonempty guard and RAISE EXCEPTION must execute after LOCK TABLE and before DROP TABLE."
        );
        Assert.Contains(
            "Cannot downgrade 20261230194522_TelegramReplyOutbox",
            preDestructiveSql,
            StringComparison.Ordinal
        );
        Assert.Contains("check_violation", preDestructiveSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(
            "DELETE FROM brew.",
            preDestructiveSql,
            StringComparison.OrdinalIgnoreCase
        );
    }
}
