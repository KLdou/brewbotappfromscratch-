using System.Diagnostics;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.TestSupport.Postgres;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace BrewBotApp.RoundTrip.IntegrationTests.Postgres;

internal sealed class OwnedRoundTripDatabase : IAsyncDisposable
{
    private readonly OwnedDatabaseLease lease;

    private OwnedRoundTripDatabase(OwnedDatabaseLease lease)
    {
        this.lease = lease;
        RuntimeDataSource = lease.RuntimeDataSource;
        Options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(
                RuntimeDataSource,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")
            )
            .Options;
    }

    public NpgsqlDataSource RuntimeDataSource { get; }
    public DbContextOptions<BrewBotDbContext> Options { get; }

    public static async Task<OwnedRoundTripDatabase> CreateAsync()
    {
        var settings = TestDatabaseSettings.Load();
        var runId = Environment.GetEnvironmentVariable("BREWBOT_TEST_RUN_ID");
        if (!Guid.TryParseExact(runId, "N", out _))
        {
            throw new InvalidOperationException(
                "BREWBOT_TEST_RUN_ID must be set by the owned-database runner."
            );
        }

        OwnedDatabaseLease? lease = null;
        var stage = "owned_lease_create";
        var stageTimer = Stopwatch.StartNew();
        try
        {
            lease = await OwnedDatabaseLease.CreateAsync(settings, runId!);
            CompleteStage("owned_database_create", "ef_migration");

            await using (
                var maintenanceGate = await OwnedDatabaseMaintenanceGate.AcquireAsync(
                    lease.ServerIdentity
                )
            )
            {
                var maintenanceTimer = Stopwatch.StartNew();
                try
                {
                    var adminOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
                        .UseNpgsql(
                            lease.MigrationDataSource,
                            npgsql =>
                                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")
                        )
                        .Options;
                    await using (var admin = new BrewBotDbContext(adminOptions))
                    {
                        await admin.Database.MigrateAsync();
                    }
                    CompleteStage("ef_migration", "runtime_schema_grants");

                    await using (
                        var connection = await lease.MigrationDataSource.OpenConnectionAsync()
                    )
                    {
                        var quotedRole =
                            $"\"{lease.RoleName.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
                        await using var grant = new NpgsqlCommand(
                            $"GRANT USAGE ON SCHEMA brew TO {quotedRole}; GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA brew TO {quotedRole}; GRANT USAGE, SELECT, UPDATE ON ALL SEQUENCES IN SCHEMA brew TO {quotedRole};",
                            connection
                        );
                        await grant.ExecuteNonQueryAsync();
                    }
                    CompleteStage("runtime_schema_grants", "ready");
                    OwnedDatabaseDiagnostics.Record(
                        "roundtrip_maintenance",
                        "migration_and_runtime_grants",
                        "succeeded",
                        maintenanceTimer.Elapsed
                    );
                }
                catch (Exception exception)
                {
                    OwnedDatabaseDiagnostics.Record(
                        "roundtrip_maintenance",
                        "migration_and_runtime_grants",
                        "failed",
                        maintenanceTimer.Elapsed,
                        exception
                    );
                    throw;
                }
            }

            return new OwnedRoundTripDatabase(lease);
        }
        catch (Exception primary)
        {
            OwnedDatabaseDiagnostics.Record(
                "roundtrip_provisioning",
                stage,
                "failed",
                stageTimer.Elapsed,
                primary
            );
            if (lease is not null)
            {
                var cleanupTimer = Stopwatch.StartNew();
                try
                {
                    await lease.DisposeAsync();
                    OwnedDatabaseDiagnostics.Record(
                        "roundtrip_provisioning_cleanup",
                        "lease_dispose",
                        "succeeded",
                        cleanupTimer.Elapsed
                    );
                }
                catch (Exception cleanupFailure)
                {
                    OwnedDatabaseDiagnostics.AttachCleanupFindings(primary, cleanupFailure);
                    OwnedDatabaseDiagnostics.Record(
                        "roundtrip_provisioning_cleanup",
                        "lease_dispose",
                        "failed",
                        cleanupTimer.Elapsed,
                        cleanupFailure
                    );
                }
            }

            throw;
        }

        void CompleteStage(string completedStage, string nextStage)
        {
            OwnedDatabaseDiagnostics.Record(
                "roundtrip_provisioning",
                completedStage,
                "succeeded",
                stageTimer.Elapsed
            );
            stage = nextStage;
            stageTimer.Restart();
        }
    }

    public BrewBotDbContext CreateContext(TimeProvider? timeProvider = null) =>
        new(Options, timeProvider);

    public async Task AssertRuntimeIdentityAsync(
        BrewBotDbContext context,
        CancellationToken cancellationToken = default
    )
    {
        var connection = context.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await context.Database.OpenConnectionAsync(cancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT current_user";
        var currentUser = (string)(await command.ExecuteScalarAsync(cancellationToken))!;
        Assert.Equal(this.lease.RoleName, currentUser);
    }

    public ValueTask DisposeAsync() => this.lease.DisposeAsync();
}
