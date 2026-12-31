using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BrewBotApp.Infrastructure.Tests.Persistence;

public sealed class AiQuotaReservationDowngradeTests
{
    private const string telegramReplyOutboxMigrationId = "20261230194522_TelegramReplyOutbox";
    private const string aiQuotaMigrationSuffix = "_AiQuotaReservation";

    private static (string MigrationId, string Sql) GenerateMigrationScript(bool downgrade)
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(
                "Host=localhost;Database=brewbot_offline_translation_only",
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")
            )
            .Options;

        using var db = new BrewBotDbContext(options);
        var assembly = db.GetService<IMigrationsAssembly>();
        var migrationId = Assert.Single(
            assembly.Migrations.Keys,
            id => id.EndsWith(aiQuotaMigrationSuffix, StringComparison.Ordinal)
        );
        Assert.True(
            string.CompareOrdinal(migrationId, telegramReplyOutboxMigrationId) > 0,
            "AiQuotaReservation migration must sort after 20261230194522_TelegramReplyOutbox."
        );
        var migrator = db.GetService<IMigrator>();
        var sql = downgrade
            ? migrator.GenerateScript(
                fromMigration: migrationId,
                toMigration: telegramReplyOutboxMigrationId,
                options: MigrationsSqlGenerationOptions.Default
            )
            : migrator.GenerateScript(
                fromMigration: telegramReplyOutboxMigrationId,
                toMigration: migrationId,
                options: MigrationsSqlGenerationOptions.Default
            );
        return (migrationId, sql);
    }

    [Fact]
    public void Up_script_creates_table_with_named_owner_unique_checks_fk_and_usage_day_index()
    {
        var (_, sql) = GenerateMigrationScript(downgrade: false);

        Assert.Contains(
            "CREATE TABLE brew.ai_quota_reservation",
            sql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "CONSTRAINT uq_ai_quota_reservation_owner UNIQUE (user_id, id)",
            sql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "CREATE INDEX ix_ai_quota_reservation_usage_day ON brew.ai_quota_reservation (user_id, usage_day, resource)",
            sql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain("CREATE UNIQUE INDEX", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ALTER TABLE brew.app_user", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Down_script_locks_reservation_table_and_rejects_nonempty_rows_before_drop_table_in_single_transaction()
    {
        var (migrationId, sql) = GenerateMigrationScript(downgrade: true);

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
            "Downgrade script must drop brew.ai_quota_reservation after guard."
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
            "brew.ai_quota_reservation",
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
            $"Cannot downgrade {migrationId}",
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
