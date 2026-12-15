using System.Security.Cryptography;
using System.Text;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewPlanResourcesFixtureProfileTests
{
    private const string profileId = "brew-plan-resources-v1";
    private const string snapshotName = "brew-plan-resources-fixtures.manifest.json";
    private const string predecessorName = "brew-plan-fixtures.pre-resources.manifest.json";
    private const string v1MigrationSourceSha256 =
        "b7f28b204ae12a3955d6296b5783777312a6ac81de9f4129f3cefb060aec3892";
    private const string currentMigrationSourceSha256 =
        "6ea518a5729433d3ebdbf25e2ffd2fb0b11abad23fe6d4a4af15a97c43ee2919";
    private static readonly string[] sourcePaths =
    [
        "Fixtures/Reads/BrewPlanFixtureIds.cs",
        "Fixtures/Reads/BrewPlanReadFixtureData.cs",
        "Fixtures/Reads/BrewPlanFixtureProfileData.cs",
        "Fixtures/Reads/DeterministicRowEncoder.cs",
        "Postgres/Reads/ReadFixtureProfiles.cs",
        "Postgres/Reads/BrewPlanReadFixtureProfile.cs",
        "Postgres/Reads/BrewPlanFixtureQueries.cs",
        "Postgres/Reads/ReadFixtureProfileSourceFingerprint.cs",
        "Fixtures/Reads/BrewPlanResourcesFixtureIds.cs",
        "Fixtures/Reads/BrewPlanResourcesFixtureData.cs",
        "Fixtures/Reads/BrewPlanResourcesFixtureProfileData.cs",
        "Postgres/Reads/BrewPlanResourcesFixtureQueries.cs",
        "Postgres/Reads/BrewPlanResourcesReadFixtureProfile.cs",
    ];

    [Fact]
    public void Closed_resource_profile_has_its_own_id_and_snapshot()
    {
        Assert.Equal(profileId, Profile().Id);
        Assert.Equal(snapshotName, ReadFixtureProfiles.GetManifestFileName(profileId));
    }

    [Fact]
    public void Default_and_existing_profile_names_are_preserved()
    {
        Assert.Equal("baseline-v1", ReadFixtureProfiles.Resolve().Id);
        Assert.Equal("read-fixtures.manifest.json", ReadFixtureProfiles.GetManifestFileName());
        Assert.Equal("brew-plan-v1", ReadFixtureProfiles.Resolve("brew-plan-v1").Id);
        Assert.Equal(
            "brew-plan-fixtures.manifest.json",
            ReadFixtureProfiles.GetManifestFileName("brew-plan-v1")
        );
    }

    [Fact]
    public void Resource_manifest_contains_exact_combined_facts_and_unchanged_schema_provenance()
    {
        _ = Profile();
        var current = ReadFixtureProfiles.GenerateExpectedManifest(profileId);
        var baseline = ReadDatabaseManifest.LoadDefault();
        Assert.Equal(1, current.ManifestVersion);
        Assert.Equal(22, current.Tables.Count);
        Assert.Equal(BrewPlanResourcesFixtureProfileData.ComputeTableManifests(), current.Tables);
        Assert.Equal(
            ReadDatabaseManifest.ComputeFixtureSha256(current.Tables),
            current.FixtureSha256
        );
        Assert.Equal(baseline.SchemaSha256, current.SchemaSha256);
        Assert.Equal(baseline.Migrations, current.Migrations);
        Assert.Equal(baseline.MigrationSourceSha256, current.MigrationSourceSha256);
        Assert.True(current.Matches(Profile().LoadExpectedManifest(), out var reason), reason);
    }

    [Fact]
    public void Current_manifest_uses_supplied_table_facts_rather_than_reading_a_golden_answer()
    {
        var profile = Profile();
        var expected = ReadFixtureProfiles.GenerateExpectedManifest(profileId);
        var changed = expected
            .Tables.Select(table =>
                table.TableName == "brew_plan_water"
                    ? table with
                    {
                        RowCount = 99,
                        ContentSha256 = new string('a', 64),
                    }
                    : table
            )
            .ToArray();
        var actual = profile.CreateCurrentManifest(
            expected.SchemaSha256,
            expected.Migrations,
            changed
        );
        Assert.Equal(changed, actual.Tables);
        Assert.Equal(ReadDatabaseManifest.ComputeFixtureSha256(changed), actual.FixtureSha256);
        Assert.NotEqual(expected.FixtureSha256, actual.FixtureSha256);
        Assert.False(expected.Matches(actual, out _));
    }

    [Fact]
    public void Existing_v1_changes_only_source_provenance_and_preserves_exact_predecessor_evidence()
    {
        var bytes = File.ReadAllBytes(FixturePath(predecessorName));
        Assert.Equal(
            "e8829b127456891fc5e8553c5ed6dce98515307d51f97d318fb29619a1da8f13",
            Hash(bytes)
        );
        var old = ReadDatabaseManifest.FromJson(Encoding.UTF8.GetString(bytes));
        var current = ReadFixtureProfiles.Resolve("brew-plan-v1").LoadExpectedManifest();
        Assert.Equal(
            "885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189",
            current.FixtureSha256
        );
        Assert.Equal(18, current.Tables.Count);
        Assert.NotEqual(old.FixtureSourceSha256, current.FixtureSourceSha256);
        Assert.Equal(v1MigrationSourceSha256, old.MigrationSourceSha256);
        Assert.Equal(currentMigrationSourceSha256, current.MigrationSourceSha256);
        Assert.NotEqual(old.MigrationSourceSha256, current.MigrationSourceSha256);
        Assert.True(
            (
                old with
                {
                    FixtureSourceSha256 = current.FixtureSourceSha256,
                    MigrationSourceSha256 = current.MigrationSourceSha256,
                }
            ).Matches(current, out var reason),
            reason
        );
    }

    [Fact]
    public void Resource_source_fingerprint_covers_the_complete_reviewed_source_closure()
    {
        _ = Profile();
        var baseline = ReadDatabaseManifest.LoadDefault();
        var fields = new List<object?> { profileId, baseline.FixtureSourceSha256 };
        var supportRoot = Path.Combine(Root(), "server", "tests", "BrewBotApp.TestSupport");
        foreach (var relative in sourcePaths.Order(StringComparer.Ordinal))
        {
            fields.Add(relative);
            fields.Add(Hash(File.ReadAllBytes(Path.Combine(supportRoot, relative))));
        }
        var expected = Hash(
            Encoding.UTF8.GetBytes(DeterministicRowEncoder.EncodeRow(fields.ToArray()))
        );
        Assert.Equal(
            expected,
            ReadFixtureProfiles.GenerateExpectedManifest(profileId).FixtureSourceSha256
        );
    }

    [Fact]
    public async Task Cancellation_precedes_null_live_connection_validation()
    {
        var profile = Profile();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            profile.ComputeLiveTableManifestsAsync(null!, cancelled.Token)
        );
    }

    [Fact]
    public async Task Null_live_connection_is_rejected_without_database_access()
    {
        var profile = Profile();
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            profile.ComputeLiveTableManifestsAsync(null!)
        );
    }

    [Fact]
    public void Null_manifest_inputs_have_explicit_argument_errors()
    {
        var profile = Profile();
        var baseline = ReadDatabaseManifest.LoadDefault();
        Assert.Throws<ArgumentNullException>(() =>
            profile.CreateCurrentManifest(null!, baseline.Migrations, baseline.Tables)
        );
        Assert.Throws<ArgumentNullException>(() =>
            profile.CreateCurrentManifest(baseline.SchemaSha256, null!, baseline.Tables)
        );
        Assert.Throws<ArgumentNullException>(() =>
            profile.CreateCurrentManifest(baseline.SchemaSha256, baseline.Migrations, null!)
        );
    }

    [Theory]
    [InlineData("BREW-PLAN-RESOURCES-V1")]
    [InlineData(" brew-plan-resources-v1 ")]
    [InlineData("brew-plan-resources-v2")]
    [InlineData("../brew-plan-resources-v1")]
    public void Unknown_resource_profile_variants_fail_closed(string input) =>
        Assert.Throws<InvalidOperationException>(() => ReadFixtureProfiles.Resolve(input));

    [Fact]
    public async Task Synthetic_settings_roundtrip_preserves_the_selected_resource_profile()
    {
        _ = Profile();
        var directory = Path.Combine(
            Root(),
            ".artifacts",
            "plan-resources-profile-settings",
            Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, ".env.get-tests.local");
        try
        {
            const string generation = "0123456789abcdef0123456789abcdef";
            const string connection =
                "Host=synthetic;Database=bbget_0123456789abcdef0123456789abcdef;Username=bbgetr_0123456789abcdef0123456789abcdef;Password=synthetic";
            await ReadSettingsPublisher.PublishAsync(
                path,
                connection,
                generation,
                11,
                22,
                "1234",
                new string('a', 48),
                fixtureProfileId: profileId
            );
            Assert.Contains(
                "BREWBOT_TEST_READ_FIXTURE_PROFILE=\"brew-plan-resources-v1\"\n",
                File.ReadAllText(path),
                StringComparison.Ordinal
            );
            Assert.Equal(
                profileId,
                ReadTestDatabaseSettings.FromSources(null, null, path).FixtureProfileId
            );
            Assert.Equal(
                profileId,
                ReadTestDatabaseSettings
                    .Create(
                        connection,
                        generation,
                        11,
                        22,
                        "1234",
                        new string('a', 48),
                        fixtureProfileId: profileId
                    )
                    .FixtureProfileId
            );
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
            if (
                Directory.Exists(directory)
                && !Directory.EnumerateFileSystemEntries(directory).Any()
            )
            {
                Directory.Delete(directory);
            }
        }
    }

    private static IReadFixtureProfile Profile()
    {
        IReadFixtureProfile? profile = null;
        var error = Record.Exception(() => profile = ReadFixtureProfiles.Resolve(profileId));
        Assert.Null(error);
        return Assert.IsAssignableFrom<IReadFixtureProfile>(profile);
    }

    private static string FixturePath(string name) =>
        Path.Combine(
            Root(),
            "server",
            "tests",
            "BrewBotApp.TestSupport",
            "Fixtures",
            "Reads",
            name
        );

    private static string Hash(byte[] value) =>
        Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();

    private static string Root()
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
        throw new InvalidOperationException("Repository root is unavailable");
    }
}
