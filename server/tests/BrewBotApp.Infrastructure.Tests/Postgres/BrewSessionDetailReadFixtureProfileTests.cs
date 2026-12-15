using System.Security.Cryptography;
using System.Text;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewSessionDetailReadFixtureProfileTests
{
    private const string profileId = "brew-session-detail-v1";
    private const string manifestName = "brew-session-detail-fixtures.manifest.json";
    private const string predecessorId = "brew-plan-resources-v1";
    private const string predecessorArchive =
        "brew-plan-resources-fixtures.pre-session-detail.manifest.json";
    private const string schemaSha =
        "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b";
    private const string v1MigrationSourceSha256 =
        "b7f28b204ae12a3955d6296b5783777312a6ac81de9f4129f3cefb060aec3892";
    private const string currentMigrationSourceSha256 =
        "6ea518a5729433d3ebdbf25e2ffd2fb0b11abad23fe6d4a4af15a97c43ee2919";
    private static readonly string[] sources =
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
        "Fixtures/Reads/BrewSessionDetailFixtureData.cs",
        "Fixtures/Reads/BrewSessionDetailFixtureEncoder.cs",
        "Fixtures/Reads/BrewSessionDetailFixtureProfileData.cs",
        "Postgres/Reads/BrewSessionDetailFixtureQueries.cs",
        "Postgres/Reads/BrewSessionDetailReadFixtureProfile.cs",
    ];

    [Fact]
    public void New_profile_has_a_distinct_exact_id_and_filename()
    {
        Assert.Equal(profileId, DetailProfile().Id);
        Assert.Equal(manifestName, ReadFixtureProfiles.GetManifestFileName(profileId));
        Assert.Equal("baseline-v1", ReadFixtureProfiles.Resolve().Id);
        Assert.Equal(
            "brew-plan-fixtures.manifest.json",
            ReadFixtureProfiles.GetManifestFileName("brew-plan-v1")
        );
        Assert.Equal(
            "brew-plan-resources-fixtures.manifest.json",
            ReadFixtureProfiles.GetManifestFileName(predecessorId)
        );
    }

    [Theory]
    [InlineData("BREW-SESSION-DETAIL-V1")]
    [InlineData(" brew-session-detail-v1 ")]
    [InlineData("brew-session-detail-v2")]
    [InlineData("")]
    public void Noncanonical_profile_values_fail_closed(string choice) =>
        Assert.Throws<InvalidOperationException>(() => ReadFixtureProfiles.Resolve(choice));

    [Fact]
    public void Fixed_manifest_matches_the_complete_deterministic_fixture_and_bundled_assets()
    {
        var profile = DetailProfile();
        var baseline = ReadDatabaseManifest.LoadDefault();
        var expected = ReadFixtureProfiles.GenerateExpectedManifest(profileId);
        Assert.Equal(1, expected.ManifestVersion);
        Assert.Equal(schemaSha, expected.SchemaSha256);
        Assert.Equal(baseline.Migrations, expected.Migrations);
        Assert.Equal(baseline.MigrationSourceSha256, expected.MigrationSourceSha256);
        Assert.Equal(25, expected.Tables.Count);
        Assert.Equal(BrewSessionDetailFixtureProfileData.ComputeTableManifests(), expected.Tables);
        Assert.Equal(
            ReadDatabaseManifest.ComputeFixtureSha256(expected.Tables),
            expected.FixtureSha256
        );
        Assert.True(expected.Matches(profile.LoadExpectedManifest(), out var problem), problem);
        Assert.Equal(
            File.ReadAllBytes(FixturePath(manifestName)),
            File.ReadAllBytes(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reads", manifestName)
            )
        );
        Assert.Equal(
            File.ReadAllBytes(FixturePath(predecessorArchive)),
            File.ReadAllBytes(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reads", predecessorArchive)
            )
        );
    }

    [Fact]
    public void Current_manifest_preserves_observed_drift_and_requires_explicit_inputs()
    {
        var profile = DetailProfile();
        var expected = profile.LoadExpectedManifest();
        var changed = expected
            .Tables.Select(table =>
                table.TableName == "brew_usage_revision"
                    ? table with
                    {
                        RowCount = 4,
                        ContentSha256 = new string('a', 64),
                    }
                    : table
            )
            .ToArray();
        var observed = profile.CreateCurrentManifest(
            expected.SchemaSha256,
            expected.Migrations,
            changed
        );

        Assert.Equal(changed, observed.Tables);
        Assert.Equal(ReadDatabaseManifest.ComputeFixtureSha256(changed), observed.FixtureSha256);
        Assert.False(expected.Matches(observed, out _));
        Assert.Throws<ArgumentNullException>(() =>
            profile.CreateCurrentManifest(null!, expected.Migrations, changed)
        );
        Assert.Throws<ArgumentNullException>(() =>
            profile.CreateCurrentManifest(expected.SchemaSha256, null!, changed)
        );
        Assert.Throws<ArgumentNullException>(() =>
            profile.CreateCurrentManifest(expected.SchemaSha256, expected.Migrations, null!)
        );
    }

    [Fact]
    public void Fingerprint_frames_the_full_reviewed_source_closure()
    {
        _ = DetailProfile();
        var baseline = ReadDatabaseManifest.LoadDefault();
        var support = Path.Combine(Root(), "server/tests/BrewBotApp.TestSupport");
        var fields = new List<object?> { profileId, baseline.FixtureSourceSha256 };
        foreach (var relative in sources.Order(StringComparer.Ordinal))
        {
            fields.Add(relative);
            fields.Add(Hash(File.ReadAllBytes(Path.Combine(support, relative))));
        }
        var expected = Hash(
            Encoding.UTF8.GetBytes(DeterministicRowEncoder.EncodeRow(fields.ToArray()))
        );
        Assert.Equal(
            expected,
            ReadFixtureProfiles.GenerateExpectedManifest(profileId).FixtureSourceSha256
        );
    }

    [Theory]
    [InlineData(
        "brew-plan-v1",
        "66061ffb68b900630e23645d1e8e6addc5a1ff58a8d670425362240ef0aa1b36",
        "b8e9b5f71145bbdd463e8e872872254d54426c6e67dfe1c35ea3b41dbc408ddf",
        "885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189"
    )]
    [InlineData(
        predecessorId,
        "76bebf6b82dbc962dcbe2bc7d7b726230d2276333433fb16eab2290363382471",
        "677c9f6f8e9c33a545780deec578af1791b5d2e087996e969be636439f9ef33e",
        "a3911c7e96d325e781cc95c1e277951673c25c45ebd4b1cc238497bc0d7f5367"
    )]
    public void Earlier_manifest_changes_only_the_source_hash(
        string oldProfile,
        string oldSourceHash,
        string originalFileHash,
        string expectedDataHash
    )
    {
        var name = ReadFixtureProfiles.GetManifestFileName(oldProfile);
        var current = ReadFixtureProfiles.Resolve(oldProfile).LoadExpectedManifest();
        var bytes = File.ReadAllBytes(FixturePath(name));
        Assert.NotEqual(oldSourceHash, current.FixtureSourceSha256);
        Assert.Equal(currentMigrationSourceSha256, current.MigrationSourceSha256);
        Assert.NotEqual(v1MigrationSourceSha256, current.MigrationSourceSha256);
        var previous = Encoding.UTF8.GetBytes(
            Encoding
                .UTF8.GetString(bytes)
                .Replace(current.FixtureSourceSha256, oldSourceHash, StringComparison.Ordinal)
                .Replace(
                    current.MigrationSourceSha256,
                    v1MigrationSourceSha256,
                    StringComparison.Ordinal
                )
        );

        Assert.Equal(originalFileHash, Hash(previous));
        Assert.Equal(expectedDataHash, current.FixtureSha256);
        Assert.Equal(schemaSha, current.SchemaSha256);
        if (oldProfile == predecessorId)
        {
            Assert.Equal(previous, File.ReadAllBytes(FixturePath(predecessorArchive)));
        }
    }

    [Fact]
    public async Task Cancellation_precedes_null_connection_guard_without_database_access()
    {
        var profile = DetailProfile();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            profile.ComputeLiveTableManifestsAsync(null!, cancelled.Token)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            profile.ComputeLiveTableManifestsAsync(null!)
        );
    }

    [Fact]
    public async Task Synthetic_settings_publish_and_load_the_exact_candidate_profile()
    {
        _ = DetailProfile();
        var directory = Path.Combine(
            Root(),
            ".artifacts",
            "brew-session-detail-profile-settings",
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
            var settings = ReadTestDatabaseSettings.FromSources(null, null, path);
            Assert.Equal(profileId, settings.FixtureProfileId);
            Assert.Equal(generation, settings.Generation);
            Assert.Equal(11u, settings.ExpectedDatabaseOid);
            Assert.Equal(22u, settings.ExpectedReaderRoleOid);
            Assert.Contains(
                "BREWBOT_TEST_READ_FIXTURE_PROFILE=\"brew-session-detail-v1\"\n",
                File.ReadAllText(path),
                StringComparison.Ordinal
            );
        }
        finally
        {
            File.Delete(path);
            if (!Directory.EnumerateFileSystemEntries(directory).Any())
            {
                Directory.Delete(directory);
            }
        }
    }

    private static IReadFixtureProfile DetailProfile()
    {
        IReadFixtureProfile? profile = null;
        Assert.Null(Record.Exception(() => profile = ReadFixtureProfiles.Resolve(profileId)));
        return Assert.IsAssignableFrom<IReadFixtureProfile>(profile);
    }

    private static string FixturePath(string name) =>
        Path.Combine(Root(), "server/tests/BrewBotApp.TestSupport/Fixtures/Reads", name);

    private static string Hash(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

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
        throw new InvalidOperationException("Repository root is unavailable.");
    }
}
