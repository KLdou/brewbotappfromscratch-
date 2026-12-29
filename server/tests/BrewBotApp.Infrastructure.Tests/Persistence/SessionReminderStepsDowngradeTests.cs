using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BrewBotApp.Infrastructure.Tests.Persistence;

public sealed class SessionReminderStepsDowngradeTests
{
    private const string actualResultInputsMigrationId = "20261215090725_ActualResultInputs";
    private const string sessionReminderStepsMigrationId = "20261229113734_SessionReminderSteps";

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
    public void Down_script_locks_both_affected_tables_and_guards_all_three_columns_and_four_new_kinds_before_destructive_ddl_in_single_transaction()
    {
        var sql = GenerateMigrationScript(
            sessionReminderStepsMigrationId,
            actualResultInputsMigrationId
        );

        var startTxIndex = sql.IndexOf("START TRANSACTION;", StringComparison.OrdinalIgnoreCase);
        var commitTxIndex = sql.LastIndexOf("COMMIT;", StringComparison.OrdinalIgnoreCase);
        Assert.True(startTxIndex >= 0, "Downgrade script must start a transaction.");
        Assert.True(commitTxIndex > startTxIndex, "Downgrade script must commit the transaction.");
        Assert.Equal(
            startTxIndex,
            sql.LastIndexOf("START TRANSACTION;", StringComparison.OrdinalIgnoreCase)
        );

        var destructiveIndices = new[]
        {
            sql.IndexOf("DROP CONSTRAINT", StringComparison.OrdinalIgnoreCase),
            sql.IndexOf("DROP COLUMN", StringComparison.OrdinalIgnoreCase),
        }
            .Where(i => i >= 0)
            .ToArray();
        Assert.NotEmpty(destructiveIndices);
        var firstDestructiveIndex = destructiveIndices.Min();
        Assert.True(firstDestructiveIndex > startTxIndex);

        var preDestructiveSql = sql[startTxIndex..firstDestructiveIndex];

        var lockIndex = preDestructiveSql.IndexOf("LOCK TABLE", StringComparison.OrdinalIgnoreCase);
        Assert.True(
            lockIndex >= 0,
            "Downgrade script must LOCK TABLE both affected tables before destructive DDL."
        );
        Assert.Contains(
            "ACCESS EXCLUSIVE MODE",
            preDestructiveSql,
            StringComparison.OrdinalIgnoreCase
        );

        var guardIndex = preDestructiveSql.IndexOf(
            "RAISE EXCEPTION",
            StringComparison.OrdinalIgnoreCase
        );
        Assert.True(
            guardIndex > lockIndex,
            "Guard checks and RAISE EXCEPTION must execute after LOCK TABLE and before destructive DDL."
        );

        Assert.Contains("brew.brew_session", preDestructiveSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew.notification", preDestructiveSql, StringComparison.OrdinalIgnoreCase);

        Assert.Contains(
            "mash_in_step_id IS NOT NULL",
            preDestructiveSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "mash_out_step_id IS NOT NULL",
            preDestructiveSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "gravity_check_step_id IS NOT NULL",
            preDestructiveSql,
            StringComparison.OrdinalIgnoreCase
        );

        foreach (
            var newKind in new[]
            {
                "'WaterSalts'",
                "'BoilGravity'",
                "'FinalWortGravity'",
                "'IodineTest'",
            }
        )
        {
            Assert.Contains(newKind, preDestructiveSql, StringComparison.Ordinal);
        }

        Assert.Contains(
            "Cannot downgrade 20261229113734_SessionReminderSteps",
            preDestructiveSql,
            StringComparison.Ordinal
        );

        Assert.DoesNotContain(
            "DELETE FROM brew.",
            preDestructiveSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain(
            "UPDATE brew.",
            preDestructiveSql,
            StringComparison.OrdinalIgnoreCase
        );
    }

    [Fact]
    public void Up_script_adds_three_checkpoint_columns_fks_and_notification_checks_without_downgrade_guard()
    {
        var upSql = GenerateMigrationScript(
            actualResultInputsMigrationId,
            sessionReminderStepsMigrationId
        );
        Assert.DoesNotContain(
            "Cannot downgrade 20261229113734_SessionReminderSteps",
            upSql,
            StringComparison.Ordinal
        );
        Assert.Contains("ADD mash_in_step_id uuid", upSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ADD mash_out_step_id uuid", upSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "ADD gravity_check_step_id uuid",
            upSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "fk_brew_session_user_id_id_mash_in_step_id",
            upSql,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "fk_brew_session_user_id_id_mash_out_step_id",
            upSql,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "fk_brew_session_user_id_id_gravity_check_step_id",
            upSql,
            StringComparison.Ordinal
        );
        Assert.Contains("ck_notification_checkpoint_target", upSql, StringComparison.Ordinal);
        Assert.Contains("WaterSalts", upSql, StringComparison.Ordinal);
        Assert.Contains("BoilGravity", upSql, StringComparison.Ordinal);
        Assert.Contains("FinalWortGravity", upSql, StringComparison.Ordinal);
        Assert.Contains("IodineTest", upSql, StringComparison.Ordinal);
    }
}
