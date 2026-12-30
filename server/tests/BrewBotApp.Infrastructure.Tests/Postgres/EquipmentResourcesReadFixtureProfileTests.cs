using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.TestSupport;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class EquipmentResourcesReadFixtureProfileTests
{
    private const string profileId = "equipment-resources-v1";
    private const string manifestName = "equipment-resources-fixtures.manifest.json";
    private const string schemaSha =
        "3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8";

    private static readonly string[] expectedMigrations =
    [
        "20261007192548_InitialFullSchema",
        "20261215090725_ActualResultInputs",
    ];

    private static readonly string[] expectedTables =
    [
        "app_user",
        "beer_style",
        "brew_calculation",
        "brew_equipment_use",
        "brew_event",
        "brew_ingredient_usage",
        "brew_measurement",
        "brew_measurement_selection",
        "brew_plan",
        "brew_plan_equipment",
        "brew_plan_ingredient",
        "brew_plan_revision",
        "brew_plan_step",
        "brew_plan_water",
        "brew_plan_water_addition",
        "brew_session",
        "brew_session_step",
        "brew_usage_revision",
        "calculation_measurement_input",
        "calculation_usage_input",
        "canonical_ingredient",
        "domain_operation",
        "equipment",
        "equipment_power",
        "ingredient_reference",
        "inventory_item",
        "inventory_reservation",
        "inventory_transaction",
        "measurement_correction",
        "measurement_device",
        "measurement_revision",
        "recipe",
        "recipe_ingredient",
        "recipe_step",
        "recipe_version",
        "reservation_event",
        "usage_ledger_allocation",
        "user_settings",
        "water_profile",
    ];

    [Fact]
    public void Profile_is_registered_with_exact_id_and_manifest_filename()
    {
        var profile = ReadFixtureProfiles.Resolve(profileId);
        Assert.Equal(profileId, ReadFixtureProfiles.EquipmentResourcesId);
        Assert.Equal(profileId, profile.Id);
        Assert.Equal(manifestName, ReadFixtureProfiles.GetManifestFileName(profileId));
        Assert.Equal("baseline-v1", ReadFixtureProfiles.Resolve().Id);
        Assert.Equal("session-analysis-v1", ReadFixtureProfiles.Resolve("session-analysis-v1").Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("EQUIPMENT-RESOURCES-V1")]
    [InlineData(" equipment-resources-v1 ")]
    [InlineData("equipment-resources-v1 ")]
    [InlineData("unknown-profile-v9")]
    public void Unknown_blank_or_case_variant_profile_ids_are_rejected(string candidate)
    {
        Assert.Throws<InvalidOperationException>(() => ReadFixtureProfiles.Resolve(candidate));
    }

    [Fact]
    public void Generated_manifest_has_exact_39_tables_pinned_migrations_and_preserves_all_36_predecessors()
    {
        var generated = ReadFixtureProfiles.GenerateExpectedManifest(profileId);
        Assert.Equal(schemaSha, generated.SchemaSha256);
        Assert.Equal(expectedMigrations, generated.Migrations);
        Assert.Equal(39, generated.Tables.Count);
        Assert.Equal(expectedTables, generated.Tables.Select(t => t.TableName).ToArray());
        Assert.Matches("^[0-9a-f]{64}$", generated.FixtureSha256);
        Assert.Matches("^[0-9a-f]{64}$", generated.FixtureSourceSha256);
        Assert.Matches("^[0-9a-f]{64}$", generated.MigrationSourceSha256);

        var predecessor = ReadFixtureProfiles.GenerateExpectedManifest(
            ReadFixtureProfiles.SessionAnalysisId
        );
        Assert.Equal(36, predecessor.Tables.Count);
        foreach (var prevTable in predecessor.Tables)
        {
            var currentTable = Assert.Single(
                generated.Tables,
                t => t.TableName == prevTable.TableName
            );
            Assert.Equal(prevTable, currentTable);
        }

        Assert.Equal(
            2,
            Assert.Single(generated.Tables, t => t.TableName == "user_settings").RowCount
        );
        Assert.Equal(
            3,
            Assert.Single(generated.Tables, t => t.TableName == "brew_equipment_use").RowCount
        );
        Assert.Equal(
            3,
            Assert.Single(generated.Tables, t => t.TableName == "reservation_event").RowCount
        );
    }

    [Fact]
    public void Embedded_snapshot_loads_and_matches_generated_manifest()
    {
        var profile = ReadFixtureProfiles.Resolve(profileId);
        var loaded = profile.LoadExpectedManifest();
        var generated = ReadFixtureProfiles.GenerateExpectedManifest(profileId);
        Assert.True(loaded.Matches(generated, out var reason), reason);
    }

    [Fact]
    public void Manifest_generation_command_supports_profile_and_protects_other_manifests()
    {
        var tempDir = Path.Combine(
            Path.GetTempPath(),
            "brewbot-eq-res-manifest-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(tempDir);
        try
        {
            var validTarget = Path.Combine(tempDir, manifestName);
            var ok = ManifestGenerationCommand.Execute([
                "generate-manifest",
                "--fixture-profile",
                profileId,
                validTarget,
            ]);
            Assert.Equal(0, ok.ExitCode);
            Assert.True(File.Exists(validTarget));

            var generatedBytes = File.ReadAllBytes(validTarget);
            var trackedBytes = File.ReadAllBytes(TrackedFixturePath());
            Assert.False(
                generatedBytes.Length >= 3
                    && generatedBytes[0] == 0xEF
                    && generatedBytes[1] == 0xBB
                    && generatedBytes[2] == 0xBF
            );
            Assert.DoesNotContain((byte)'\r', generatedBytes);
            Assert.Contains((byte)'\n', generatedBytes);
            Assert.Equal(trackedBytes, generatedBytes);

            var parsed = ReadDatabaseManifest.FromJson(File.ReadAllText(validTarget));
            var expected = ReadFixtureProfiles.GenerateExpectedManifest(profileId);
            Assert.True(parsed.Matches(expected, out var reason), reason);

            var mismatched = ManifestGenerationCommand.Execute([
                "generate-manifest",
                "--fixture-profile",
                profileId,
                Path.Combine(tempDir, "session-analysis-fixtures.manifest.json"),
            ]);
            Assert.Equal(1, mismatched.ExitCode);

            var protectedTarget = ManifestGenerationCommand.Execute([
                "generate-manifest",
                "--fixture-profile",
                ReadFixtureProfiles.BaselineId,
                validTarget,
            ]);
            Assert.Equal(1, protectedTarget.ExitCode);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void Projection_queries_are_ordered_untracked_select_only_sql()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused")
            .Options;
        using var context = new BrewBotDbContext(options);

        var queries = new[]
        {
            EquipmentResourcesFixtureQueries.UserSettings(context).ToQueryString(),
            EquipmentResourcesFixtureQueries.BrewEquipmentUses(context).ToQueryString(),
            EquipmentResourcesFixtureQueries.ReservationEvents(context).ToQueryString(),
        };

        Assert.Contains("user_settings", queries[0], StringComparison.Ordinal);
        Assert.Contains("brew_equipment_use", queries[1], StringComparison.Ordinal);
        Assert.Contains("reservation_event", queries[2], StringComparison.Ordinal);

        foreach (var sql in queries)
        {
            Assert.StartsWith("SELECT ", sql.TrimStart(), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("ORDER BY", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("INSERT ", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("UPDATE ", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("DELETE ", sql, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Throws<ArgumentNullException>(() =>
            EquipmentResourcesFixtureQueries.UserSettings(null!)
        );
        Assert.Throws<ArgumentNullException>(() =>
            EquipmentResourcesFixtureQueries.BrewEquipmentUses(null!)
        );
        Assert.Throws<ArgumentNullException>(() =>
            EquipmentResourcesFixtureQueries.ReservationEvents(null!)
        );
    }

    [Fact]
    public async Task ComputeLiveTableManifestsAsync_validates_null_connection_and_cancellation()
    {
        var profile = ReadFixtureProfiles.Resolve(profileId);
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            profile.ComputeLiveTableManifestsAsync(null!)
        );

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            profile.ComputeLiveTableManifestsAsync(null!, cts.Token)
        );
    }

    private static string TrackedFixturePath() =>
        Path.Combine(
            FindRepositoryRoot(),
            "server",
            "tests",
            "BrewBotApp.TestSupport",
            "Fixtures",
            "Reads",
            manifestName
        );

    private static string FindRepositoryRoot()
    {
        for (
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            directory is not null;
            directory = directory.Parent
        )
        {
            if (File.Exists(Path.Combine(directory.FullName, "server", "BrewBotApp.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Repository root is unavailable.");
    }
}
