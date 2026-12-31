using System.Diagnostics;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.TestSupport.Postgres;
using BrewBotApp.TestSupport.Schema;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Npgsql;

namespace BrewBotApp.Postgres.IntegrationTests.Schema;

public sealed class FullSchemaTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper output;

    public FullSchemaTests(Xunit.Abstractions.ITestOutputHelper output) => this.output = output;

    [Fact]
    public async Task Owned_postgresql18_database_migrates_and_matches_independent_source_ddl()
    {
        var stopwatch = Stopwatch.StartNew();
        var settings = TestDatabaseSettings.Load();
        var runId = Environment.GetEnvironmentVariable("BREWBOT_TEST_RUN_ID");
        if (!Guid.TryParseExact(runId, "N", out _))
        {
            throw new InvalidOperationException(
                "BREWBOT_TEST_RUN_ID must be set by the owned-database runner."
            );
        }

        await using var lease = await OwnedDatabaseLease.CreateAsync(settings, runId!);
        var catalogPath = Path.Combine(
            FindRepoRoot(),
            "docs",
            "architecture",
            "schema",
            "catalog.json"
        );
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(
                lease.MigrationDataSource,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")
            )
            .Options;

        await using (
            var maintenanceGate = await OwnedDatabaseMaintenanceGate.AcquireAsync(
                lease.ServerIdentity
            )
        )
        {
            var maintenanceTimer = Stopwatch.StartNew();
            try
            {
                await using (var context = new BrewBotDbContext(options))
                {
                    await context.Database.MigrateAsync();
                }

                await GrantRuntimeDmlAsync(lease.MigrationDataSource, lease.RoleName);
                OwnedDatabaseDiagnostics.Record(
                    "schema_test_maintenance",
                    "migration_and_runtime_grants",
                    "succeeded",
                    maintenanceTimer.Elapsed
                );
            }
            catch (Exception exception)
            {
                OwnedDatabaseDiagnostics.Record(
                    "schema_test_maintenance",
                    "migration_and_runtime_grants",
                    "failed",
                    maintenanceTimer.Elapsed,
                    exception
                );
                throw;
            }
        }

        var appliedMigrations = await ReadMigrationIdsAsync(lease.MigrationDataSource);
        Assert.Equal(
            new[]
            {
                "20261007192548_InitialFullSchema",
                "20261215090725_ActualResultInputs",
                "20261229113734_SessionReminderSteps",
                "20261230194522_TelegramReplyOutbox",
                "20261231040645_AiQuotaReservation",
                "20261231085617_InventoryReceiptJournal",
                "20261231103857_TelegramReceiptOutboxLink",
            },
            appliedMigrations
        );
        var migrationId = appliedMigrations[^1];
        await AssertRuntimePrivilegesAsync(lease.RuntimeDataSource, lease.RoleName);
        using var metadataContext = new BrewBotDbContext(options);
        var manifestPath = Path.Combine(
            FindRepoRoot(),
            "server",
            "src",
            "BrewBotApp.Infrastructure",
            "Persistence",
            "navigation-manifest.json"
        );
        var result = await SchemaCatalogVerifier.VerifyAsync(
            lease.MigrationDataSource,
            lease.LeaseId,
            catalogPath,
            manifestPath,
            metadataContext.GetService<IDesignTimeModel>().Model,
            migrationId: migrationId,
            expectedServerIdentity: lease.ServerIdentity,
            evidenceDirectory: Environment.GetEnvironmentVariable(
                "BREWBOT_TEST_SCHEMA_EVIDENCE_DIR"
            )
        );
        Assert.True(result.IsMatch, string.Join(Environment.NewLine, result.Differences));
        Assert.Equal(
            18,
            int.Parse(
                result.ServerVersion.Split('.')[0],
                System.Globalization.CultureInfo.InvariantCulture
            )
        );
        Assert.Equal("20261231103857_TelegramReceiptOutboxLink", result.MigrationId);
        Assert.Equal(78, result.TableCount);
        Assert.Equal(1152, result.ColumnCount);
        Assert.Equal(245, result.ForeignKeyCount);
        Assert.Equal(141, result.UniqueConstraintCount);
        Assert.Equal(389, result.IndexCount);
        Assert.Equal(697, result.CheckConstraintCount);
        Assert.Matches("^[0-9a-f]{64}$", result.ReferenceStructuralSha256);
        Assert.Equal(result.ReferenceStructuralSha256, result.LiveStructuralSha256);
        Assert.Matches("^[0-9a-f]{64}$", result.EfExpectedStructuralSha256);
        Assert.Equal(result.EfExpectedStructuralSha256, result.EfActualStructuralSha256);
        Assert.Empty(result.EfDifferences);
        stopwatch.Stop();
        this.output.WriteLine(
            $"Schema gate: PostgreSQL {result.ServerVersion}; Npgsql {result.ProviderVersion}; migration {migrationId}"
        );
        this.output.WriteLine(
            $"Schema counts: {result.TableCount} tables, {result.ColumnCount} columns, {result.ForeignKeyCount} FKs, {result.UniqueConstraintCount} extra UQs, {result.IndexCount} total indexes, {result.CheckConstraintCount} CHECKs"
        );
        this.output.WriteLine(
            $"Structural SHA-256: {result.LiveStructuralSha256}; gate elapsed: {stopwatch.Elapsed.TotalSeconds:F3}s; DB/role identity: {lease.DatabaseName}/{lease.RoleName}"
        );
    }

    private static async Task GrantRuntimeDmlAsync(
        NpgsqlDataSource migrationDataSource,
        string runtimeRole
    )
    {
        var role = QuoteIdentifier(runtimeRole);
        await using var connection = await migrationDataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            $"GRANT USAGE ON SCHEMA brew TO {role}; GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA brew TO {role};",
            connection
        );
        await command.ExecuteNonQueryAsync();
    }

    private static async Task AssertRuntimePrivilegesAsync(
        NpgsqlDataSource runtimeDataSource,
        string expectedRole
    )
    {
        await using var connection = await runtimeDataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT current_user,
                   has_schema_privilege(current_user, 'brew', 'USAGE'),
                   has_schema_privilege(current_user, 'brew', 'CREATE'),
                   has_table_privilege(current_user, 'public."__EFMigrationsHistory"', 'SELECT'),
                   has_table_privilege(current_user, 'brew.app_user', 'SELECT'),
                   has_table_privilege(current_user, 'brew.app_user', 'INSERT'),
                   has_table_privilege(current_user, 'brew.app_user', 'UPDATE'),
                   has_table_privilege(current_user, 'brew.app_user', 'DELETE')
            """,
            connection
        );
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(expectedRole, reader.GetString(0));
        Assert.True(reader.GetBoolean(1));
        Assert.False(reader.GetBoolean(2));
        Assert.False(reader.GetBoolean(3));
        Assert.True(reader.GetBoolean(4));
        Assert.True(reader.GetBoolean(5));
        Assert.True(reader.GetBoolean(6));
        Assert.True(reader.GetBoolean(7));
    }

    private static async Task<string[]> ReadMigrationIdsAsync(NpgsqlDataSource migrationDataSource)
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

        if (ids.Count == 0)
        {
            throw new InvalidOperationException("The owned database has no applied EF migration.");
        }

        return ids.ToArray();
    }

    private static string QuoteIdentifier(string value) =>
        "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (
                Directory.Exists(Path.Combine(directory.FullName, "docs", "architecture", "schema"))
            )
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }
        throw new InvalidOperationException("The repository root could not be located.");
    }
}
