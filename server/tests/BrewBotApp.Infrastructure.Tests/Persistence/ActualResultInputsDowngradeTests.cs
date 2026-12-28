using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BrewBotApp.Infrastructure.Tests.Persistence;

public sealed class ActualResultInputsDowngradeTests
{
    private const string initialMigrationId = "20261007192548_InitialFullSchema";
    private const string actualResultInputsMigrationId = "20261215090725_ActualResultInputs";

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
    public void Down_script_locks_all_affected_tables_and_guards_all_seven_columns_and_PreBoilGravity_before_destructive_ddl_in_single_transaction()
    {
        var sql = GenerateMigrationScript(actualResultInputsMigrationId, initialMigrationId);

        // 1. Single normal migration transaction (START TRANSACTION ... COMMIT)
        var startTxIndex = sql.IndexOf("START TRANSACTION;", StringComparison.OrdinalIgnoreCase);
        var commitTxIndex = sql.LastIndexOf("COMMIT;", StringComparison.OrdinalIgnoreCase);
        Assert.True(startTxIndex >= 0, "Downgrade script must start a transaction.");
        Assert.True(commitTxIndex > startTxIndex, "Downgrade script must commit the transaction.");
        Assert.Equal(
            startTxIndex,
            sql.LastIndexOf("START TRANSACTION;", StringComparison.OrdinalIgnoreCase)
        );

        // 2. Locate first destructive DDL operation (DROP CONSTRAINT / DROP INDEX / DROP COLUMN)
        var destructiveIndices = new[]
        {
            sql.IndexOf("DROP CONSTRAINT", StringComparison.OrdinalIgnoreCase),
            sql.IndexOf("DROP INDEX", StringComparison.OrdinalIgnoreCase),
            sql.IndexOf("DROP COLUMN", StringComparison.OrdinalIgnoreCase),
        }
            .Where(i => i >= 0)
            .ToArray();
        Assert.NotEmpty(destructiveIndices);
        var firstDestructiveIndex = destructiveIndices.Min();
        Assert.True(firstDestructiveIndex > startTxIndex);

        var preDestructiveSql = sql[startTxIndex..firstDestructiveIndex];

        // 3. Write-blocking table lock on all 4 affected tables before any guard check or destructive DDL
        var lockIndex = preDestructiveSql.IndexOf("LOCK TABLE", StringComparison.OrdinalIgnoreCase);
        Assert.True(
            lockIndex >= 0,
            "Downgrade script must LOCK TABLE all affected tables before destructive DDL."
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

        foreach (
            var table in new[]
            {
                "brew.brew_calculation",
                "brew.brew_measurement_selection",
                "brew.brew_session",
                "brew.calculation_measurement_input",
            }
        )
        {
            Assert.Contains(table, preDestructiveSql, StringComparison.OrdinalIgnoreCase);
        }

        // 4. Explicit non-null guards for all 7 added columns + 7th selection role PreBoilGravity
        Assert.Contains("role IS NOT NULL", preDestructiveSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "boil_step_id IS NOT NULL",
            preDestructiveSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "boil_step_version IS NOT NULL",
            preDestructiveSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "boil_step_status IS NOT NULL",
            preDestructiveSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "boil_started_at IS NOT NULL",
            preDestructiveSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "boil_ended_at IS NOT NULL",
            preDestructiveSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "role = 'PreBoilGravity'",
            preDestructiveSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "Cannot downgrade 20261215090725_ActualResultInputs",
            preDestructiveSql,
            StringComparison.Ordinal
        );

        // 5. Must NOT clear, backfill, or delete user data to pass downgrade checks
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
    public void Up_script_remains_unchanged_and_does_not_contain_downgrade_guard()
    {
        var upSql = GenerateMigrationScript(initialMigrationId, actualResultInputsMigrationId);
        Assert.DoesNotContain(
            "Cannot downgrade 20261215090725_ActualResultInputs",
            upSql,
            StringComparison.Ordinal
        );
        Assert.Contains("ADD role", upSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ADD boil_step_id", upSql, StringComparison.OrdinalIgnoreCase);
    }
}
