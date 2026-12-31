using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BrewBotApp.Infrastructure.Tests.Persistence;

public sealed class TelegramReceiptOutboxDowngradeTests
{
    private const string receiptJournalMigrationId = "20261231085617_InventoryReceiptJournal";
    private const string expectedMigrationSuffix = "_TelegramReceiptOutboxLink";

    [Fact]
    public void Migration_adds_nullable_receipt_link_without_backfill_and_guards_downgrade_when_links_exist()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(
                "Host=localhost;Database=brewbot_offline_translation_only",
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")
            )
            .Options;

        using var db = new BrewBotDbContext(options);
        var migrations = db.Database.GetMigrations().ToArray();
        var linkMigrationId = migrations.SingleOrDefault(id =>
            id.EndsWith(expectedMigrationSuffix, StringComparison.Ordinal)
        );
        Assert.NotNull(linkMigrationId);
        Assert.Equal(7, migrations.Length);
        Assert.Equal(receiptJournalMigrationId, migrations[5]);
        Assert.Equal(linkMigrationId, migrations[6]);

        var migrator = db.GetService<IMigrator>();
        var upSql = migrator.GenerateScript(
            fromMigration: receiptJournalMigrationId,
            toMigration: linkMigrationId,
            options: MigrationsSqlGenerationOptions.Default
        );

        Assert.Contains(
            "ALTER TABLE brew.telegram_reply_outbox ADD receipt_journal_id uuid",
            upSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain(
            "UPDATE brew.telegram_reply_outbox",
            upSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain("DEFAULT ", upSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "CREATE UNIQUE INDEX ix_telegram_reply_outbox_receipt_journal ON brew.telegram_reply_outbox (receipt_journal_id) WHERE receipt_journal_id IS NOT NULL",
            upSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "CREATE INDEX ix_telegram_reply_outbox_ref_user_id_receipt_journal_id ON brew.telegram_reply_outbox (user_id, receipt_journal_id)",
            upSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "CONSTRAINT fk_telegram_reply_outbox_user_id_receipt_journal_id FOREIGN KEY (user_id, receipt_journal_id) REFERENCES brew.inventory_receipt_journal (user_id, id) ON DELETE RESTRICT",
            upSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain(
            "DROP INDEX uq_inventory_receipt_journal_owner",
            upSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain(
            "DROP CONSTRAINT uq_inventory_receipt_journal_owner",
            upSql,
            StringComparison.OrdinalIgnoreCase
        );

        var downSql = migrator.GenerateScript(
            fromMigration: linkMigrationId,
            toMigration: receiptJournalMigrationId,
            options: MigrationsSqlGenerationOptions.Default
        );

        var startTxIndex = downSql.IndexOf(
            "START TRANSACTION;",
            StringComparison.OrdinalIgnoreCase
        );
        var commitTxIndex = downSql.LastIndexOf("COMMIT;", StringComparison.OrdinalIgnoreCase);
        Assert.True(startTxIndex >= 0);
        Assert.True(commitTxIndex > startTxIndex);
        Assert.Equal(
            startTxIndex,
            downSql.LastIndexOf("START TRANSACTION;", StringComparison.OrdinalIgnoreCase)
        );

        var dropFkIndex = downSql.IndexOf(
            "DROP CONSTRAINT fk_telegram_reply_outbox_user_id_receipt_journal_id",
            StringComparison.OrdinalIgnoreCase
        );
        Assert.True(dropFkIndex > startTxIndex);

        var preDestructiveSql = downSql[startTxIndex..dropFkIndex];
        var lockIndex = preDestructiveSql.IndexOf("LOCK TABLE", StringComparison.OrdinalIgnoreCase);
        Assert.True(lockIndex >= 0);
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
        Assert.Contains(
            "receipt_journal_id IS NOT NULL",
            preDestructiveSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.True(
            preDestructiveSql.IndexOf("RAISE EXCEPTION", StringComparison.OrdinalIgnoreCase)
                > lockIndex
        );
        Assert.Contains(
            $"Cannot downgrade {linkMigrationId}",
            preDestructiveSql,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "DROP INDEX brew.ix_telegram_reply_outbox_receipt_journal",
            downSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "DROP INDEX brew.ix_telegram_reply_outbox_ref_user_id_receipt_journal_id",
            downSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "DROP COLUMN receipt_journal_id",
            downSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain(
            "DROP CONSTRAINT uq_inventory_receipt_journal_owner",
            downSql,
            StringComparison.OrdinalIgnoreCase
        );
    }
}
