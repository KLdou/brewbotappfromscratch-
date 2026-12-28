using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres;
using BrewBotApp.TestSupport.Postgres.Reads;
using BrewBotApp.TestSupport.Schema;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Postgres.IntegrationTests.Schema;

public sealed class ReadProvisioningMigrationTests
{
    [Fact]
    public async Task Legacy_baseline_fresh_generation_applies_only_InitialFullSchema_seeds_cleanly_and_matches_manifest_fingerprints()
    {
        var settings = TestDatabaseSettings.Load();
        var runId = Environment.GetEnvironmentVariable("BREWBOT_TEST_RUN_ID");
        if (!Guid.TryParseExact(runId, "N", out _))
        {
            throw new InvalidOperationException(
                "BREWBOT_TEST_RUN_ID must be set by the owned-database runner."
            );
        }

        await using var lease = await OwnedDatabaseLease.CreateAsync(settings, runId!);
        var migrationOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(
                lease.MigrationDataSource,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")
            )
            .Options;

        var expectedManifest = ReadDatabaseManifest.LoadDefault();
        var profile = ReadFixtureProfiles.Resolve(ReadFixtureProfiles.BaselineId);

        await using (
            var maintenanceGate = await OwnedDatabaseMaintenanceGate.AcquireAsync(
                lease.ServerIdentity
            )
        )
        {
            await using var context = new BrewBotDbContext(migrationOptions);
            var plan = await ReadProvisioningMigrationTarget.ApplyFreshGenerationAsync(
                context,
                ReadFixtureProfiles.BaselineId,
                expectedManifest,
                hasCustomSeedAction: false
            );

            Assert.Equal(
                ReadProvisioningMigrationTarget.LegacyInitialMigrationId,
                plan.TargetMigration
            );
        }

        await using (var seedContext = new BrewBotDbContext(migrationOptions))
        {
            await ReadFixtureData.SeedAsync(seedContext);
        }

        await using var verifyContext = new BrewBotDbContext(migrationOptions);
        var applied = (await verifyContext.Database.GetAppliedMigrationsAsync())
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal([ReadProvisioningMigrationTarget.LegacyInitialMigrationId], applied);

        var snapshot = await PostgresCatalogExporter.ExportAsync(lease.MigrationDataSource, "brew");
        Assert.Equal(expectedManifest.SchemaSha256, snapshot.StructuralSha256);

        await using var connection = await lease.MigrationDataSource.OpenConnectionAsync();
        var liveTables = await profile.ComputeLiveTableManifestsAsync(connection);
        var liveManifest = profile.CreateCurrentManifest(
            snapshot.StructuralSha256,
            applied,
            liveTables
        );

        Assert.True(
            expectedManifest.Matches(liveManifest, out var driftReason),
            driftReason ?? "Expected live legacy baseline manifest to match."
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ReadProvisioningMigrationTarget.ApplyFreshGenerationAsync(
                verifyContext,
                ReadFixtureProfiles.BaselineId,
                expectedManifest,
                hasCustomSeedAction: false
            )
        );
    }
}
