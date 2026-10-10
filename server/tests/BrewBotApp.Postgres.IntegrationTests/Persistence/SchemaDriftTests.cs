using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.TestSupport.Postgres;
using BrewBotApp.TestSupport.Schema;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Npgsql;

namespace BrewBotApp.Postgres.IntegrationTests.Persistence;

public sealed class SchemaDriftTests
{
    [Fact]
    public async Task Owned_database_comparer_reports_named_column_check_fk_and_index_drift_against_source_ddl()
    {
        var paths = FindSchemaPaths();
        var settings = TestDatabaseSettings.Load();
        var runId = Environment.GetEnvironmentVariable("BREWBOT_TEST_RUN_ID");
        if (!Guid.TryParseExact(runId, "N", out _))
        {
            throw new InvalidOperationException(
                "BREWBOT_TEST_RUN_ID must be set by the owned-database runner."
            );
        }

        await using var lease = await OwnedDatabaseLease.CreateAsync(settings, runId!);
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(
                lease.MigrationDataSource,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")
            )
            .Options;

        await using (await OwnedDatabaseMaintenanceGate.AcquireAsync(lease.ServerIdentity))
        {
            await using var migration = new BrewBotDbContext(options);
            await migration.Database.MigrateAsync();
        }

        await ExecuteDdlUnderMaintenanceGateAsync(lease, MutateDdl);
        await using var metadata = new BrewBotDbContext(options);
        var drift = await Assert.ThrowsAsync<SchemaDriftException>(() =>
            SchemaCatalogVerifier.VerifyAsync(
                lease.MigrationDataSource,
                lease.LeaseId,
                paths.Catalog,
                paths.Manifest,
                metadata.GetService<IDesignTimeModel>().Model,
                expectedServerIdentity: lease.ServerIdentity
            )
        );

        AssertDifference(
            drift.Result.Differences,
            "$.tables[inventory_item].columns[original_name].nullable"
        );
        AssertDifference(
            drift.Result.Differences,
            "$.tables[canonical_ingredient].columns[is_active].default"
        );
        AssertDifference(
            drift.Result.Differences,
            "$.tables[knowledge_chunk].columns[search_text].default"
        );
        AssertDifference(
            drift.Result.Differences,
            "$.tables[inventory_item].constraints[ck_inventory_item_value_current_amount].definition"
        );
        AssertDifference(
            drift.Result.Differences,
            "$.tables[inventory_item].constraints[fk_inventory_item_user_id].match"
        );
        AssertDifference(
            drift.Result.Differences,
            "$.tables[inventory_item].constraints[fk_inventory_item_user_id].onUpdate"
        );
        AssertDifference(
            drift.Result.Differences,
            "$.tables[inventory_item].constraints[fk_inventory_item_user_id].onDelete"
        );
        AssertDifference(
            drift.Result.Differences,
            "$.tables[inventory_item].constraints[fk_inventory_item_user_id].deferrable"
        );
        AssertDifference(
            drift.Result.Differences,
            "$.tables[inventory_item].constraints[fk_inventory_item_user_id].initiallyDeferred"
        );
        AssertDifference(
            drift.Result.Differences,
            "$.tables[inventory_item].indexes[ix_inventory_item_open_choice].method"
        );
        AssertDifference(
            drift.Result.Differences,
            "$.tables[inventory_item].indexes[ix_inventory_item_open_choice].keys.length"
        );
        AssertDifference(
            drift.Result.Differences,
            "$.tables[inventory_item].indexes[ix_inventory_item_open_choice].keys[0]"
        );
        AssertDifference(
            drift.Result.Differences,
            "$.tables[inventory_item].indexes[ix_inventory_item_open_choice].predicate"
        );
        AssertDifference(
            drift.Result.Differences,
            "$.tables[inventory_item].constraints[inventory_item_original_name_not_null]"
        );
    }

    private static async Task MutateDdl(NpgsqlConnection connection)
    {
        await ExecuteAsync(
            connection,
            "ALTER TABLE brew.inventory_item ALTER COLUMN original_name DROP NOT NULL"
        );
        await ExecuteAsync(
            connection,
            "ALTER TABLE brew.canonical_ingredient ALTER COLUMN is_active DROP DEFAULT"
        );

        await ExecuteAsync(connection, "DROP INDEX brew.ix_knowledge_chunk_search");
        await ExecuteAsync(connection, "ALTER TABLE brew.knowledge_chunk DROP COLUMN search_text");
        await ExecuteAsync(
            connection,
            "ALTER TABLE brew.knowledge_chunk ADD COLUMN search_text tsvector GENERATED ALWAYS AS (to_tsvector('english'::regconfig, text)) STORED NOT NULL"
        );
        await ExecuteAsync(
            connection,
            "CREATE INDEX ix_knowledge_chunk_search ON brew.knowledge_chunk USING gin (search_text)"
        );

        await ExecuteAsync(
            connection,
            "ALTER TABLE brew.inventory_item DROP CONSTRAINT ck_inventory_item_value_current_amount"
        );
        await ExecuteAsync(
            connection,
            "ALTER TABLE brew.inventory_item ADD CONSTRAINT ck_inventory_item_value_current_amount CHECK (current_amount >= 0)"
        );

        await ExecuteAsync(
            connection,
            "ALTER TABLE brew.inventory_item DROP CONSTRAINT fk_inventory_item_user_id"
        );
        await ExecuteAsync(
            connection,
            "ALTER TABLE brew.inventory_item ADD CONSTRAINT fk_inventory_item_user_id FOREIGN KEY (user_id) REFERENCES brew.app_user (id) MATCH FULL ON UPDATE CASCADE ON DELETE CASCADE DEFERRABLE INITIALLY DEFERRED"
        );

        await ExecuteAsync(connection, "DROP INDEX brew.ix_inventory_item_open_choice");
        await ExecuteAsync(
            connection,
            "CREATE INDEX ix_inventory_item_open_choice ON brew.inventory_item USING hash (id) WHERE archived_at IS NULL"
        );
    }

    private static async Task ExecuteDdlUnderMaintenanceGateAsync(
        OwnedDatabaseLease lease,
        Func<NpgsqlConnection, Task> batch
    )
    {
        await using var gate = await OwnedDatabaseMaintenanceGate.AcquireAsync(
            lease.ServerIdentity
        );
        await using var connection = await lease.MigrationDataSource.OpenConnectionAsync();
        await batch(connection);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection) { CommandTimeout = 30 };
        await command.ExecuteNonQueryAsync();
    }

    private static void AssertDifference(IReadOnlyList<string> differences, string path) =>
        Assert.True(
            differences.Any(difference =>
                difference.StartsWith(path + ":", StringComparison.Ordinal)
            ),
            $"Missing drift path '{path}'. Actual differences:{Environment.NewLine}{string.Join(Environment.NewLine, differences)}"
        );

    private static (string Catalog, string Manifest) FindSchemaPaths()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var catalog = Path.Combine(
                directory.FullName,
                "docs",
                "architecture",
                "schema",
                "catalog.json"
            );
            var manifest = Path.Combine(
                directory.FullName,
                "server",
                "src",
                "BrewBotApp.Infrastructure",
                "Persistence",
                "navigation-manifest.json"
            );
            if (File.Exists(catalog) && File.Exists(manifest))
            {
                return (catalog, manifest);
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            "The repository schema catalog and mapping manifest could not be located."
        );
    }
}
