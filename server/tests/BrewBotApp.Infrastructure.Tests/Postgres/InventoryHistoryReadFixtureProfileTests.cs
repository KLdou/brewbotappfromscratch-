using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Npgsql;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class InventoryHistoryReadFixtureProfileTests
{
    private const string profileId = "inventory-history-v1";
    private const string manifestName = "inventory-history-fixtures.manifest.json";
    private const string predecessorId = "brew-measurement-v1";
    private const string predecessorManifestName = "brew-measurement-fixtures.manifest.json";
    private const string predecessorArchive =
        "brew-measurement-fixtures.pre-inventory-history.manifest.json";
    private const string predecessorArchiveSha256 =
        "d090321137eb4fde4d9299388e07040c0cb89c2fdd48dfebd2d63d475f175ad4";
    private const string schemaSha =
        "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b";
    private const string v1MigrationSourceSha256 =
        "b7f28b204ae12a3955d6296b5783777312a6ac81de9f4129f3cefb060aec3892";
    private const string currentMigrationSourceSha256 =
        "6ea518a5729433d3ebdbf25e2ffd2fb0b11abad23fe6d4a4af15a97c43ee2919";
    private const string expectedAggregateDataSha =
        "164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df";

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
        "inventory_transaction",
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
            "domain_operation",
            28,
            "803ebf825ed6ef4dc51056184291d54ace712050a35462dea832d1956faa5279"
        ),
        new(
            "inventory_transaction",
            6,
            "6b4f06cffcfc6069fc35a66ddb5b33c26764aa0f049afcd2f91203031ca62af1"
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
        "Fixtures/Reads/InventoryHistoryFixtureData.cs",
        "Fixtures/Reads/InventoryHistoryFixtureEncoder.cs",
        "Fixtures/Reads/InventoryHistoryFixtureProfileData.cs",
        "Postgres/Reads/InventoryHistoryFixtureQueries.cs",
        "Postgres/Reads/InventoryHistoryReadFixtureProfile.cs",
    ];

    [Fact]
    public void New_profile_has_exact_id_filename_and_preserves_earlier_registrations()
    {
        Assert.Equal(profileId, ReadFixtureProfiles.InventoryHistoryId);
        Assert.Equal(profileId, InventoryHistoryProfile().Id);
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
        Assert.Equal(
            "brew-session-detail-v1",
            ReadFixtureProfiles.Resolve("brew-session-detail-v1").Id
        );
        Assert.Equal(
            "brew-session-detail-fixtures.manifest.json",
            ReadFixtureProfiles.GetManifestFileName("brew-session-detail-v1")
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
    [InlineData("INVENTORY-HISTORY-V1")]
    [InlineData(" inventory-history-v1 ")]
    [InlineData("inventory-history-v1 ")]
    [InlineData(" inventory-history-v1")]
    [InlineData("inventory-history-v2")]
    [InlineData("../inventory-history-v1")]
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
    public void Fixed_manifest_matches_all_30_tables_reviewed_tuples_and_bundled_assets()
    {
        var profile = InventoryHistoryProfile();
        var baseline = ReadDatabaseManifest.LoadDefault();
        var expected = ReadFixtureProfiles.GenerateExpectedManifest(profileId);
        var predecessor = ReadDatabaseManifest.FromJson(
            File.ReadAllText(FixturePath(predecessorManifestName))
        );

        Assert.Equal(1, expected.ManifestVersion);
        Assert.Equal(schemaSha, expected.SchemaSha256);
        Assert.Equal(baseline.Migrations, expected.Migrations);
        Assert.Equal(baseline.MigrationSourceSha256, expected.MigrationSourceSha256);
        Assert.Equal(30, expected.Tables.Count);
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
            "inventory-history-profile-registration",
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
        var profile = InventoryHistoryProfile();
        var expected = profile.LoadExpectedManifest();
        var changed = expected
            .Tables.Select(table =>
                table.TableName == "inventory_transaction"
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
            "20261203000000_SyntheticCheck",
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
    public void Fingerprint_frames_the_full_28_file_source_closure()
    {
        _ = InventoryHistoryProfile();
        var baseline = ReadDatabaseManifest.LoadDefault();
        var support = Path.Combine(Root(), "server", "tests", "BrewBotApp.TestSupport");
        var fileHashes = sources
            .Order(StringComparer.Ordinal)
            .Select(relative =>
                (Path: relative, Hash: Hash(File.ReadAllBytes(Path.Combine(support, relative))))
            )
            .ToArray();

        Assert.Equal(28, fileHashes.Length);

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
        "7a1bfb7fdfe1c363f1b7d913a6cf22a56f634e684ecf7b934403ad40e5eb2966",
        "bed60bb029a491fd10b502560bf0a77dc799139143e162d6fe74acff541e8cfa",
        "885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189"
    )]
    [InlineData(
        "brew-plan-resources-v1",
        "12656b7662b71f5e8c9561a7a596154ca516fb5ce1fa68a9775f3462dca5b8a4",
        "2a53e0b38c5786796f128526c4a2b87be8718d015f3e811fa57c6a220911da47",
        "a3911c7e96d325e781cc95c1e277951673c25c45ebd4b1cc238497bc0d7f5367"
    )]
    [InlineData(
        "brew-session-detail-v1",
        "b4808a182775b0325d26d1f87b11c9baf5ef0f0a54c5ab3985ae031acdac1bbb",
        "75352eef122b87754c6b77b7015b6a68d28e91645261d997f1cee4c4901c0407",
        "60d0ce8119aa3a02241e1a0522ab97671d063191c421dd72cbe7aee451c42b6c"
    )]
    [InlineData(
        predecessorId,
        "15ae89a67bbd7dc908b0068f5349f664395d6b9901261e2d885e8ff3274bcfcb",
        predecessorArchiveSha256,
        "ea1ea896af7f25f9d47515c43242a37ed977830c007d7d662713ed9ab89ee53a"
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
        var profile = InventoryHistoryProfile();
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
        _ = InventoryHistoryProfile();
        var directory = Path.Combine(
            Root(),
            ".artifacts",
            "inventory-history-profile-registration",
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
                "BREWBOT_TEST_READ_FIXTURE_PROFILE=\"inventory-history-v1\"\n",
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

    private static IReadFixtureProfile InventoryHistoryProfile()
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
