using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BrewBotApp.Infrastructure.Tests.Persistence;

public sealed class InventoryReceiptJournalDowngradeTests
{
    private const string aiQuotaMigrationId = "20261231040645_AiQuotaReservation";
    private const string journalMigrationSuffix = "_InventoryReceiptJournal";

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
            id => id.EndsWith(journalMigrationSuffix, StringComparison.Ordinal)
        );
        Assert.True(
            string.CompareOrdinal(migrationId, aiQuotaMigrationId) > 0,
            "InventoryReceiptJournal migration must sort after 20261231040645_AiQuotaReservation."
        );
        var migrator = db.GetService<IMigrator>();
        var sql = downgrade
            ? migrator.GenerateScript(
                fromMigration: migrationId,
                toMigration: aiQuotaMigrationId,
                options: MigrationsSqlGenerationOptions.Default
            )
            : migrator.GenerateScript(
                fromMigration: aiQuotaMigrationId,
                toMigration: migrationId,
                options: MigrationsSqlGenerationOptions.Default
            );
        return (migrationId, sql);
    }

    [Fact]
    public void Up_script_creates_journal_and_update_tables_with_composite_same_bot_fk_and_indexes()
    {
        var (_, sql) = GenerateMigrationScript(downgrade: false);

        Assert.Contains(
            "CREATE TABLE brew.inventory_receipt_journal (",
            sql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "CREATE TABLE brew.inventory_receipt_journal_update (",
            sql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "CONSTRAINT uq_inventory_receipt_journal_bot_id UNIQUE (bot_key, id)",
            sql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "CONSTRAINT fk_inventory_receipt_journal_update_journal FOREIGN KEY (bot_key, journal_id) REFERENCES brew.inventory_receipt_journal (bot_key, id) ON DELETE RESTRICT",
            sql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "CREATE INDEX ix_inventory_receipt_journal_update_journal ON brew.inventory_receipt_journal_update (bot_key, journal_id)",
            sql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain("ALTER TABLE brew.app_user", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Down_script_locks_both_tables_and_rejects_nonempty_rows_before_drop_in_single_transaction()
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
        Assert.True(dropIndex > startTxIndex, "Downgrade script must drop tables after guard.");

        var preDestructiveSql = sql[startTxIndex..dropIndex];
        var lockIndex = preDestructiveSql.IndexOf("LOCK TABLE", StringComparison.OrdinalIgnoreCase);
        Assert.True(lockIndex >= 0, "Downgrade script must LOCK TABLE before DROP TABLE.");
        Assert.Contains(
            "ACCESS EXCLUSIVE MODE",
            preDestructiveSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "brew.inventory_receipt_journal_update",
            preDestructiveSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "brew.inventory_receipt_journal",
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
        Assert.DoesNotContain("TRUNCATE", preDestructiveSql, StringComparison.OrdinalIgnoreCase);
    }
}
