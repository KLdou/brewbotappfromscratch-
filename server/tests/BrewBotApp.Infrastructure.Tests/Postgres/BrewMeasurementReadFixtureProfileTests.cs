using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Npgsql;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewMeasurementReadFixtureProfileTests
{
    private const string profileId = "brew-measurement-v1";
    private const string manifestName = "brew-measurement-fixtures.manifest.json";
    private const string predecessorId = "brew-session-detail-v1";
    private const string predecessorManifestName = "brew-session-detail-fixtures.manifest.json";
    private const string predecessorArchive =
        "brew-session-detail-fixtures.pre-measurement.manifest.json";
    private const string predecessorArchiveSha256 =
        "5a003ce9022cc28a4b43a62f651898ae613fc1c264eb90e634597fa4c72b0312";
    private const string schemaSha =
        "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b";
    private const string v1MigrationSourceSha256 =
        "b7f28b204ae12a3955d6296b5783777312a6ac81de9f4129f3cefb060aec3892";
    private const string currentMigrationSourceSha256 =
        "6ea518a5729433d3ebdbf25e2ffd2fb0b11abad23fe6d4a4af15a97c43ee2919";
    private const string expectedAggregateDataSha =
        "ea1ea896af7f25f9d47515c43242a37ed977830c007d7d662713ed9ab89ee53a";

    private static readonly string[] expectedTableNames =
    [
        "app_user",
        "beer_style",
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
        "canonical_ingredient",
        "domain_operation",
        "equipment",
        "equipment_power",
        "inventory_item",
        "inventory_reservation",
        "measurement_correction",
        "measurement_device",
        "measurement_revision",
        "recipe",
        "recipe_ingredient",
        "recipe_step",
        "recipe_version",
        "water_profile",
    ];

    private static readonly ReadTableManifest[] expectedReviewedTables =
    [
        new(
            "brew_measurement",
            10,
            "666304884b026710fe4c908df68419229a673ce7c0d489ad2156a546585ac05a"
        ),
        new(
            "brew_measurement_selection",
            3,
            "1d13fed1be8782a3d73edd5abaedd0c0e4ec49aa62a5c7aa50d48ae89e17ee00"
        ),
        new(
            "domain_operation",
            22,
            "e7db69f57dcce625d50e8fc53df6b6121776663dcd52494ebdc28ae3b472376b"
        ),
        new(
            "measurement_correction",
            4,
            "861efb3ec8df378fb24cacf33d99c96fe04881b77a9349162a0cf44c0f1bf4c1"
        ),
        new(
            "measurement_revision",
            11,
            "b707ff734f4e40a78e9bd8a9bbf7fead84060913036e46dd5decc6f1e1feb589"
        ),
    ];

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
        "Fixtures/Reads/BrewMeasurementFixtureData.cs",
        "Fixtures/Reads/BrewMeasurementFixtureEncoder.cs",
        "Fixtures/Reads/BrewMeasurementFixtureProfileData.cs",
        "Postgres/Reads/BrewMeasurementFixtureQueries.cs",
        "Postgres/Reads/BrewMeasurementReadFixtureProfile.cs",
    ];

    [Fact]
    public void New_profile_has_exact_id_filename_and_preserves_earlier_registrations()
    {
        Assert.Equal(profileId, ReadFixtureProfiles.BrewMeasurementId);
        Assert.Equal(profileId, MeasurementProfile().Id);
        Assert.Equal(manifestName, ReadFixtureProfiles.GetManifestFileName(profileId));
        Assert.Equal("baseline-v1", ReadFixtureProfiles.Resolve().Id);
        Assert.Equal("read-fixtures.manifest.json", ReadFixtureProfiles.GetManifestFileName());
        Assert.Equal("brew-plan-v1", ReadFixtureProfiles.Resolve("brew-plan-v1").Id);
        Assert.Equal(
            "brew-plan-fixtures.manifest.json",
            ReadFixtureProfiles.GetManifestFileName("brew-plan-v1")
        );
        Assert.Equal(
            "brew-plan-resources-v1",
            ReadFixtureProfiles.Resolve("brew-plan-resources-v1").Id
        );
        Assert.Equal(
            "brew-plan-resources-fixtures.manifest.json",
            ReadFixtureProfiles.GetManifestFileName("brew-plan-resources-v1")
        );
        Assert.Equal(predecessorId, ReadFixtureProfiles.Resolve(predecessorId).Id);
        Assert.Equal(
            predecessorManifestName,
            ReadFixtureProfiles.GetManifestFileName(predecessorId)
        );
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("BREW-MEASUREMENT-V1")]
    [InlineData(" brew-measurement-v1 ")]
    [InlineData("brew-measurement-v1 ")]
    [InlineData(" brew-measurement-v1")]
    [InlineData("brew-measurement-v2")]
    [InlineData("../brew-measurement-v1")]
    public void Noncanonical_profile_values_fail_closed(string choice)
    {
        Assert.Throws<InvalidOperationException>(() => ReadFixtureProfiles.Resolve(choice));
        Assert.Throws<InvalidOperationException>(() =>
            ReadFixtureProfiles.GetManifestFileName(choice)
        );
        Assert.Throws<InvalidOperationException>(() =>
            ReadFixtureProfiles.GenerateExpectedManifest(choice)
        );
    }

    [Fact]
    public void Fixed_manifest_matches_all_29_tables_reviewed_tuples_and_bundled_assets()
    {
        var profile = MeasurementProfile();
        var baseline = ReadDatabaseManifest.LoadDefault();
        var expected = ReadFixtureProfiles.GenerateExpectedManifest(profileId);
        var predecessor = ReadDatabaseManifest.FromJson(
            File.ReadAllText(FixturePath(predecessorManifestName))
        );

        Assert.Equal(1, expected.ManifestVersion);
        Assert.Equal(schemaSha, expected.SchemaSha256);
        Assert.Equal(baseline.Migrations, expected.Migrations);
        Assert.Equal(baseline.MigrationSourceSha256, expected.MigrationSourceSha256);
        Assert.Equal(29, expected.Tables.Count);
        Assert.Equal(expectedTableNames, expected.Tables.Select(t => t.TableName).ToArray());

        var expectedByName = expected.Tables.ToDictionary(t => t.TableName, StringComparer.Ordinal);
        foreach (var table in predecessor.Tables.Where(t => t.TableName != "domain_operation"))
        {
            Assert.True(
                expectedByName.TryGetValue(table.TableName, out var actual),
                $"Missing table '{table.TableName}'."
            );
            Assert.Equal(table, actual);
        }

        foreach (var reviewed in expectedReviewedTables)
        {
            Assert.True(
                expectedByName.TryGetValue(reviewed.TableName, out var actual),
                $"Missing reviewed table '{reviewed.TableName}'."
            );
            Assert.Equal(reviewed, actual);
        }

        Assert.Equal(expectedAggregateDataSha, expected.FixtureSha256);
        Assert.Equal(
            expectedAggregateDataSha,
            ReadDatabaseManifest.ComputeFixtureSha256(expected.Tables)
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
    public async Task Candidate_manifest_regenerates_byte_for_byte_from_current_source()
    {
        var directory = Path.Combine(
            Root(),
            ".artifacts",
            "prep-measure-get-01c",
            "regeneration-tests",
            Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(directory);
        var isolatedOutput = Path.Combine(directory, manifestName);
        try
        {
            var result = await RunGeneratorAsync(isolatedOutput, profileId);
            Assert.Equal(0, result.ExitCode);
            Assert.Equal(
                File.ReadAllBytes(FixturePath(manifestName)),
                File.ReadAllBytes(isolatedOutput)
            );
            Assert.Equal(
                ReadFixtureProfiles.GenerateExpectedManifest(profileId).ToJson(),
                File.ReadAllText(FixturePath(manifestName))
            );
        }
        finally
        {
            if (File.Exists(isolatedOutput))
            {
                File.Delete(isolatedOutput);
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

    [Fact]
    public void Current_manifest_preserves_observed_drift_and_requires_explicit_inputs()
    {
        var profile = MeasurementProfile();
        var expected = profile.LoadExpectedManifest();
        var changed = expected
            .Tables.Select(table =>
                table.TableName == "measurement_revision"
                    ? table with
                    {
                        RowCount = 9,
                        ContentSha256 = new string('a', 64),
                    }
                    : table
            )
            .ToArray();
        var customSchema = new string('c', 64);
        string[] customMigrations =
        [
            "20261007192548_InitialFullSchema",
            "20261201000000_SyntheticCheck",
        ];
        var observed = profile.CreateCurrentManifest(customSchema, customMigrations, changed);

        Assert.Equal(changed, observed.Tables);
        Assert.Equal(ReadDatabaseManifest.ComputeFixtureSha256(changed), observed.FixtureSha256);
        Assert.Equal(customSchema, observed.SchemaSha256);
        Assert.Equal(customMigrations, observed.Migrations);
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
    public void Fingerprint_frames_the_full_23_file_source_closure()
    {
        _ = MeasurementProfile();
        var baseline = ReadDatabaseManifest.LoadDefault();
        var support = Path.Combine(Root(), "server", "tests", "BrewBotApp.TestSupport");
        var fileHashes = sources
            .Order(StringComparer.Ordinal)
            .Select(relative =>
                (Path: relative, Hash: Hash(File.ReadAllBytes(Path.Combine(support, relative))))
            )
            .ToArray();

        Assert.Equal(23, fileHashes.Length);

        var fields = new List<object?> { profileId, baseline.FixtureSourceSha256 };
        foreach (var entry in fileHashes)
        {
            fields.Add(entry.Path);
            fields.Add(entry.Hash);
        }

        var expected = Hash(
            Encoding.UTF8.GetBytes(DeterministicRowEncoder.EncodeRow(fields.ToArray()))
        );
        var actual = ReadFixtureProfiles.GenerateExpectedManifest(profileId).FixtureSourceSha256;
        Assert.Equal(expected, actual);

        for (var omittedIndex = 0; omittedIndex < fileHashes.Length; omittedIndex++)
        {
            var omittedFields = new List<object?> { profileId, baseline.FixtureSourceSha256 };
            for (var index = 0; index < fileHashes.Length; index++)
            {
                if (index == omittedIndex)
                {
                    continue;
                }
                omittedFields.Add(fileHashes[index].Path);
                omittedFields.Add(fileHashes[index].Hash);
            }

            var omittedHash = Hash(
                Encoding.UTF8.GetBytes(DeterministicRowEncoder.EncodeRow(omittedFields.ToArray()))
            );
            Assert.NotEqual(actual, omittedHash);
        }
    }

    [Theory]
    [InlineData(
        "brew-plan-v1",
        "5f890339080388cb32a9ed33ae826fd6aa86ca65d252e06d69faf53e5618343a",
        "1a694849f3992530d9108e3114bf0cc99c64e0f667438941429584e6de74f02a",
        "885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189"
    )]
    [InlineData(
        "brew-plan-resources-v1",
        "62aa3f0562ba4fb33a00b47dc9cabc25ef10e6fa890a0dfc6bd78ed6dc1223b1",
        "db7a59110377fcb13a3e17b8c08e82ff450fb6cc65ad85d5452634ca132a2acf",
        "a3911c7e96d325e781cc95c1e277951673c25c45ebd4b1cc238497bc0d7f5367"
    )]
    [InlineData(
        predecessorId,
        "b9a3e04e55bbb684dd677157ccaf3bbd7d55191211833aaf37e8293d84667f28",
        predecessorArchiveSha256,
        "60d0ce8119aa3a02241e1a0522ab97671d063191c421dd72cbe7aee451c42b6c"
    )]
    public void Earlier_manifest_changes_only_the_source_hash_and_archive_is_preserved(
        string oldProfile,
        string oldSourceHash,
        string originalFileHash,
        string expectedDataHash
    )
    {
        var archivePath = FixturePath(predecessorArchive);
        Assert.True(File.Exists(archivePath), $"Missing predecessor archive '{archivePath}'.");
        Assert.Equal(predecessorArchiveSha256, Hash(File.ReadAllBytes(archivePath)));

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
            Assert.Equal(File.ReadAllBytes(archivePath), previous);
        }
    }

    [Fact]
    public async Task Cancellation_precedes_null_connection_guard_without_database_access()
    {
        var profile = MeasurementProfile();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            profile.ComputeLiveTableManifestsAsync(null!, cancelled.Token)
        );
        await using var unconfiguredConnection = new NpgsqlConnection();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            profile.ComputeLiveTableManifestsAsync(unconfiguredConnection, cancelled.Token)
        );
        var nullError = await Assert.ThrowsAsync<ArgumentNullException>(() =>
            profile.ComputeLiveTableManifestsAsync(null!)
        );
        Assert.Equal("connection", nullError.ParamName);
    }

    [Fact]
    public async Task Synthetic_settings_publish_and_load_the_exact_candidate_profile()
    {
        _ = MeasurementProfile();
        var directory = Path.Combine(
            Root(),
            ".artifacts",
            "prep-measure-get-01c",
            "profile-settings",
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
                "BREWBOT_TEST_READ_FIXTURE_PROFILE=\"brew-measurement-v1\"\n",
                File.ReadAllText(path),
                StringComparison.Ordinal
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

    private static IReadFixtureProfile MeasurementProfile()
    {
        IReadFixtureProfile? profile = null;
        Assert.Null(Record.Exception(() => profile = ReadFixtureProfiles.Resolve(profileId)));
        return Assert.IsAssignableFrom<IReadFixtureProfile>(profile);
    }

    private static async Task<(int ExitCode, string Output)> RunGeneratorAsync(
        string target,
        string profile
    )
    {
        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add(typeof(ReadFixtureProfiles).Assembly.Location);
        start.ArgumentList.Add("generate-manifest");
        start.ArgumentList.Add(target);
        start.ArgumentList.Add("--fixture-profile");
        start.ArgumentList.Add(profile);
        using var process =
            Process.Start(start)
            ?? throw new InvalidOperationException("Could not start manifest generator.");
        try
        {
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await process.WaitForExitAsync(deadline.Token);
            return (process.ExitCode, await output + await error);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }
        }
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
